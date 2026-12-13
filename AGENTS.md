# AGENTS.md

Orientation for working in this repository **as it currently is**.

This file describes what exists in `src/` today. It is not a specification, and it is expected to go stale between
refactors — if it contradicts the code, the file is wrong and should be updated.

The **target** state is specified in [`docs/`](docs/README.md): a modular monolith over Postgres with Ory Kratos,
per-module `Domain`/`Application`/`Infrastructure`/`HttpApi` projects. `Shared` and the Humans module follow it; the
Bins, Alerts, CleaningLogs and ShiftLogs code is still the legacy MongoDB layers. When writing new code, follow the
Humans module and check [`docs/project-structure.md`](docs/project-structure.md) — not the legacy patterns.

## Commands

```bash
# Run the whole stack — host, Postgres, Ory Kratos, Mailpit, Garnet, MongoDB, Mosquitto — via Aspire (from src/)
cd src && aspire run

# Build the solution
dotnet build OpenKoqis.Api.slnx

# Restore
dotnet restore OpenKoqis.Api.slnx

# Run one test project (TUnit; integration tests need Docker)
dotnet run --project src/Modules/Humans/Tests/OpenKoqis.Humans.Application.UnitTests

# Format (also runs on staged files via the Husky pre-commit hook)
dotnet format OpenKoqis.Api.slnx
```

`aspire run` is the normal way to run locally — `src/aspire.config.json` points at the AppHost, which starts the
containers, injects their connection details, and runs the host with `Humans:Database:MigrateOnStartup=true`. There is
no Docker Compose file. Running `dotnet run --project src/Host/OpenKoqis.Server` directly requires Postgres, Ory Kratos,
Garnet, MongoDB and an MQTT broker already running and configured.

Test projects sit under `src/**/Tests/`, named `{Project}.UnitTests` or `{Project}.IntegrationTests`. The
integration tests start Postgres, Ory Kratos, Mailpit or Garnet through Testcontainers.

`TreatWarningsAsErrors=true` and `EnforceCodeStyleInBuild=true` are set on every non-test project —
warnings and style violations fail the build. `NuGetAuditMode=direct`, and XML docs are generated with `CS1591`
suppressed.

Husky.Net installs itself on restore and runs `dotnet format` on staged `.cs` files pre-commit.

> **Sandboxed `dotnet` runs — never redirect `HOME` into the repo.**
> If `$HOME` is read-only (e.g. inside an agent sandbox), `dotnet` / NuGet will try to write `.nuget/`, `.local/`, `.dotnet/`, and `Library/Application Support/Microsoft/DeveloperTools/deviceid` into `HOME` / `DOTNET_CLI_HOME`.
> - **Never** set `HOME`, `DOTNET_CLI_HOME`, `XDG_DATA_HOME`, or `NUGET_*` to `.` or any path inside the repository. Using a relative path like `.` is especially bad because MSBuild/NuGet resolves it per project directory, spraying `.nuget/NuGet/NuGet.Config` into individual `src/**` folders as well as the repo root.
> - Always use an **absolute path under `/tmp`** instead (e.g. `HOME=/tmp/openkoqis-dotnet-home DOTNET_CLI_HOME=/tmp/openkoqis-dotnet-home XDG_DATA_HOME=/tmp/openkoqis-dotnet-home/.local/share`), or run unsandboxed when restore/network access is needed.
> - If a command ever creates `.local/`, `.nuget/`, `.dotnet/`, or `Library/` in the working tree, delete them immediately.

## Solution

All projects target `net11.0`. See `OpenKoqis.Api.slnx`:

```
src/Host/
  OpenKoqis.Server          web server: Program.cs, legacy controllers, MQTT
  OpenKoqis.AppHost         Aspire orchestration (config/kratos, config/mosquitto)
  OpenKoqis.ServiceDefaults Aspire defaults (OTel, health, resilience, discovery)
src/Shared/
  OpenKoqis.Shared.Kernel          ids, errors, rules, Resource/Access (glob matching)
  OpenKoqis.Shared.Application     Caller, ICallerResolver, unit of work, lock manager ports, paging DTOs
  OpenKoqis.Shared.Infrastructure  Redis (Garnet) lock manager
  OpenKoqis.Shared.HttpApi         caller authorization, problem details, /api/v1, paging, OpenAPI
src/Modules/Humans/
  OpenKoqis.Humans.{Domain,Application,Infrastructure,HttpApi}
src/{Shared,Modules/Humans}/Tests/   unit and integration tests
src/OpenKoqis.Domain / OpenKoqis.Application   legacy Bins/Alerts/CleaningLogs/ShiftLogs (MongoDB)
```

## Modules

### Humans

Users, roles, identities and authentication, over Postgres (`humans` schema, EF Core) and Ory Kratos.

- `Domain` — `User`, `Role` and their invariants.
- `Application` — Mediator commands/queries per feature (`Features/{Auth,Roles,Users}`), ports (`IUserRepository`,
  `IRoleRepository`, read stores, `IIdentityProvider`, `IAuthFlowProvider`), `HumansResources` (the `user`, `role` and
  `identity` resources and their permissions) and `HumansResourceCatalog`.
- `Infrastructure` — `HumansDbContext` and migrations, repositories, read stores, `HumansCallerResolver`, the
  Ory Kratos infra-only gateway (`KratosIdentityProvider`, `KratosAuthFlowProvider`, `KratosOidcCallbackProxy`,
  `GarnetSessionStore`, `GarnetFlowStateStore`), `AddHumansInfrastructure` and `AddHumansAuthentication`.
- `HttpApi` — Minimal API endpoints for auth flows (`/api/v1/auth/*`), users, roles, identities, resources, the root
  setup token, and the single forwarded external OIDC callback (`/self-service/methods/oidc/callback/{provider}`).

### Authentication and authorization

Ory Kratos is kept internal behind the API (never called by clients directly, except external OIDC providers returning
to `/self-service/methods/oidc/callback/{provider}`). `AddHumansAuthentication` registers `KratosSessionAuthenticationHandler`,
which accepts either an `Authorization: Bearer <token>` header (mobile/API) or a Garnet-backed opaque `HttpOnly`
cookie (`openkoqis_session`, web), validates the session against Kratos `GET /sessions/whoami`, and emits a
`ClaimsPrincipal` with `sub` set to the Kratos identity id.

An endpoint declares `.RequireAccess("resource", "permission")` (or `.RequireCaller()` for any active user).
`CallerAuthorizationHandler` (`Shared.HttpApi`) resolves the caller on every request through `ICallerResolver`, which
loads the user's role and dedicated access from Postgres, and checks it with `Access.Allows` — a `*` in a resource or
permission name matches any run of characters within that name. The resolved `Caller` is available through
`HttpContext.GetCaller()`. The root user bypasses every check; a session whose `sub` has no active user gets 403.
A non-root caller may only grant access its own access `Covers`; that rule lives in the Humans handlers, not in the
endpoint layer.

`POST /api/v1/auth/root` creates the root user without taking a password (authorized by the setup token —
`Humans:RootSetup:Token`, or one generated and logged at startup while no root exists) and returns a one-time invite
so the root administrator can configure their own passkey, password, or external provider.

### How a module's HTTP layer is wired

New modules copy this shape:

- `{Module}.HttpApi` exposes `Add{Module}(IServiceCollection, IConfiguration)` and `Map{Module}(IEndpointRouteBuilder)`
  (see `HumansModule`). `Add{Module}` registers the module's infrastructure, its `IResourceCatalog`, its error
  localization catalog (`AddErrorLocalization<TResource>`), and its options. Error factories in any layer carry only
  `Code` and `Metadata` (no inline descriptions) and must have matching `en` (neutral), `ru`, and `kk` entries in the
  module's `.resx` catalog (enforced by the catalog completeness test).
- `Map{Module}` calls `MapApiV1()` (or `MapApiVersion(version)` / `MapApiVersions(v1, v2)` for endpoints shared across
  multiple major versions), which binds `/api/v{version:apiVersion}` to the host's unified `ApiVersionSet` driven by
  `IApiVersionCatalog` (`ApiVersions.All`). Versioned endpoints and contracts live in version-first folders
  (`Endpoints/V1/`, `Contracts/V1/`); shared HTTP helpers stay at the `Endpoints/` root, while `Application` and
  `Domain` remain version-agnostic.
- API versioning emits `api-supported-versions` and `api-deprecated-versions` headers (plus RFC 9745 `Deprecation`,
  RFC 8594 `Sunset`, and `Link` headers for deprecated versions), exposes unversioned `GET /api/versions` via
  `MapApiVersionDiscovery()`, returns localized RFC 9457 problem details (`ApiVersion.Unsupported` /
  `ApiVersion.Invalid`) for unknown or malformed versions, and serves one OpenAPI document per version
  (`/openapi/v1.json`, …) in Scalar (`/api/docs`) while excluding legacy unversioned MVC controllers.
- Endpoints are `internal static` methods that send a Mediator request and unwrap the `ErrorOr` result with
  `.ToProblem()` (`Shared.HttpApi.Results`), which produces RFC 9457 problem details with a `code` extension.
- Request and response records live in `Contracts/V{n}/`; list endpoints take `PageQuery` and return `PageResponse<T>`.
- Every endpoint declares its access with `RequireAccess`/`RequireCaller`, or `AllowAnonymous` explicitly, and
  documents itself with `WithName`, `WithSummary`, `WithDescription`, `Produces` and `ProducesProblem`.
- The host adds the module in `Program.cs` next to `AddSharedInfrastructure` / `AddSharedHttpApi`, and calls
  `Map{Module}()` after `UseAuthentication()` / `UseAuthorization()`.

Layer references: `Domain` → `Shared.Kernel`; `Application` → `Domain`; `Infrastructure` → `Application`;
`HttpApi` → `Application`, `Infrastructure`, `Shared.HttpApi`.

## Legacy code

Bins, Alerts, CleaningLogs and ShiftLogs live in `OpenKoqis.Domain` and `OpenKoqis.Application`, with MongoDB and
MVC controllers in the host. These controllers carry no authorization and every one of their endpoints is open.

```
Controller → ISender.Send(Command/Query) → Handler → IMongoCollection<T>
```

There is no repository abstraction: handlers take `IMongoDatabase` and call `database.GetCollection<T>("Bins")` with the
collection name as a string literal. Results use **ErrorOr**; controllers unwrap with `.Match(Ok, Problem)`.

Each file under `Features/{Alerts,Bins,CleaningLogs,ShiftLogs}/{Commands,Queries}` holds a message and its handler:

```csharp
public record GetBinByIdQuery(string Id) : IRequest<ErrorOr<Bin>>;

public class GetBinByIdQueryHandler(IMongoDatabase database, ILogger<...> logger)
    : IRequestHandler<GetBinByIdQuery, ErrorOr<Bin>>
{
    private readonly IMongoCollection<Bin> _collection = database.GetCollection<Bin>("Bins");

    public async ValueTask<ErrorOr<Bin>> Handle(GetBinByIdQuery request, CancellationToken ct)
        => await _collection.Find(b => b.Id == request.Id).FirstOrDefaultAsync(ct)
           ?? BinErrors.NotFound(request.Id);
}
```

Mediator is the **source-generated** `martinothamar/Mediator` (`Mediator.Abstractions` in the Application projects,
`Mediator.SourceGenerator` in the host) — handlers return `ValueTask`, not `Task`. It is not MediatR.

Host pieces:

- `Controllers/ApiController` — abstract base with `[ApiController]`, `[Route("api/[controller]")]` and the
  `Problem(List<Error>)` overload.
- `BinsController` filters query results in-memory after `GetAllBinsQuery` and orchestrates several commands per
  request (telemetry update, history append, then conditional alert creation at `FillLevel >= 90` and on smoke).
- `Mqtt/MqttClientService` — a `BackgroundService` subscribing to topics from `Mqtt:Topics`; parses the bin id out of
  the topic as `topic.Split('/')[1]`.
- `Extensions/DbExtension.AddDbContext()` — binds `MongoOptions` from `MongoSettings`, registers `IMongoClient`,
  `IMongoDatabase` and `MongoDbService`, the latter largely bypassed since handlers resolve `IMongoDatabase` themselves.
- `Extensions/ScalarExtensions` — in Development, maps per-version OpenAPI (`/openapi/{documentName}.json`) and Scalar at `/api/docs` with the bearer scheme.
- Serilog via `UseSerilogRequestLogging()`, configured from `appsettings.json`.

`FluentValidation.DependencyInjectionExtensions` is referenced by `OpenKoqis.Application` but no validators exist.

## Aspire

`AppHost.cs` adds the host project (`openkoqis-api`) and chains one extension per resource from `Resources/`:

- **MongoDB** `openkoqis-mongo`, database `openkoqis` (resource `openkoqis-documents`), persistent data volume,
  credentials from the `mongo-username` / `mongo-password` parameters. It sets `GLIBC_TUNABLES=glibc.pthread.rseq=1` to
  work around a MongoDB incompatibility with Linux kernels ≥ 6.19 — remove once the official image moves to a 7.1+
  base.
- **PostgreSQL** `openkoqis-postgres`, database `openkoqis` (resource `openkoqis-relational`), credentials from the
  `postgres-username` / `postgres-password` parameters; the host waits for it.
- **Ory Kratos** `openkoqis-kratos` (with one-shot `openkoqis-kratos-migrate` sharing `openkoqis-postgres` via the
  `kratos` database) and **Mailpit** `openkoqis-mailpit` for local SMTP capture, configured from `config/kratos`. The
  host receives `Humans__Kratos__PublicUrl` and `Humans__Kratos__AdminUrl` and waits for Kratos `/health/ready`.
- **Garnet** `openkoqis-cache`, the Redis-compatible store behind the distributed lock manager.
- **Mosquitto** `openkoqis-mqtt` on 1883, with `config/mosquitto/{config,logs,data}` bind-mounted from the AppHost
  content root.

`ServiceDefaults` adds OpenTelemetry (ASP.NET Core, HttpClient, runtime instrumentation), health checks at `/health`,
standard resilience handlers, and service discovery. The OTLP exporter activates only when
`OTEL_EXPORTER_OTLP_ENDPOINT` is set.

## Configuration

Config merges `appsettings.json`, environment variables, and a `.env` file in the working directory (DotNetEnv). Copy
`src/Host/OpenKoqis.Server/.env.example` → `src/Host/OpenKoqis.Server/.env`:

| Variable                          | Purpose                           |
|-----------------------------------|-----------------------------------|
| `MONGO_CONNECTION_STRING`         | MongoDB connection string         |
| `MQTT_HOST` / `MQTT_PORT`         | Mosquitto broker address          |
| `MQTT_CLIENT_ID`                  | MQTT client identifier            |
| `MQTT_ALLOW_ANONYMOUS`            | Skip broker credentials if `true` |
| `MQTT_USERNAME` / `MQTT_PASSWORD` | Required when not anonymous       |

The Humans module reads `ConnectionStrings:openkoqis-relational`, `Humans:Kratos:*` (`PublicUrl`, `AdminUrl`,
`SessionCookieName`, `OidcStateCookieName`, `SessionTtl`, `EphemeralFlowTtl`), `Humans:Database:MigrateOnStartup` and
`Humans:RootSetup:Token`; `Shared.Infrastructure` reads `ConnectionStrings:openkoqis-cache`. Aspire supplies all of these. `appsettings.json` holds `MongoSettings`, `Mqtt`,
Serilog, and a Kestrel endpoint on `0.0.0.0:8080`.

## Known gaps

Verified against the current tree. These are traps, not style opinions — check here before concluding something is
broken on your machine.

- **Legacy controllers are unauthenticated.** Bins, Alerts, CleaningLogs and ShiftLogs endpoints have no authorization
  attribute; only the Humans endpoints are protected.
- **The MQTT service never starts.** `MqttClientService` is a `BackgroundService` but is registered with `AddScoped`,
  not `AddHostedService`. Nothing resolves it, so no telemetry is ever consumed.
- **Aspire's Mongo connection is not consumed.** Aspire injects `ConnectionStrings__openkoqis-documents`, while
  `DbExtension` reads `MONGO_CONNECTION_STRING` and throws if it is absent. The API falls back to whatever is in `.env`
  rather than the container Aspire started. `MongoSettings:DatabaseName` is also `OpenKoqisDatabase` while the Aspire
  database is `openkoqis`. Aspire's Mosquitto endpoint is likewise not consumed — `MQTT_HOST` / `MQTT_PORT` come from
  `.env`.
- **The root `.env.example` is stale** — `MONGODB_*`, `GRAFANA_*`, `SEQ_API_KEY` are left over from the removed Compose
  stack; the live one is `src/Host/OpenKoqis.Server/.env.example`. Likewise `appsettings.json` points Serilog at
  `http://open-koqis.otel-collector:4318`, a host that no longer exists.
- **Collection names are string literals** repeated across handlers, while `MongoOptions` defines the same names as
  configuration (including a `UsersCollection` nothing uses). The options are effectively unused.
- `IEntity`, `IUseCase`, and `IEventCase` are dead in the legacy `OpenKoqis.Domain`: `IEntity` is implemented only by
  the legacy Mongo models (`Bin`, `Alert`, `CleaningLog`, `ShiftLog`) as a leftover marker, and nothing consumes it;
  `IUseCase` and `IEventCase` have no implementers.
