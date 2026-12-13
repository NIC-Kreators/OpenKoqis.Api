# Host

Executable entry points and Aspire orchestration for OpenKoqis.

## Projects

```
src/Host/
  OpenKoqis.Server/           ASP.NET Core web host (composition root + legacy controllers/MQTT)
  OpenKoqis.AppHost/          .NET Aspire local development orchestrator and container configs
  OpenKoqis.ServiceDefaults/  Shared OpenTelemetry, health checks, resilience, and service discovery
```

---

## `OpenKoqis.Server`

The composition root — the only project allowed to reference module `HttpApi` projects (`OpenKoqis.Humans.HttpApi`, etc.).

Key wiring in `Program.cs`:

- **Configuration:** Merges `appsettings.json`, environment variables, and `.env` (via `DotNetEnv`).
- **Logging & Observability:** Serilog request logging + Aspire `ServiceDefaults` OpenTelemetry and `/health` endpoints.
- **Shared & Module Services:** `AddSharedInfrastructure`, `AddSharedHttpApiSettings`, `AddHumans`, `AddOpenKoqisOpenApi`, `AddOpenKoqisCors`, and source-generated `Mediator`.
- **Middleware order:** `UseForwardedHeaders` → `UseSerilogRequestLogging` → `UseExceptionHandler` → `UseCors` → `UseRequestLocalization` → `UseAuthentication` → `UseAuthorization`.
- **Endpoints:**
  - Scalar interactive API reference at `/api/docs` in Development (backed by `/openapi/{documentName}.json`).
  - Unversioned version discovery at `GET /api/versions`.
  - Versioned module endpoints via `MapHumans()` (`/api/v1/*`) and the single forwarded OIDC callback (`/self-service/methods/oidc/callback/{provider}`).
  - Legacy unversioned MVC controllers (`Bins`, `Alerts`, `CleaningLogs`, `ShiftLogs` over MongoDB).

### CORS Configuration

Configured via `Cors:AllowedOrigins` (string array). When non-empty, the default CORS policy allows those origins with credentials (`AllowCredentials()`), which is required for cross-origin browser sessions using the `openkoqis_session` cookie.

---

## `OpenKoqis.AppHost`

Local development orchestrator run via `cd src && aspire run` (or by launching `OpenKoqis.AppHost` from your IDE).

Resources started and wired into `openkoqis-api` (with `Humans__Database__MigrateOnStartup=true`):

| Resource | Backing Container | Purpose |
|----------|-------------------|---------|
| `openkoqis-postgres` (`openkoqis-relational`) | PostgreSQL | Relational store (`openkoqis` DB for module schemas; `kratos` DB for Ory Kratos) |
| `openkoqis-kratos` + `openkoqis-kratos-migrate` | Ory Kratos `v1.3.1` | Internal headless identity server configured from `config/kratos/` |
| `openkoqis-mailpit` | Mailpit | Local SMTP capture (`:1025`) and web inbox (`:8025`) for Kratos emails |
| `openkoqis-cache` | Garnet | Redis-compatible store for distributed locks, opaque web sessions, and ephemeral auth flow state |
| `openkoqis-mongo` (`openkoqis-documents`) | MongoDB | Legacy document store |
| `openkoqis-mqtt` | Mosquitto | MQTT broker (`:1883`) configured from `config/mosquitto/` |

See [CONTRIBUTING.md](../../CONTRIBUTING.md) for first-time user-secrets setup (`mongo-password`, `postgres-password`, and optional Telegram OIDC parameters).

---

## `OpenKoqis.ServiceDefaults`

Shared Aspire defaults applied to `OpenKoqis.Server`:

- OpenTelemetry logging, metrics, and tracing (OTLP exporter activates when `OTEL_EXPORTER_OTLP_ENDPOINT` is set).
- Default health check endpoints (`/health` and `/alive` in Development).
- Standard `HttpClient` resilience handlers and service discovery.
