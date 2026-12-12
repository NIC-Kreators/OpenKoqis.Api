# Humans Module

Manages **users**, **roles**, **identities**, **authentication**, and **authorization** for OpenKoqis. Persists users and roles in PostgreSQL (`humans` schema) and delegates credential storage and authentication ceremonies to **Ory Kratos** kept strictly internal behind the API.

## Projects

```
src/Modules/Humans/
  OpenKoqis.Humans.Domain/          User, Role, value objects (Login, HumanName, Email, PhoneNumber), invariants
  OpenKoqis.Humans.Application/     Mediator commands/queries, ports (repositories, read stores, IIdentityProvider, IAuthFlowProvider), HumansResources
  OpenKoqis.Humans.Infrastructure/  HumansDbContext (EF Core / Postgres), Ory Kratos gateway, Garnet session/flow stores, authentication handler
  OpenKoqis.Humans.HttpApi/         Minimal API endpoints (/api/v1/*), contracts, error localization (.resx), root setup token, HumansModule wiring
  Tests/                            Unit and Testcontainers integration tests (TUnit)
```

Dependency direction:

```
Domain ──► Shared.Kernel
Application ──► Domain, Shared.Application
Infrastructure ──► Application, Shared.Infrastructure
HttpApi ──► Application, Infrastructure, Shared.HttpApi
```

Only `OpenKoqis.Server` references `OpenKoqis.Humans.HttpApi` (calling `AddHumans(configuration)` and `MapHumans()`).

---

## How Authentication Works

### Architecture: Ory Kratos Behind the API

Ory Kratos is never exposed directly to web, mobile, or CLI clients. Every authentication flow goes through `/api/v1/auth/*`, and the API translates between OpenKoqis contracts and Kratos's internal Public (`4433`) and Admin (`4434`) APIs.

The single external path forwarded to Kratos is `GET|POST /self-service/methods/oidc/callback/{provider}`, handled by `KratosOidcCallbackProxy`, so external OIDC providers (Telegram, Google, Apple, or a customer's IdP) can redirect the browser back through the API's public origin.

```mermaid
flowchart LR
    Web["Web Client<br/>(HttpOnly cookie)"]
    Mobile["Mobile / CLI<br/>(Bearer token)"]
    IdP["External OIDC IdP<br/>(Telegram, Google, Keycloak…)"]
    Api["OpenKoqis API<br/>(/api/v1/auth/*)"]
    Garnet["Garnet<br/>(sessions &amp; flow state)"]
    Kratos["Ory Kratos<br/>(internal Public/Admin API)"]
    Pg["PostgreSQL<br/>(humans schema)"]

    Web -- "Cookie: openkoqis_session" --> Api
    Mobile -- "Authorization: Bearer &lt;token&gt;" --> Api
    IdP -- "GET/POST /self-service/methods/oidc/callback/{provider}" --> Api
    Api <--> Garnet
    Api <--> Kratos
    Api <--> Pg
```

### Dual Session Model (Web Cookie + Bearer Token)

After any successful sign-in or invite acceptance, `AuthEndpoints` does two things:

1. **Web clients (opaque cookie):** Stores the raw Kratos session credential in **Garnet** (`GarnetSessionStore`, TTL `Humans:Kratos:SessionTtl`, default `1h`) under a random opaque ID and sets the `HttpOnly` cookie `openkoqis_session` (`SameSite=Lax` by default, or `SameSite=None; Secure` in Development over HTTPS for cross-origin frontends).
2. **Mobile / API / CLI clients (bearer token):** Returns `AuthSessionResponse { identityId, sessionToken }` in the JSON body.

On every authenticated request, `KratosSessionAuthenticationHandler` (scheme `KratosSession`):

1. Checks `Authorization: Bearer <token>` first.
2. Otherwise reads the `openkoqis_session` cookie and resolves the underlying Kratos credential from Garnet.
3. Validates the credential against Kratos (`GET /sessions/whoami`).
4. Stores the resolved Kratos credential in `HttpContext.Items["Humans.KratosSessionCredential"]` (used by credential-management and sign-out endpoints) and emits a `ClaimsPrincipal` with `sub = <kratosIdentityId>`.

On `POST /api/v1/auth/sign-out`, the API revokes the session in Kratos, deletes the opaque mapping from Garnet, and clears the cookie.

### Supported Sign-In Methods

Enabled methods are controlled in `kratos.yml` and advertised dynamically by `GET /api/v1/auth/methods` (including a `recommendedMethod` hint so clients stay passkey-first or SSO-only automatically):

| Method | Endpoints | Notes |
|--------|-----------|-------|
| **Passkey (WebAuthn)** | `POST /api/v1/auth/sign-in/passkey/start` → `finish` | 2-step ceremony; ephemeral Kratos CSRF/cookies are held in Garnet (`GarnetFlowStateStore`, TTL `EphemeralFlowTtl`, default `15m`). |
| **Password** | `POST /api/v1/auth/sign-in/password` | 1-step sign-in with login + password. |
| **Email one-time code** | `POST /api/v1/auth/sign-in/code/start` → `finish` | 2-step code flow; Kratos courier delivers codes over SMTP (Mailpit on `:8025` in Aspire dev). |
| **External OIDC (browser)** | `GET /api/v1/auth/sign-in/oidc/{provider}` → callback → `GET /api/v1/auth/oidc/complete` | Binds browser redirect via `openkoqis_oidc_state` cookie + Garnet exchange state; `KratosOidcCallbackProxy` forwards only `/self-service/methods/oidc/callback/{provider}`. |
| **External OIDC (native ID token)** | `POST /api/v1/auth/sign-in/oidc/{provider}/id-token` | For native mobile SDKs (e.g. Google / Apple). |

### Zero-Password Provisioning (Root Setup & Invites)

Administrators never set or see user passwords:

1. **Root bootstrap:**
   - `GET /api/v1/auth/root/status` (anonymous) reports `{ isRootConfigured }`.
   - While no root user exists, `RootSetupHostedService` logs a one-time setup token at startup (or uses `Humans:RootSetup:Token` when configured).
   - `POST /api/v1/auth/root` validates the setup token, creates the root user in Postgres + identity in Kratos, and returns a one-time invite (`{ flowId, code, expiresAt }`).
2. **Creating users:**
   - `POST /api/v1/users` creates (or links) the Kratos identity and returns a one-time invite when a new or re-enabled identity needs credential setup.
3. **Accepting an invite:**
   - The user submits `{ flowId, code }` to `POST /api/v1/auth/invite/accept`, which redeems the Kratos recovery code and opens a **privileged session** so the user can immediately register a passkey or set a password.

### Self-Service Credential Management & Sudo Mode

Signed-in users manage their own credentials via `/api/v1/auth/credentials/*`:

- `GET /api/v1/auth/credentials` — lists whether a password is set, registered passkeys, linked OIDC providers, and lockout-safe flags (`canRemovePassword`, `canRemovePasskey`).
- `POST /api/v1/auth/credentials/password` / `DELETE /api/v1/auth/credentials/password` — set/change or remove password.
- `POST /api/v1/auth/credentials/passkey/start` → `finish` / `DELETE /api/v1/auth/credentials/passkey/{credentialId}` — add or remove a passkey.

Two safeguards are enforced:

- **Lockout protection:** Removing a password or passkey when no other credential remains is rejected with `409 Conflict` (`AuthFlow.CannotRemoveLastCredential`).
- **Re-authentication ("sudo mode"):** Kratos requires a recent authentication (within `privileged_session_max_age`, `15m` by default) for credential mutations. If the session is too old, the API returns `403 Forbidden` with `code: "AuthFlow.ReauthenticationRequired"`.

For frontend integration details, see [docs/auth-webclient-guide.md](../../../docs/auth-webclient-guide.md).

---

## How Authorization Works

Authorization is evaluated in-process on every request rather than baked into external token claims, so role and permission changes take effect immediately:

1. Endpoints declare `.RequireAccess("resource", "permission")` or `.RequireCaller()` (from `OpenKoqis.Shared.HttpApi`).
2. `CallerAuthorizationHandler` extracts `sub` from `ClaimsPrincipal` and calls `ICallerResolver` (`HumansCallerResolver`), which loads the active `User` and their `Role` from Postgres and constructs a `Caller` (accessible via `HttpContext.GetCaller()`).
3. **Root bypass:** If `Caller.IsRoot` is `true`, every access check succeeds.
4. **Inactive / unlinked identities:** A valid Kratos session whose `sub` has no active (non-deleted) `User` in Postgres receives `403 Forbidden`.
5. **Effective access & glob matching:** Effective access is `Role.Accesses` merged with `User.DedicatedAccess` (grant-only, no deny). `Access.Allows(resource, permission)` supports `*` wildcards in both resource and permission names.
6. **Delegation safety (anti-privilege-escalation):** In command handlers (`CreateRole`, `UpdateRole`, `CreateUser`, `UpdateUserAccess`), a non-root caller may only grant access that their own effective access `Covers`.

### Resources Declared by Humans

Registered via `HumansResourceCatalog` (`IResourceCatalog`) and exposed at `GET /api/v1/resources`:

| Resource | Permissions |
|----------|-------------|
| `user` | `read`, `create`, `edit`, `grant`, `delete` |
| `role` | `read`, `create`, `edit`, `delete` |
| `identity` | `read` |

---

## HTTP Endpoints (`/api/v1`)

| Group | Endpoints |
|-------|-----------|
| **Auth** | `GET /auth/root/status`, `POST /auth/root`, `GET /auth/methods`, `POST /auth/sign-in/password`, `POST /auth/sign-in/passkey/{start,finish}`, `POST /auth/sign-in/code/{start,finish}`, `GET /auth/sign-in/oidc/{provider}`, `GET /auth/oidc/complete`, `POST /auth/sign-in/oidc/{provider}/id-token`, `POST /auth/invite/accept`, `GET /auth/credentials`, `POST\|DELETE /auth/credentials/password`, `POST /auth/credentials/passkey/{start,finish}`, `DELETE /auth/credentials/passkey/{credentialId}`, `POST /auth/sign-out`, `GET /auth/me` |
| **Users** | `GET /users`, `GET /users/{id}`, `POST /users`, `PUT /users/{id}/profile`, `PUT /users/{id}/access`, `DELETE /users/{id}`, `POST /users/{id}/restore` |
| **Roles** | `GET /roles`, `GET /roles/{id}`, `POST /roles`, `PUT /roles/{id}`, `DELETE /roles/{id}` |
| **Identities** | `GET /identities` |
| **Resources** | `GET /resources` |

All error codes are localized in `en`, `ru`, and `kk` via `Resources/HumansErrors{,.ru,.kk}.resx` (enforced by catalog completeness unit tests).

---

## Configuration

| Key | Purpose | Default |
|-----|---------|---------|
| `ConnectionStrings:openkoqis-relational` | PostgreSQL connection string (`humans` schema) | Supplied by Aspire |
| `Humans:Database:MigrateOnStartup` | Run EF Core migrations automatically on host start | `false` (`true` in AppHost) |
| `Humans:Kratos:PublicUrl` | Internal Ory Kratos Public API URL | Supplied by Aspire |
| `Humans:Kratos:AdminUrl` | Internal Ory Kratos Admin API URL | Supplied by Aspire |
| `Humans:Kratos:SessionCookieName` | Name of the opaque web session cookie | `openkoqis_session` |
| `Humans:Kratos:OidcStateCookieName` | Name of the short-lived OIDC state cookie | `openkoqis_oidc_state` |
| `Humans:Kratos:SessionTtl` | TTL for opaque session mappings in Garnet | `01:00:00` |
| `Humans:Kratos:EphemeralFlowTtl` | TTL for passkey/OIDC ephemeral flow state in Garnet | `00:15:00` |
| `Humans:RootSetup:Token` | Fixed root setup token (when omitted, a random token is generated and logged while no root exists) | *(generated)* |

---

## Tests

```bash
# Unit tests (no Docker required)
dotnet run --project src/Modules/Humans/Tests/OpenKoqis.Humans.Domain.UnitTests
dotnet run --project src/Modules/Humans/Tests/OpenKoqis.Humans.Application.UnitTests
dotnet run --project src/Modules/Humans/Tests/OpenKoqis.Humans.HttpApi.UnitTests

# Integration tests (Docker required — starts Postgres, Ory Kratos, Mailpit, Garnet via Testcontainers)
dotnet run --project src/Modules/Humans/Tests/OpenKoqis.Humans.Infrastructure.IntegrationTests
```
