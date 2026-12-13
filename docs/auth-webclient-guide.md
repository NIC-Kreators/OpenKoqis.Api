# Auth Integration Guide for `OpenKoqis.Webclient`

All browser authentication goes strictly through the OpenKoqis API (`/api/v1/auth/*`). The web client never talks to Ory Kratos directly.

After any sign-in or invite acceptance, the API sets an `HttpOnly` opaque session cookie (`openkoqis_session`, `SameSite=Lax` by default or `SameSite=None; Secure` in Development over HTTPS for cross-origin frontends). Send `credentials: "include"` on all `fetch` calls — Vue never needs to store or read a session token.

> For the backend authentication and authorization architecture (Ory Kratos gateway, Garnet session store, OIDC callback proxy, `Caller` resolution, and access glob matching), see [src/Modules/Humans/README.md](../src/Modules/Humans/README.md).

---

## 1. Login Screen (Passkey-first)

1. Call `GET /api/v1/auth/methods`:
   ```json
   {
     "password": true,
     "passkey": true,
     "emailCode": true,
     "oidcProviders": [],
     "recommendedMethod": "passkey"
   }
   ```
2. Highlight `recommendedMethod` (**Sign in with Passkey**) as the primary CTA; show enabled alternatives below it.
3. **Passkey (2-step):**
   - `POST /api/v1/auth/sign-in/passkey/start` → `{ flowId, options }`
   - Call `navigator.credentials.get({ publicKey })` (convert base64url `challenge` and `allowCredentials[].id` to `ArrayBuffer`).
   - `POST /api/v1/auth/sign-in/passkey/finish` with `{ flowId, credential }` → cookie set, user is signed in.
4. **Password (1-step):**
   - `POST /api/v1/auth/sign-in/password` with `{ login, password }` → cookie set.
5. **Email Code (2-step):**
   - `POST /api/v1/auth/sign-in/code/start` with `{ login }` → `{ flowId }`.
   - `POST /api/v1/auth/sign-in/code/finish` with `{ flowId, login, code }` → cookie set.
6. **External OIDC (Telegram / Google / Apple / Customer IdP):**
   - Navigate browser to `/api/v1/auth/sign-in/oidc/{provider}` (e.g. `/api/v1/auth/sign-in/oidc/telegram`).
   - For **Telegram OIDC** (`https://oauth.telegram.org`), configure the bot's OIDC Client ID and Client Secret via Aspire parameters (`telegram-oidc-client-id` and `telegram-oidc-client-secret`) and register the callback URL `https://<public-api-origin>/self-service/methods/oidc/callback/telegram` in `@BotFather` (in local dev, expose `localhost:8080` through an HTTPS tunnel such as ngrok or Cloudflare Tunnel and set `SERVE_PUBLIC_BASE_URL` on Kratos to match).

---

## 2. Invite & First-Time Setup Screen

Before routing to the login or initial setup wizard, call `GET /api/v1/auth/root/status` (anonymous) → `{ "isRootConfigured": boolean }`:
- When `false`, direct the user to the root setup wizard (`POST /api/v1/auth/root`).
- When `true`, route to `/login` and block the root setup wizard.

Admins never set passwords (`POST /api/v1/auth/root` and `POST /api/v1/users` return `{ user, invite: { flowId, code, expiresAt } }`).

1. User opens invite link → `POST /api/v1/auth/invite/accept` with `{ flowId, code }` → sets a privileged session cookie.
2. Offer **Set up Passkey (Recommended)** first (`POST /api/v1/auth/credentials/passkey/start` → `navigator.credentials.create` → `finish`), with **Set a Password** (`POST /api/v1/auth/credentials/password`) as an alternative.

---

## 3. Account Security Screen (Per-User Credential Management)

1. Load current methods via `GET /api/v1/auth/credentials`:
   ```json
   {
     "hasPassword": true,
     "passkeys": [{ "id": "...", "displayName": "MacBook Touch ID", "addedAt": "..." }],
     "oidcProviders": [],
     "canRemovePassword": true,
     "canRemovePasskey": true
   }
   ```
2. **Add a Passkey** (even if user already has a password):
   - `POST /api/v1/auth/credentials/passkey/start` → `navigator.credentials.create` → `POST /api/v1/auth/credentials/passkey/finish`.
3. **Switch from Password to Passkey-only:**
   - Enable the *"Remove Password"* button only when `canRemovePassword === true` (at least one passkey or OIDC provider is already attached).
   - Call `DELETE /api/v1/auth/credentials/password` → `204 No Content`. (If called without another method, the API returns `409 Conflict` with `code: "AuthFlow.CannotRemoveLastCredential"`.)
4. **Remove a Passkey:**
   - Call `DELETE /api/v1/auth/credentials/passkey/{credentialId}` (guarded by `canRemovePasskey`).
5. **Re-authentication ("Confirm it's you" / sudo mode):**
   - Kratos requires a recent authentication (within 15 minutes) to change credentials.
   - If any `/credentials/*` mutation returns **`403 Forbidden`** with **`code: "AuthFlow.ReauthenticationRequired"`**, show a quick re-auth modal (Touch ID via `/sign-in/passkey/*` or password via `/sign-in/password`), then automatically retry the credential change.

---

## 4. SSO-Only / Disabled Methods Deployments

Operators may disable local sign-in methods (`password`, `passkey`, `code`) in `kratos.yml` and rely solely on an external OIDC provider (such as a customer's Keycloak with LDAP behind it).

- **Login screen:** Drive all buttons strictly from `GET /api/v1/auth/methods`. When only a single OIDC provider is enabled (`password: false, passkey: false, emailCode: false`), `recommendedMethod` returns that provider's `id` and local login forms should not be rendered.
- **Account Security screen:** Gate local credential actions by `GET /api/v1/auth/methods`:
  - Hide *"Set / Change Password"* when `methods.password === false`.
  - Hide *"Add Passkey"* when `methods.passkey === false`.
  - When both are `false`, show only the linked external provider (`oidcProviders`) with a note that sign-in credentials are managed by the organization's identity provider.

