# Shared Libraries

Cross-cutting building blocks shared across OpenKoqis modules. Shared owns **types and plumbing**, never module-specific domain instances — dependency arrows always point *into* `Shared` and never back out.

## Projects

```
src/Shared/
  OpenKoqis.Shared.Kernel/          Domain primitives with zero solution dependencies
  OpenKoqis.Shared.Application/     Cross-module application ports and DTOs
  OpenKoqis.Shared.Infrastructure/  Infrastructure adapters for shared ports (Garnet/Redis locks)
  OpenKoqis.Shared.HttpApi/         Web-layer plumbing (authorization, problem details, localization, versioning, OpenAPI, paging)
  Tests/                            Unit and Testcontainers integration tests (TUnit)
```

---

## `OpenKoqis.Shared.Kernel`

Depends only on `ErrorOr`. Contains:

- **Base types:** `Entity<TId>`, `ValueObject`, `IEntityId<TSelf, TValue>`.
- **Shared strongly-typed IDs:** `UserId`, `LocationId` (IDs referenced across module boundaries).
- **Validation rules:** `EmailRules`, `PhoneNumberRules`, `NameRules`, `SystemNameRules`.
- **Authorization vocabulary:**
  - `Resource` — named resource with its allowed permissions.
  - `IResourceCatalog` — implemented by each module to register its resources at startup.
  - `Access` — `resource:permission,permission` value object with `Parse`, `Merge` (grant-only union), `Allows`, `Covers`, and `*` glob matching (`Glob`).

---

## `OpenKoqis.Shared.Application`

Depends on `Shared.Kernel`. Contains:

- **Security:** `Caller` (the resolved actor on a request: `UserId`, `IsRoot`, `EffectiveAccess`), `ICallerResolver`, and `CallerErrors`.
- **Persistence:** `IUnitOfWork` (`SaveChangesAsync`).
- **Distributed locking:** `ILockManager`, `LockLease`, `LockManagerExtensions`.
- **Pagination:** `PaginatedRequestDto`, `PaginatedResponseDto<T>`, `PaginationErrors`.

---

## `OpenKoqis.Shared.Infrastructure`

Depends on `Shared.Application`. Registered via `AddSharedInfrastructure(configuration)`:

- **Distributed lock manager (`RedisLockManager`):** Uses `StackExchange.Redis` over `ConnectionStrings:openkoqis-cache` (Garnet in Aspire) with configurable `LockOptions` (`Locks` section).

---

## `OpenKoqis.Shared.HttpApi`

Depends on `Shared.Application`. Registered via `AddSharedHttpApiSettings()` and `AddOpenKoqisOpenApi()`:

- **Caller authorization (`Authorization/`):**
  - `.RequireAccess(resource, permission)` and `.RequireCaller()` endpoint conventions.
  - `CallerAuthorizationHandler` resolves `Caller` once per request via `ICallerResolver`, caches it on `HttpContext` (`HttpContext.GetCaller()`), and evaluates `Access.Allows` (with root bypass).
- **Problem details & error localization (`Results/`, `Localization/`):**
  - `ErrorResults.ToProblem()` converts `ErrorOr` errors into localized RFC 9457 `ProblemDetails` with a stable `code` extension and `errors` array for multi-error responses.
  - `ErrorLocalizer` aggregates per-module `IStringLocalizer<T>` `.resx` catalogs registered via `AddErrorLocalization<TResource>()` and substitutes `{Key}` placeholders from `Error.Metadata`.
  - Negotiates `en` (default), `ru`, and `kk` from `Accept-Language` and writes `Content-Language`.
- **Unified major API versioning (`Versioning/`, `Routing/`):**
  - Single host-wide major version catalog (`ApiVersions.All` / `IApiVersionCatalog`).
  - `MapApiV1()`, `MapApiVersion(version)`, and `MapApiVersions(...)` bind `/api/v{version:apiVersion}`.
  - Emits `api-supported-versions` / `api-deprecated-versions` plus RFC 9745 `Deprecation`, RFC 8594 `Sunset`, and `Link` headers for deprecated versions.
  - Exposes unversioned `GET /api/versions` via `MapApiVersionDiscovery()`.
  - Returns localized `ApiVersion.Unsupported` / `ApiVersion.Invalid` problem details for unknown or malformed versions.
- **OpenAPI (`OpenApi/`):**
  - Serves one OpenAPI document per declared version (`/openapi/v1.json`, …) with the `Bearer` security scheme, excluding legacy unversioned MVC controllers.
- **Pagination (`Routing/`):**
  - `PageQuery` and `PageResponse<T>` for list endpoints.

---

## Tests

```bash
# Unit tests
dotnet run --project src/Shared/Tests/OpenKoqis.Shared.Kernel.UnitTests
dotnet run --project src/Shared/Tests/OpenKoqis.Shared.HttpApi.UnitTests

# Integration tests (Docker required — starts Garnet via Testcontainers)
dotnet run --project src/Shared/Tests/OpenKoqis.Shared.Infrastructure.IntegrationTests
```
