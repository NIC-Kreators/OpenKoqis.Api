# Brief: headless identity provider for the Humans module

Handoff for a separate session. It states the requirements, the current code, the candidates and the open
decisions. Only the requirements are decided. The first deliverable is a spike that confirms or rejects the
recommended direction.

## Requirements

1. **Clients talk only to the OpenKoqis API.**
   - The Vue dashboard, and mobile apps later, are clients of the OpenKoqis API and of nothing else.
   - The identity server is internal, like Postgres: it is never exposed and never called by a client.
   - The one exception is the return address of external sign-in providers (Google, Apple, a customer's IdP), which
     must be publicly reachable. Only that callback path is forwarded to the identity server.
2. **Our own UI for every sign-in method.**
   - Clients draw every screen: login, credential set-up, invite acceptance, recovery.
   - The only screens not drawn by us are the operating system's passkey dialog and an external provider's own login
     page (Google, Apple, a customer's IdP).
3. **Operator-configurable methods.** The operator chooses any combination of:
   - password;
   - passkeys / WebAuthn (passwordless);
   - one-time code by email;
   - Google, Apple, or any OIDC provider, including a customer's existing Keycloak or Entra ID.

   Any method can be turned off, passwords included.
4. **Credential security is not ours.** The identity server does all of the following:
   - stores, hashes and verifies credentials;
   - verifies passkeys;
   - brute-force protection, recovery and MFA.

   The OpenKoqis API only relays credentials into identity-server flows. Admin commands never take a credential.
5. **Authorization is ours.**
   - Roles and accesses live only in the Humans module's Postgres.
   - The identity server answers "who is this?"; the OpenKoqis API answers "what may they do?".
6. **Self-hosted product.** OpenKoqis ships Docker images (Docker Hub), Docker Compose files, Helm charts and
   guidelines (GitHub). The operator deploys it, typically behind Traefik. The identity server must:
   - be configurable from files or environment variables;
   - run in a container;
   - be light enough for small installs.
7. **A customer's existing identity provider is a login source only.** A customer's Keycloak (with LDAP behind it)
   is connected as an external OIDC provider. OpenKoqis never creates users or roles in it.

## Why Keycloak does not meet them

Keycloak only offers its non-password methods on its own login pages:

- The only credential check its API exposes is the `password` grant.
- **Passkeys** are verified only on Keycloak's pages. No API accepts a WebAuthn assertion collected elsewhere.
- **Social login** is driven by Keycloak's pages.

Requirements 2 and 3 together are therefore impossible with Keycloak.

## Current code (branch `andrey/56`, issue #56)

The Humans module talks to the identity server through two ports in
`src/Modules/Humans/OpenKoqis.Humans.Application/Services/`.

**`IIdentityProvider`** is the account and credential port:

- methods: `FindByLogin`, `FindById`, `SearchByLogin`, `RequestTokens`, `RefreshTokens`, `RevokeTokens`, `Create(login, password)`, `SetPassword`, `SetEnabled`, `Delete`;
- the `Identity(Id, Login, IsEnabled)` record;
- errors live in `Services/Errors/IdentityErrors.cs`.

**`IAccessProjection`** pushes authorization data to the token issuer, so tokens carry the user's effective access:

- methods: `RoleChanged`, `RoleDeleted`, `UserAccessChanged`;
- it exists since #37 (`bf6c96b`).

Callers:

| Handler | Calls |
|---|---|
| `CreateRootAdminCommand` | `FindByLogin`, `Create`, `RequestTokens`, `RevokeTokens` (signs the root admin in, takes a password) |
| `CreateUserCommand` | `FindByLogin`, `Create`, `SetPassword`, `SetEnabled`, `UserAccessChanged` (takes an optional password) |
| `DeleteUserCommand` | `FindById`, `SetEnabled` |
| `RestoreUserCommand` | `FindById`, `SetEnabled`, `UserAccessChanged` |
| `UpdateUserAccessCommand` | `UserAccessChanged` |
| `CreateRoleCommand`, `DeleteRoleCommand` | `RoleChanged`, `RoleDeleted` |
| `SearchIdentitiesQuery` | `SearchByLogin` |
| `Services/IdentityCompensation` | `Delete` |

Infrastructure (`src/Modules/Humans/OpenKoqis.Humans.Infrastructure/`):

- `Keycloak/KeycloakApi.cs` implements both ports against the Keycloak Admin REST API. Accesses become client roles,
  and each OpenKoqis role becomes a composite client role `role-{roleId}`.
- `KeycloakServiceToken.cs` caches the service-account token.
- `HumansInfrastructureExtensions.cs` registers both.

Elsewhere:

- `src/OpenKoqis.Api.AppHost` provisions Keycloak with `config/keycloak/openkoqis-realm.json` and the
  `keycloak-client-secret` parameter.
- `docs/domain-model.md` has a Keycloak requirements section.

Tests:

- `OpenKoqis.Humans.Infrastructure.IntegrationTests` covers `KeycloakApi` against a Keycloak container
  (`Fixtures/KeycloakAdmin.cs`, `KeycloakIdentityProviderTests`, access-projection tests).
- The Application unit tests mock both ports.

**Unaffected:** persistence (EF Core, Postgres schema `humans`), the read stores, the unit of work, and the Garnet
lock manager.

## Candidates

Both candidates can be driven entirely server-side, so both fit requirement 1.

| | Ory Kratos | Zitadel |
|---|---|---|
| Design | Headless only, no pages | Identity server with an API-driven login (Session API); its own login UI is optional |
| Server-side driving | API (native) flows: JSON with session tokens, no cookies or CSRF. A flow describes the enabled methods and the fields each needs. | Session API, called with a service account (checks: user, password, WebAuthn, IdP intent, OTP) |
| Passkeys through server-side flows | Yes. Ory's mobile guide uses the JSON API (`passkey_create_data`, `passkey_settings_register`). RP ID and origins come from `selfservice.methods.passkey.config.rp`. | Yes. The WebAuthn challenge takes the client's domain. |
| Google, Apple, generic OIDC (a customer's Keycloak) | Yes, with a Jsonnet claims mapper | Yes, with auto-create and auto-link options |
| Email one-time code | Yes: `code.passwordless_enabled` | Yes |
| Configuration | YAML or environment variables (declarative) | Console or API, stored in its database; initial instance from config |
| Issues OIDC tokens | No. It does sessions; JWT needs session-to-JWT or Ory Hydra. | Yes |
| Holds roles | No | Yes (project roles) |
| LDAP directly | No, only through an IdP in front | Yes |
| Footprint | One Go container + Postgres | Go API + Postgres (its Next.js login container is not needed) |
| License | Apache 2.0; some newer features only in Ory's paid self-hosted edition | AGPL-3.0 (to verify) |

**Recommended direction: Kratos.** Zitadel is the fallback.

- Kratos fits requirements 1 to 6 with the least machinery, and its configuration style fits requirement 6.
- Requirement 5 means the identity server never needs to hold roles, so Zitadel's main extra (roles in tokens)
  brings nothing.
- Pick Zitadel instead if any of these turns out to be a requirement:
  - other applications must sign in through OpenKoqis;
  - LDAP without an identity provider in front.

## Target shape (with Kratos)

```mermaid
flowchart LR
    C["Vue / mobile"] -->|"/auth/* and every other endpoint"| API["OpenKoqis API"]
    G["Google / Apple / customer IdP"] -->|"sign-in callback (only forwarded path)"| API
    API -->|"API flows: login, registration,<br/>settings, recovery"| KP["Kratos public API<br/>(internal)"]
    API -->|"create / disable / delete identities,<br/>recovery codes"| KA["Kratos admin API<br/>(internal)"]
    API -->|"effective access"| PG[("Postgres")]
```

### Authentication endpoints

- `GET /auth/methods` returns the enabled methods and what each needs, in the OpenKoqis API's own format,
  translated from the Kratos flow description. Clients never parse Kratos data.
- Each method gets its own thin endpoints, because the methods really differ:
  - password: one request;
  - passkey: two requests (get the challenge, return the signed answer);
  - one-time code: two requests;
  - external provider: a redirect and a callback.
- After a successful flow, the API keeps the Kratos session token and gives clients its own session:
  - web: an HttpOnly, SameSite cookie;
  - mobile: a token.
- **Passkey screen:** it is the operating system's dialog. The client opens it with `navigator.credentials.create`
  / `.get` (web) or the platform credential APIs (mobile), using the challenge the API relays from Kratos.
- **External providers:**
  - Web: the browser visits the provider's page, and only the callback path is forwarded to Kratos.
  - Mobile: may use native Google/Apple sign-in and hand the provider's token to the API.

### Invite flow

1. An admin creates a user. The API creates a Kratos identity without a credential, saves the `User` in Postgres,
   requests a one-time recovery code from the Kratos admin API, and emails a link to the dashboard's invite page.
2. The invite page calls `GET /auth/methods`, then `POST /auth/invite/accept {code}`. The API completes a Kratos
   recovery flow with the code, which gives it a session for that identity.
3. The person chooses a method. The API runs a Kratos settings flow to register it:
   - passkey: challenge, OS dialog, signed answer;
   - password: a password field;
   - external provider: link the account.
4. The person is signed in.

If an identity has no email, the admin receives the invite link and passes it on by hand.

### Authorization

The API resolves "who" (Kratos session) and "what" (`User.ResolveFullAccess` from Postgres) per request, both cached:

- the session check result is cached briefly in memory;
- accesses are cached per identity, in memory and in Garnet;
- changing a user's accesses evicts that user's entry;
- changing a role takes effect through a short TTL or a role version counter.

Revocation takes effect within the cache window, and nothing is copied into the identity server.

Issuing the API's own short-lived JWT with accesses stays open for later. It removes the lookups at the cost of
staleness up to its lifetime and owning signing keys. It is worth it only if other services must check permissions
without calling OpenKoqis, or if measurements show the lookups matter.

## Consequences for the ports

Tokens no longer carry access, and sign-in runs through new API flows. So:

- **`IAccessProjection` is removed**, together with its calls and the compensation around them in the role and user
  handlers. Nothing receives authorization data, and it is not replaced by a no-op implementation.
- **Admin operations stay in `IIdentityProvider`:**
  - `FindById`, `FindByLogin`, `SetEnabled` (identity state plus revoking its sessions), `Delete`;
  - `Create(login, email)` without a credential, plus creating an invite (recovery code).
- **These leave the admin commands:**
  - `RequestTokens`, `RefreshTokens`, `RevokeTokens`, `SetPassword`;
  - the `Password` inputs of `CreateRootAdminCommand` and `CreateUserCommand`.
- **Sign-in, invite acceptance and credential set-up need a new port** for the flows (start or continue a flow,
  submit a method's data, get a session). Shaping it is part of this task: it must be expressed in OpenKoqis terms,
  so Zitadel's Session API could implement it as well.
- **`SearchByLogin` and `SearchIdentitiesQuery`** stay only if Kratos's admin API can serve them. Identities from
  external providers appear on first sign-in, so admins mostly search OpenKoqis users through the read store.

## Open decisions

- **Root admin bootstrap.** With no admin, nobody can send an invite. Options:
  - an initial credential from configuration;
  - a one-time invite link written to the logs on first start (preferred: no secret at rest in config).
- **Linking external identities.** How a first sign-in through a customer's IdP links to a user an admin
  pre-created by email, and whether auto-creating users (with no role) is ever allowed. The default is no.
- **Session lifetime.** Disabling someone in a customer's IdP does not end an open session. Keep lifetimes short or
  document the gap.
- **Where the API keeps Kratos session tokens for web clients:** inside an encrypted cookie, or server-side in Garnet
  behind an opaque cookie.
- **Email delivery.** Invites, recovery and codes need SMTP: Kratos's courier, or the API sending its own emails
  with links to the dashboard. The compose file needs a mail catcher for local runs.
- **Deployment.**
  - Passkey RP ID and origins must match the operator's dashboard domain. They come from the environment, never
    from a build.
  - The compose file and Helm chart keep both Kratos APIs internal and forward only the external-provider callback
    path.

## Spike: scope and acceptance

A throwaway API in front of a Kratos container (Postgres-backed, configured only through files or the
environment), plus a plain page for the WebAuthn calls. Done when each of these works with the page calling only the
throwaway API:

1. Password sign-in through an API flow.
2. Passkey registration and sign-in through API flows. RP ID and origin are set to the page; the API relays the
   challenge and the answer.
3. Invite: create an identity without a credential, issue a recovery code, accept it through an API recovery flow,
   then register a passkey or password through a settings flow.
4. Sign-in through a generic OIDC provider, with a Keycloak container standing in for a customer's. Only the
   callback path is forwarded to Kratos. Also check how native (mobile-style) external sign-in returns a session.
5. Email one-time code sign-in (mail catcher).
6. Admin API: disable an identity and revoke its sessions; delete it; look it up by identifier (exact, and substring
   if possible).
7. Disabling the password method in config removes it from the flow description and from `GET /auth/methods`.

Record:

- every limitation found (identifier search, linking, paid-only features, API-flow gaps);
- whether any of them would move the choice to Zitadel.

## Out of scope

- #49: pulling roles or groups from a customer's IdP.
- Host wiring (`Humans.Api`) beyond what the spike needs.
- The dashboard's screens.
- Persistence and the lock manager.
