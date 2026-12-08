# Contributing to the OpenKoqis Guideline

## 📂 Project Layout

* `src/Host/OpenKoqis.Server` — the web host (ASP.NET Core): `Program.cs`, the legacy MongoDB controllers, MQTT ingestion
* `src/Host/OpenKoqis.AppHost` — the Aspire orchestrator used for local development (see below); its `config/` folder holds the Keycloak realm (`config/keycloak/`) and the Mosquitto configuration (`config/mosquitto/`)
* `src/Host/OpenKoqis.ServiceDefaults` — shared OpenTelemetry/health-check/resilience wiring, referenced by the host
* `src/Modules/{Module}/` — one folder per module: `Domain`, `Application`, `Infrastructure`, `HttpApi`, and `Tests/` (currently Humans)
* `src/Shared/` — `Shared.Kernel`, `Shared.Application`, `Shared.Infrastructure`, `Shared.HttpApi`, and `Tests/`
* `src/OpenKoqis.Application`, `src/OpenKoqis.Domain` — the legacy layers holding Bins, Alerts, CleaningLogs and ShiftLogs

See [docs/project-structure.md](docs/project-structure.md) for how the projects depend on each other.

## 🚀 Development Environment (Aspire)

This is the way to run the project day-to-day. The section below on container building is for producing a publishable image, not for local development — you don't need Docker builds or a `Dockerfile` just to work on the code.

### Prerequisites
* [.NET 11 SDK](https://dotnet.microsoft.com/download) (the projects target `net11.0`)
* Docker Desktop (or a running Docker daemon)

### First-time setup
1. Copy the environment file and fill in the values it needs:
   ```bash
   cp src/Host/OpenKoqis.Server/.env.example src/Host/OpenKoqis.Server/.env
   ```
   This is read by the host (`OpenKoqis.Server`) at startup for its legacy MongoDB and MQTT settings — separate from the AppHost parameters below.

2. Set the database passwords used by the AppHost:
   ```bash
   dotnet user-secrets set "Parameters:mongo-password" "your-dev-password" --project src/Host/OpenKoqis.AppHost
   dotnet user-secrets set "Parameters:postgres-password" "your-dev-password" --project src/Host/OpenKoqis.AppHost
   ```
   The usernames default to `develop_admin` for both (see `src/Host/OpenKoqis.AppHost/appsettings.json`); override `Parameters:mongo-username` / `Parameters:postgres-username` the same way if needed.

   Nothing else needs configuring: the Keycloak client secret (`keycloak-client-secret`) is generated on first run, persisted, and shared between Keycloak and the host.

### Running the app WITH infrastructure
Open the solution in your IDE (Rider/VS/VS Code) and run the `OpenKoqis.AppHost` project.

Prefer the terminal? Install the [Aspire CLI](https://aspire.dev/docs/cli/install/) and run `aspire run` from `src/`, where `aspire.config.json` points at the AppHost.

This starts:
* `OpenKoqis.AppHost` — the orchestrator, which starts and wires together everything below
* `OpenKoqis.Server` — the web host, running directly (not containerized) for fast iteration/hot reload; it waits for Postgres and Keycloak and applies the Humans migrations on startup
* PostgreSQL — as a container; each module owns a schema in it
* Keycloak — as a container, importing the `openkoqis` realm from `src/Host/OpenKoqis.AppHost/config/keycloak/`
* Garnet (Redis-compatible store) — as a container, used for distributed locks
* MongoDB — as a container, with a persistent data volume; used by the legacy controllers
* Mosquitto (MQTT broker) — as a container, using the config under `src/Host/OpenKoqis.AppHost/config/mosquitto/`

The AppHost prints a link to the **Aspire dashboard**, where you can see logs, traces, metrics, and resource status for everything above — you don't need Seq/Prometheus/Grafana locally, the dashboard covers OpenTelemetry viewing for development.

> Note: the Docker-based build below (`dotnet publish ... /t:PublishContainer`) is for producing a release artifact, not for development — always use Aspire locally.

### Creating the root administrator

While no root user exists, the host logs a one-time setup token at startup (or uses `Humans:RootSetup:Token` when it is set). Send it as `SetupToken` in `POST /api/v1/auth/root` to create the root account; the interactive API reference is at `/docs` in Development.

## 🧪 Tests

Test projects live under `src/**/Tests/` and use [TUnit](https://tunit.dev). Run one with:

```bash
dotnet run --project src/Modules/Humans/Tests/OpenKoqis.Humans.Domain.UnitTests
```

The `*.IntegrationTests` projects start PostgreSQL, Keycloak, or Garnet through Testcontainers and need Docker running.

## ✅ Code Style & Pre-commit Hooks

This repo uses [Husky.Net](https://github.com/alirezanet/husky.net) to run `dotnet format` on staged `.cs` files before each commit. The git hook installs itself automatically the first time you restore or build the solution (`dotnet build`/`dotnet restore`) — no extra setup command needed.

If a commit is rejected, it means `dotnet format` found style violations; re-stage the files it fixed and commit again.

## 🐳 Container Building (No Dockerfile Required)

This project leverages native .NET container support. You do not need a `Dockerfile` to build or package this application into a container image.

### Prerequisites
* [.NET 10.0 SDK](https://dotnet.microsoft.com/download) (or newer)
* [Docker Desktop](https://docker.com) or a running Docker daemon

### How to Build the Container Image
Run the following standard .NET CLI command in `src/Host/OpenKoqis.Server` to build and publish the application directly to your local Docker daemon:

```bash
dotnet publish --os linux --arch x64 -c Release /t:PublishContainer
```

or for ARM machines like Apple Silicon:

```bash
dotnet publish --os linux --arch arm64 -c Release /t:PublishContainer
```

> Note: use only `-c Release` as for development purpose Aspire is using

### Running Your Container
Once the build completes, you can run your newly created image locally using standard Docker commands:

```bashs
docker run -d -p 8080:8080 --name open-koqis.api open-koqis.api
```

### Why no Dockerfile?
We use the official Microsoft built-in container support. This reduces repository maintenance, keeps base images automatically updated with the SDK, and simplifies cross-platform targeting (`--os linux --arch x64`) directly from the command line.
