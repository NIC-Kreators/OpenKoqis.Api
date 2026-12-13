# Project Structure

Solution layout, project boundaries, and the dependency rules between them.

> [!warning] This is not documentation of the current codebase.
> It describes the **desired** structure. `src/` follows it for `Shared` and the Humans module, with the legacy
> `OpenKoqis.Domain` / `OpenKoqis.Application` projects still holding everything else; the status table at the bottom
> says how far along each piece is. See [README.md](README.md) for how these documents relate to the code.

## Shape

A **modular monolith**. One deployable host, with each Bounded Context from
[domain-model.md](domain-model.md) as a self-contained module of four projects.

The module boundary is what makes Geography, TimeMachine and ChipTune optional. Disabling a context is not a
configuration flag threaded through the code — it is a module whose registration is not called. Nothing else has to
know.

## Layout

```
src/
  Shared/
    OpenKoqis.Shared.Kernel/
    OpenKoqis.Shared.Application/
    OpenKoqis.Shared.Infrastructure/
    OpenKoqis.Shared.HttpApi/

  Modules/
    Humans/
      OpenKoqis.Humans.Domain/
      OpenKoqis.Humans.Application/
      OpenKoqis.Humans.Infrastructure/
      OpenKoqis.Humans.HttpApi/
    Geography/       (same four)
    BinVentory/      (same four)
    Sensorium/       (same four)
    TimeMachine/     (same four)
    TruckBrain/      (same four)
    ChipTune/        (same four)

  Host/
    OpenKoqis.Server/
    OpenKoqis.AppHost/
    OpenKoqis.ServiceDefaults/
```

## The four projects of a module

Taking BinVentory as the example.

### `OpenKoqis.BinVentory.Domain`

Entities, value objects, enums, domain events, and the invariants that protect them.
`Bin`, `BinGroup`, `Device`, `BinInstall`, `FillLevel`, `BinTelemetry`, `BinVolume`, `HardwareId`.

References **only** `Shared.Kernel`. No EF, no ASP.NET, no DI container, no other module. If this project needs a
package reference to do its job, that's a signal the logic belongs a layer up.

### `OpenKoqis.BinVentory.Application`

Use cases and the **ports** they need — repository interfaces, clock, the contracts for anything outside the module.
Commands, queries, handlers, validation, and the authorization rules expressed in terms of `Resource` and `Access`.

References its own `Domain` and `Shared.Kernel`. This is also where the module's resources are declared:

```csharp
public sealed class BinVentoryResources : IResourceCatalog
{
    public static readonly Resource Bin      = new("bin");
    public static readonly Resource BinGroup = new("bin-group");

    public IReadOnlySet<ResourceDescriptor> All { get; } = /* ... */;
}
```

### `OpenKoqis.BinVentory.Infrastructure`

The adapters that implement the ports: the module's `DbContext`, EF configurations, migrations, and any external client.
Owns its **own schema** in the shared Postgres instance — `binventory.*` — so the module's tables are as separable as
its code.

References `Application`, `Domain`, `Shared.Kernel`. Exposes one registration extension,
`AddBinVentoryInfrastructure(IServiceCollection, IConfiguration)`.

### `OpenKoqis.BinVentory.HttpApi`

The module's HTTP surface — endpoints, request/response contracts, mapping — plus the single public registration
extension that wires the whole module up:

```csharp
public static IServiceCollection AddBinVentory(
    this IServiceCollection services, IConfiguration config)
{
    services.AddSingleton<IResourceCatalog, BinVentoryResources>();
    services.AddBinVentoryInfrastructure(config);
    // handlers, validators, ...
    return services;
}
```

References `Application`, `Infrastructure`, `Shared.Kernel`, `Shared.HttpApi`. This is the only project outside the module
anyone is allowed to reference.

## Shared

### `OpenKoqis.Shared.Kernel`

Cross-cutting domain primitives with no owner: `GeoPoint`, `Latitude`, `Longitude`,
`Resource`, `IResourceCatalog`, `ResourceRegistry`, `Access`, entity and value object base types, `Result`.

Shared owns these **types**; it never owns module **instances**. `Resource` lives here, `new Resource("bin")` lives in
BinVentory. The dependency arrow points into Shared and never back out — that's the property that lets Humans do
authorization on bins without knowing bins exist.

Keep it small. A type belongs here only when two modules genuinely need it; one module needing it means it belongs to
that module.

Entity ids follow the same rule. Every entity has its own id type (`readonly record struct XId(TValue Value) :
IEntityId<XId, TValue>`, where `TValue` is whatever backs the id — `Guid` for the current entities), so ids of
different entities cannot be compared or passed for one another. An id that another module
stores — `UserId`, `LocationId` — lives in `Shared.Kernel.Ids`; an id only its own module uses — `RoleId` — lives next
to its entity.

### `OpenKoqis.Shared.Application`

Ports shared by modules: the unit of work, the lock manager, the `Caller` and the `ICallerResolver` that loads it,
pagination DTOs.

### `OpenKoqis.Shared.Infrastructure`

Adapters for the shared ports: the Redis-protocol (Garnet) lock manager and its registration,
`AddSharedInfrastructure`.

### `OpenKoqis.Shared.HttpApi`

Web-layer plumbing every module's `HttpApi` project repeats otherwise: caller authorization (`RequireAccess` and
`RequireCaller` endpoint conventions, backed by a handler that resolves the caller per request and evaluates
`Access`), error-to-problem-details mapping, error localization, unified major API versioning
(`ApiVersions`, `IApiVersionCatalog`, `MapApiV1`/`MapApiVersion`/`MapApiVersions`, `GET /api/versions`, deprecation
and sunset headers, localized `ApiVersion.*` problem details), `PageQuery` / `PageResponse<T>`, and per-version
OpenAPI documents (`/openapi/v1.json`, …) with the bearer security scheme.

#### API versioning

- **Unified major versions via URL segment:** All modules share a single host-wide major version timeline
  (`ApiVersions.All`: `v1`, `v2`, …) routed at `/api/v{version:apiVersion}/...` using `Asp.Versioning.Http`. Additive,
  backward-compatible changes evolve inside `v1`; breaking changes introduce `v2`.
- **Multi-version coexistence & sunset lifecycle:** Adding `v2` is a single entry in `ApiVersions.All` (and optionally
  marking `v1` as `ApiVersionStatus.Deprecated` with `DeprecatedAt`, `SunsetAt`, and `MigrationGuide`). That single
  declaration drives `api-supported-versions` / `api-deprecated-versions`, RFC 9745 `Deprecation`, RFC 8594 `Sunset`
  and `Link` headers, `GET /api/versions`, and per-version OpenAPI/Scalar documents (`/openapi/v1.json`,
  `/openapi/v2.json`). Unchanged endpoints can be mapped to both `v1` and `v2` with `MapApiVersions(V1, V2)` so `v2`
  clients stay exclusively on `/api/v2/...`.
- **Module layout:** Each module's `HttpApi` isolates wire contracts and endpoint mappings in version-first folders
  (`Endpoints/V1/*`, `Contracts/V1/*`), keeping shared helpers at `Endpoints/` root and `Application`/`Domain`
  version-agnostic. Legacy unversioned MVC controllers are excluded from versioned OpenAPI documents.

#### Errors and localization

- **Code and metadata only in Domain/Application:** Domain and Application stay culture-free and carry no user-facing
  prose. Each ErrorOr `Error` defines a stable English `Code` (e.g. `Login.InvalidEmail`) and stores any dynamic values
  in `Error.Metadata` as primitives or strings under PascalCase keys declared as `public const string` on the `*Errors`
  class.
- **Per-module `.resx` catalogs via `IStringLocalizer<T>`:** Translation happens at the HTTP edge in
  `ErrorResults.ToProblem()` through `ErrorLocalizer`, which aggregates ASP.NET Core's `IStringLocalizer<T>` catalogs
  and substitutes `{Key}` placeholders from `Metadata`. Each module owns `Resources/<Module>Errors{,.ru,.kk}.resx`
  (neutral `.resx` for English, plus `.ru.resx` and `.kk.resx`) with an empty marker class and registers it via
  `AddErrorLocalization<TResource>()` in `Add{Module}`. `Shared.HttpApi` registers `SharedErrors` for `Access.*`,
  `Caller.*`, and `PaginatedRequest.*`.
- **Culture negotiation:** `AddSharedHttpApiSettings` configures `RequestLocalizationOptions` for `en` (default), `ru`,
  and `kk` using `Accept-Language` only and emits `Content-Language` on responses.
- **Completeness tests:** Each module's `HttpApi.UnitTests` project includes a catalog completeness test reflecting
  over `*Errors` classes to verify that every error code has non-empty `en`, `ru`, and `kk` entries, every template
  placeholder exists in `Metadata`, and every factory parameter is stored in `Metadata`.

Split out further shared layers only once there is real content for them. Empty layers created for symmetry are a
cost with no return.

## Host

### `OpenKoqis.Server`

The composition root, and the only project that references module `HttpApi` projects:

```csharp
builder.Services
    .AddHumans(config)
    .AddBinVentory(config)
    .AddSensorium(config)
    .AddTruckBrain(config);

if (config.GetValue<bool>("Modules:Geography"))   builder.Services.AddGeography(config);
if (config.GetValue<bool>("Modules:TimeMachine")) builder.Services.AddTimeMachine(config);
if (config.GetValue<bool>("Modules:ChipTune"))    builder.Services.AddChipTune(config);
```

`ResourceRegistry` is built here, from every `IResourceCatalog` the registered modules contributed — which is why a
disabled module's resources are correctly absent from the role editor rather than grantable and dead.

Holds `Program.cs`, configuration, and nothing else. No business logic ever lands in this project.

### `OpenKoqis.AppHost`

Aspire orchestration: Postgres, Ory Kratos (with Mailpit for local SMTP capture), Garnet, the MQTT broker, the
TimeMachine store, the RouteEngine process, and the API itself, wired together with their connection strings and
dependencies. Development and deployment topology — no domain code.

### `OpenKoqis.ServiceDefaults`

The Aspire defaults every service shares: OpenTelemetry, health checks, resilience handlers, service discovery.

## Outside this solution

The rest of OpenKoqis lives in its own repositories, each released on its own schedule. None of them references code
from this solution; each depends only on a published contract.

| Repository            | What it is                               | Talks to                  | Contract                                                                                      |
|-----------------------|------------------------------------------|---------------------------|-----------------------------------------------------------------------------------------------|
| `OpenKoqis.WebClient` | The dashboard                            | API                       | The published OpenAPI document; the `/hubs/devices` SignalR events                            |
| `OpenKoqis.Cli`       | `openkoqis`, the provisioning bench tool | API, devices over USB     | The OpenAPI document; the serial protocol in [device-provisioning.md](device-provisioning.md) |
| `OpenKoqis.Embedded`  | Firmware flashed onto the bin devices    | MQTT broker, CLI over USB | The hardware contract (HW-01 – HW-12) in [device-provisioning.md](device-provisioning.md)     |

`OpenKoqis.Embedded` never calls the API. Its contract is with the broker — topics and payloads — and with the CLI's
serial protocol; the API sees its output only through MQTT ingestion and the firmware releases published to ChipTune.
A payload change in `OpenKoqis.Embedded` is therefore a contract change for this repository too, and it is specified
in [device-provisioning.md](device-provisioning.md) before it is made in code.

## Dependency rules

1. A module's `Domain` references `Shared.Kernel` and nothing else.
2. A module never references another module's `Domain`, `Application`, or
   `Infrastructure`. Cross-module communication goes through the other module's
   in-process contracts, or through domain events.
3. Only `OpenKoqis.Server` references module `HttpApi` projects.
4. Nothing references `Host` or `AppHost`.
5. `Shared.Kernel` references nothing inside the solution.

Rules 1–3 are the ones that decay quietly, and a code review will not reliably catch a single new `ProjectReference`.
Enforce them with an architecture test (NetArchTest or ArchUnitNET) that fails the build. The boundaries are the entire
point of this layout; untested boundaries are just a folder convention.

## Implementation status

| Item                        | Status | Notes                                                                                     |
|-----------------------------|--------|-------------------------------------------------------------------------------------------|
| Modular layout              | 🟡     | Humans and `Shared` follow it; everything else is still in the legacy layers              |
| `Shared.Kernel`             | 🟡     | No coordinate types yet                                                                   |
| `Shared.Application`        | 🟢     | Unit of work, lock manager, `Caller` and `ICallerResolver`, pagination DTOs               |
| `Shared.Infrastructure`     | 🟢     | Lock manager over Garnet                                                                  |
| `Shared.HttpApi`            | 🟢     | Caller authorization, localized problem details (`en`/`ru`/`kk`), API versioning (`/api/v1`, `/api/versions`), pagination, per-version OpenAPI/Scalar |
| Humans module               | 🟢     | `Domain`, `Application`, `Infrastructure`, `HttpApi`; wired into the host                                                                             |
| Geography module            | ⚪     |                                                                                                                                                       |
| BinVentory module           | ⚪     |                                                                                                                                                       |
| Sensorium module            | ⚪     |                                                                                                                                                       |
| TimeMachine module          | ⚪     |                                                                                                                                                       |
| TruckBrain module           | ⚪     |                                                                                                                                                       |
| ChipTune module             | ⚪     |                                                                                                                                                       |
| `OpenKoqis.Server`          | 🟡     | `src/Host/OpenKoqis.Server`: legacy MongoDB controllers, MQTT, configurable CORS, Scalar at `/api/docs`, the Humans module                           |
| `OpenKoqis.AppHost`         | 🟡     | `src/Host/OpenKoqis.AppHost`: Mongo, Mosquitto, Postgres, Ory Kratos (+ Mailpit), Garnet                                                              |
| `OpenKoqis.ServiceDefaults` | 🟢     | `src/Host/OpenKoqis.ServiceDefaults`                                                      |
| Architecture tests          | ⚪     | Humans and `Shared` have unit and integration tests; no architecture tests                |
