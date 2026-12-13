# Device Provisioning

How a blank sensor board becomes a device the API knows, the broker trusts, and an installer can bind to a bin — and
the contracts the firmware, the API and the `openkoqis` CLI each have to meet for that to work.

> [!warning] This is not documentation of the current codebase.
> It describes the **desired** provisioning flow, not what is implemented today. See [README.md](README.md) for the
> convention, and the status table at the bottom of this document for how far along each piece is.

The entities involved — `Device`, `BinInstall`, `FirmwareRelease`, `ConnectivityProfile` — are
defined in [domain-model.md](domain-model.md) and [data-model.md](data-model.md). BinVentory owns devices, their broker
logins and their installation on bins; Sensorium ingests everything they send; ChipTune owns firmware and network
profiles, and is only needed where boards are flashed in-house. This document covers how they are used.

[device-provisioning.html](device-provisioning.html) presents the same contracts as a page with diagrams, for the
hardware engineer and the bench operator. This document is the source of truth; when they differ, the page is wrong.

## Principles

- **A device is not a bin.** Flashing creates a `Device`. Installing it on site binds it to a `Bin` through a
  `BinInstall`. Replacing a broken unit is a new installation on the same bin, and the bin's history is untouched.
- **Register, flash, verify, activate.** Every bench step is idempotent on the chip's `HardwareId`. Running the CLI
  again on the same board resumes; it never creates a second device.
- **One broker login per device.** Each device has its own MQTT credential, allowed only on `devices/{deviceId}/#`.
  No secret shared between devices is ever in firmware.
- **Connectivity is a profile.** Network settings are a named `ConnectivityProfile` chosen per batch, not typed in per
  device. What a profile can be is limited by what the firmware release supports.

Requirements below are marked **MUST** (required for a first working deployment), **SHOULD** (expected, can be
deferred) or **LATER** (required before a city-wide rollout).

## Parties

```mermaid
flowchart LR
    Device["Bin device<br/>ESP32 + firmware"]
    Cli["openkoqis CLI<br/>provisioning bench"]
    Api["OpenKoqis API"]
    Dashboard["Dashboard"]
    Kratos["Ory Kratos<br/>(internal)"]
    Broker["MQTT broker<br/>Mosquitto"]

    Device <-- "USB serial: flash, config" --> Cli
    Cli <-- "HTTPS (Bearer session)" --> Api
    Api -- "auth flows & session validation" --> Kratos
    Api -- "SignalR: live events" --> Dashboard
    Device -- "MQTT, own login" --> Broker
    Api -- "subscribes devices/+/#, manages logins" --> Broker
```

The board talks to the CLI once, over USB, and to the broker for the rest of its life. The dashboard never creates
devices: it learns of them from live events and binds them to bins.

## Flow

```mermaid
sequenceDiagram
    autonumber
    participant D as Bin device
    participant C as CLI
    participant A as API
    participant B as Broker
    participant U as Dashboard

    rect rgba(128,128,128,0.08)
    Note over C,A: Once per operator
    C->>A: login (/api/v1/auth/* via Ory Kratos)
    A-->>C: session token (Bearer)
    C->>A: GET connectivity profiles, firmware releases
    A-->>C: profiles, releases
    end

    rect rgba(128,128,128,0.08)
    Note over D,U: Per device, on the bench
    C->>D: read MAC via ROM bootloader
    D-->>C: HardwareId
    C->>A: POST /devices { hardwareId, model }
    A-->>C: 201 deviceId (200 if already known)
    A--)U: DeviceRegistered
    C->>D: flash bootloader, partitions, app
    C->>D: HELLO
    D-->>C: firmware, capabilities, radios
    C->>A: POST /devices/{id}/flashed
    C->>A: POST /devices/{id}/credentials
    A->>B: create login, allow devices/{id}/#
    A-->>C: username + password (once)
    C->>D: SET_CONFIG { deviceId, mqtt, connectivity }, COMMIT
    D->>D: save config, lock provisioning, reboot
    D->>B: CONNECT with own login, publish hello
    B->>A: hello
    A--)U: DeviceProvisioned
    C->>A: GET /devices/{id} until Provisioned
    end

    rect rgba(128,128,128,0.08)
    Note over D,U: On site, later
    U->>A: POST /bin-installs { deviceId, bin }
    A-->>U: approved, device Installed
    D->>B: devices/{id}/telemetry
    B->>A: telemetry → Bin.CurrentTelemetry, BinHistory
    end
```

## Device lifecycle

| State         | Set by                               | When                                                                |
|---------------|--------------------------------------|---------------------------------------------------------------------|
| `Registered`  | CLI, `POST /devices`                 | Hardware id read from the chip, before anything is flashed          |
| `Flashed`     | CLI, `POST /devices/{id}/flashed`    | Firmware written and the board answered the handshake               |
| `Provisioned` | API, on the device's first `hello`   | The board joined its network and logged in to the broker            |
| `Installed`   | API, when a `BinInstall` is approved | The device is bound to a bin                                        |
| `Disabled`    | `POST /devices/{id}/disable`         | Broker login suspended; `/enable` restores it                       |
| `Retired`     | `POST /devices/{id}/revoke`          | Broker login deleted; the hardware id can never be registered again |
| `Failed`      | CLI, `POST /devices/{id}/failed`     | A bench step failed; registering the board again resumes it         |

A device that arrives already flashed skips `Flashed`. Closing an installation moves `Installed` back to
`Provisioned`. Enabling a disabled device returns it to `Installed` or `Provisioned`; retiring is final. The full transition rules are on `Device` in
[data-model.md](data-model.md).

## Hardware contract

The interfaces the firmware in `OpenKoqis.Embedded` must provide. Board choice, sensors and enclosure are the hardware
engineer's; this is only what the CLI and the API depend on.

### HW-01 — Platform · MUST

ESP32 family with at least 4 MB of flash. The partition table holds `nvs` — configuration lives in the NVS namespace
`okq` — and two application slots, `ota_0` and `ota_1`, so OTA updates need no re-partitioning.

### HW-02 — Hardware id · MUST

The hardware id is the eFuse base MAC, formatted `<chip>-<12 lowercase hex>` (`esp32s3-7cdfa1b2c3d4`). The firmware
reports exactly the value the ROM bootloader reports, because the CLI reads it from a blank chip and registers it
before flashing.

### HW-03 — Provisioning mode · MUST

When the `okq` namespace is empty, the firmware opens the provisioning protocol on the USB serial port: 115200 8N1,
one JSON object per line. A provisioned device never opens it.

### HW-04 — Serial provisioning protocol · MUST

Every reply is `{"ok":true,…}` or `{"ok":false,"error":"…"}`. Nothing is persisted before `COMMIT`.

```text
→ {"cmd":"HELLO"}
← {"ok":true,"proto":1,"hardwareId":"esp32s3-7cdfa1b2c3d4","model":"bin-sensor-s3",
   "fw":"1.0.0","radios":["wifi"],"capabilities":["fillLevel","temperature","smoke"],
   "provisioned":false}

→ {"cmd":"SET_CONFIG","config":{
     "deviceId":"01936d3f-9c2a-7e1b-a4f0-5d2c8e19b7a3",
     "mqtt":{"host":"mqtt.openkoqis.example","port":8883,"tls":true,
             "username":"01936d3f-9c2a-7e1b-a4f0-5d2c8e19b7a3","password":"…"},
     "connectivity":{"type":"wifi","ssid":"OpenKoqis-Demo","security":"wpa2-psk","psk":"…"},
     "telemetryIntervalSec":900}}
← {"ok":true}

→ {"cmd":"SELFTEST"}
← {"ok":true,"fillLevel":12,"temperatureC":21.4,"smoke":false}

→ {"cmd":"COMMIT"}
← {"ok":true,"rebooting":true}
```

`FACTORY_RESET` is also accepted, in provisioning mode only. `SET_CONFIG` rejects a `connectivity.type` that is not in
the device's `radios`.

### HW-05 — Physical action to re-provision · MUST

Holding the service button for 10 s at power-up wipes the `okq` namespace and reopens provisioning mode. A USB cable
alone is never enough to reconfigure an installed device.

### HW-06 — Connectivity from configuration · MUST

The firmware selects its network driver from `connectivity.type`, and `HELLO` lists every type the build supports.
A first deployment needs `wifi` with WPA2-PSK.

Wi-Fi and LTE-M devices speak MQTT to the broker directly. A LoRaWAN device cannot: it sends small binary frames to a
LoRaWAN network server, which forwards them to MQTT. Supporting LoRaWAN therefore needs a payload codec on that server
in addition to the profile type.

### HW-07 — MQTT session · MUST

- Client id is the `deviceId`; username and password come from the configuration.
- TLS on port 8883 when `mqtt.tls` is true.
- QoS 1, keepalive 60 s.
- Last will: `offline` on `devices/{deviceId}/status`, retained. After connecting, publish `online` there, retained.

### HW-08 — Topics and payloads · MUST

```text
devices/{deviceId}/hello       {"fw":"1.0.0","capabilities":["fillLevel","temperature","smoke"],"radio":"wifi","rssi":-58}
devices/{deviceId}/telemetry   {"fillLevel":63,"temperatureC":18.5,"smoke":false,"gatheredAt":"2026-11-28T09:15:00Z"}
devices/{deviceId}/alert       {"type":"Smoke","gatheredAt":"2026-11-28T09:15:02Z"}
devices/{deviceId}/status      online | offline   (retained)
```

- `fillLevel` is an integer percent, `0`–`100`; `temperatureC` is degrees Celsius.
- A reading carries only the fields the device has a capability for.
- `gatheredAt` is ISO-8601 UTC after an SNTP sync. Without a synced clock it is left out and the API uses the time it
  received the message.
- `hello` on every connect, `telemetry` every `telemetryIntervalSec`, `alert` as soon as the smoke sensor trips.

### HW-09 — Secrets stay on the device · MUST

The network password and the MQTT password never appear on serial output, in logs, in `HELLO` or in any MQTT payload.

### HW-10 — Release manifest · MUST

Every build ships a `manifest.json` beside its binaries. The CLI flashes from it and checks every hash; the API stores
it as a `FirmwareRelease`.

```json
{
  "name": "bin-sensor",
  "version": "1.0.0",
  "model": "bin-sensor-s3",
  "chip": "esp32s3",
  "protocol": 1,
  "radios": ["wifi"],
  "files": [
    { "offset": "0x0",     "path": "bootloader.bin",      "sha256": "…" },
    { "offset": "0x8000",  "path": "partition-table.bin", "sha256": "…" },
    { "offset": "0x10000", "path": "bin-sensor.bin",      "sha256": "…" }
  ]
}
```

### HW-11 — Poor coverage · SHOULD

Reconnect with exponential backoff capped at 5 minutes. While offline, buffer up to 32 readings and send them oldest
first, each with its original `gatheredAt`.

### HW-12 — Production hardening · LATER

- Secure boot v2 and flash encryption, enabled at `COMMIT`.
- On-device key generation and a `CSR` command, so the API signs a client certificate and the broker authenticates
  devices with mTLS instead of passwords.
- OTA updates into the spare application slot, rolled back on a failed boot.

## API contract

### API-01 — Endpoints · MUST

| Endpoint                                       | Needs                         | Module     | Does                                                                         |
|------------------------------------------------|-------------------------------|------------|------------------------------------------------------------------------------|
| `POST /api/devices`                            | `device:create`               | BinVentory | Register by hardware id: `201` new, `200` known (same id), `409` retired     |
| `GET /api/devices?state=&unassigned=`          | `device:read`                 | BinVentory | List; feeds the dashboard's unassigned devices                               |
| `GET /api/devices/{id}`                        | `device:read`                 | BinVentory | State, `LastSeenAt`, active installation                                     |
| `GET /api/devices/by-hardware-id/{hardwareId}` | `device:read`                 | BinVentory | Lookup from the bench                                                        |
| `POST /api/devices/{id}/flashed`               | `device:create`               | BinVentory | `{ firmwareVersion }` → `Flashed`                                            |
| `POST /api/devices/{id}/failed`                | `device:create`               | BinVentory | `{ step, reason }` → `Failed`                                                |
| `POST /api/devices/{id}/disable`               | `device:disable`              | BinVentory | Suspend the broker login → `Disabled`; `/enable` restores it                 |
| `POST /api/devices/{id}/revoke`                | `device:revoke`               | BinVentory | Delete the broker login, close the installation → `Retired`                  |
| `POST /api/devices/{id}/credentials`           | `device:create`               | BinVentory | Grant broker access; returns host, port, TLS, username and the password once |
| `GET /api/firmware-releases?model=&channel=`   | `firmware:read`               | ChipTune   | List releases; `/{id}/files/{path}` serves binaries                          |
| `POST /api/firmware-releases`                  | `firmware:publish`            | ChipTune   | Publish a release from its manifest and files                                |
| `GET /api/connectivity-profiles`               | `connectivity-profile:read`   | ChipTune   | List without secrets; `POST` / `PUT` need `write`                            |
| `GET /api/connectivity-profiles/{id}/secret`   | `connectivity-profile:reveal` | ChipTune   | The plain secret, for the CLI; every call is audited                         |
| `POST /api/bin-installs`                       | `bin-install:create`          | BinVentory | `{ deviceId, binId }` or `{ deviceId, newBin }` → `Pending`                  |
| `POST /api/bin-installs/{id}/approve`          | `bin-install:approve`         | BinVentory | Activates the installation → device `Installed`; `/reject` likewise          |

A **Provisioning operator** role holds `device:create,read`, `firmware:read` and
`connectivity-profile:read,reveal`.

### API-02 — Broker logins · MUST

The broker is the source of truth for who may connect; the API stores no password, hash or key. Device commands carry
out their effect on the broker through one port in BinVentory's infrastructure:

```csharp
public interface IDeviceBrokerAccess
{
    ValueTask<DeviceAccessGrant> GrantAsync(DeviceId device, GrantRequest request, CancellationToken ct);
    ValueTask DisableAsync(DeviceId device, CancellationToken ct);
    ValueTask EnableAsync(DeviceId device, CancellationToken ct);
    ValueTask RevokeAsync(DeviceId device, CancellationToken ct);
}
```

A deployment runs exactly one adapter, chosen by what its hardware supports:

- **Password (first deployment).** Grant generates a random password of at least 32 bytes and creates or replaces the
  device's client in Mosquitto through the dynamic-security control topic, with a role that allows publish and
  subscribe on `devices/{deviceId}/#` and nothing else. Disable and enable map to dynamic security's `disableClient` and
  `enableClient`; revoke deletes the client and disconnects it.
- **Certificate (API-09).** Grant signs a CSR generated on the device; the broker authenticates with mTLS and applies
  the same access rule. Disable and enable remove and restore the access rule; revoke revokes the certificate.

Granting again replaces the previous login, so re-provisioning a board is always safe. The grant's secret passes
through the API once, to the provisioning bench, and is not kept.

### API-03 — Broker configuration · MUST

- Anonymous access is off.
- The API has its own service login, which subscribes to `devices/+/#` and manages device clients.
- Devices connect on the TLS listener, 8883. The plain listener, 1883, is reachable only inside the cluster.

### API-04 — Ingestion · MUST

Sensorium consumes `devices/+/#` and is the only module that reads MQTT. The device id is segment 1 of
`devices/{deviceId}/…`. Each message is validated, routed through Sensorium's own routing table and, for telemetry,
cleaned of noise, as described in [domain-model.md](domain-model.md). Messages for an unknown or retired device are
dropped and counted. What Sensorium accepts it publishes as events; BinVentory and TimeMachine act on those.

| Topic       | Effect                                                                                                                                                                             |
|-------------|------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `hello`     | Update `FirmwareVersion` and `LastSeenAt`. The first `hello` of a `Registered` or `Flashed` device moves it to `Provisioned`                                                       |
| `telemetry` | With an active installation: publish `BinReadingAccepted`, which updates `Bin.CurrentTelemetry` and appends `BinHistory` when TimeMachine is on. Without: update `LastSeenAt` only |
| `alert`     | Raise the alert on the installed bin at once; alerts are never filtered                                                                                                            |
| `status`    | `offline` for longer than two telemetry intervals raises `Disconnected` on the installed bin                                                                                       |

### API-05 — Live events · MUST

A SignalR hub at `/hubs/devices` publishes `DeviceRegistered`, `DeviceProvisioned` and `DeviceStateChanged`. Each event
carries the device id, hardware id, state, operator, station and firmware version, so the dashboard can show a new
device without a further request.

### API-06 — CLI sign-in · MUST

The CLI authenticates through the OpenKoqis API (`/api/v1/auth/*`, backed by internal Ory Kratos) and sends the
returned session token in `Authorization: Bearer <token>` on subsequent requests. The CLI also sends
`X-Provisioning-Station` on every request; the API records it, with the operator, on everything the request creates.

### API-07 — Published contract · MUST

Every API release publishes its OpenAPI document (`/openapi/v1.json`, …) as a release artifact, and `GET /api/versions`
returns the supported and deprecated API versions. Breaking changes to the endpoints in API-01 bump the major version,
because a separately released CLI depends on them.

### API-08 — Firmware storage · SHOULD

Binaries live in object storage and are downloaded through short-lived links the API returns. Publishing a release is
rejected when a file does not match its manifest hash.

### API-09 — Certificates · LATER

`POST /api/devices/{id}/certificate` signs a CSR from the device (HW-12). The broker moves to mTLS and maps the
certificate's common name to the device id. Topics and access rules do not change.

## CLI

`openkoqis` is a .NET tool built on System.CommandLine and Spectre.Console. It has its own repository and solution,
`OpenKoqis.Cli`, with its own releases: it ships to bench operators' machines, bundles a native flasher, and is
changed by whoever owns the hardware as much as by API developers. Flashing goes through a pinned `espflash` binary
behind an `IFlasher` interface; supporting another chip family replaces only that.

The CLI never references API code. Its HTTP client is generated from the OpenAPI document the API publishes (API-07),
pinned to an API major version. At `login` it reads the server's version and refuses to run against a different
major version.

### Contexts

Like `kubectl`, the CLI works against a named **context**: one OpenKoqis backend, the identity signed in to it, and the
defaults used there. Most operators have exactly one; anyone who works with more than one city, or with staging and
production, switches between them by name.

A device's id and broker login belong to the backend that issued them. Provisioning against the wrong context puts a
city's device on another city's broker, so every command that writes shows the active context and its host first.

```text
$ openkoqis login
? OpenKoqis host: https://api.almaty.openkoqis.example
? Context name: almaty
  Open https://auth.almaty.openkoqis.example/realms/openkoqis/device
  and enter the code QXRT-KLMP
  Waiting for approval… ✓ signed in as field.tech (Provisioning operator)
? Name this station: bench-01
  ✓ Context almaty created and set as current

$ openkoqis context list
  CURRENT  NAME     HOST                                   USER
  *        almaty   https://api.almaty.openkoqis.example   field.tech
           staging  https://api.staging.openkoqis.example  field.tech

$ openkoqis context use staging
  ✓ Switched to context staging
```

The context is chosen in this order: the `--context <name>` flag on any command, then the `OPENKOQIS_CONTEXT`
environment variable, then `current_context` in the configuration file. The CLI signs in through the browser and never
handles a password.

### Connectivity profiles

Created once per network; the secret goes straight to the server.

```text
$ openkoqis profile create wifi --name demo-wifi
? SSID: OpenKoqis-Demo
? Security: › WPA2-PSK   WPA2-Enterprise (EAP-TLS)
? Password: ••••••••••••
  ✓ Profile demo-wifi saved (wifi, v1)
```

### Provisioning a board

```text
$ openkoqis provision --profile demo-wifi
  Context   almaty · https://api.almaty.openkoqis.example
  Firmware  bin-sensor 1.0.0 · esp32s3 · stable
  Profile   demo-wifi (wifi)
  Port      /dev/cu.usbmodem1101 (ESP32-S3, auto-detected)

  [1/7] Read hardware id      esp32s3-7cdfa1b2c3d4                  0.8s
  [2/7] Register device       01936d3f-9c2a-… (new)                 0.3s
  [3/7] Flash firmware        1.0.0 · 1.21 MB · sha256 ✓            24.6s
  [4/7] Handshake             fill, temperature, smoke · wifi       1.1s
  [5/7] Issue MQTT login      devices/01936d3f-9c2a-…/#             0.2s
  [6/7] Write config, reboot  wifi: OpenKoqis-Demo                  2.4s
  [7/7] Wait for first hello  online · RSSI −58 dBm                 6.9s
  ✓ Provisioned esp32s3-7cdfa1b2c3d4 in 36.3s
```

- Before flashing, the CLI rejects a profile whose type is not in the release's `Radios`.
- On a board that is already registered, step 2 reports `(known)` and keeps the id.
- Step 3 is skipped when the handshake already reports the target firmware, unless `--force-flash` is given.
- Step 5 always issues a fresh login.
- A failed step is reported with `POST /devices/{id}/failed`; running `provision` again resumes from step 1.

### Batch mode

`--ports all --watch` provisions every connected board in parallel and keeps watching for new ones.

```text
$ openkoqis provision --profile demo-wifi --ports all --watch
  Watching USB ports. Plug in boards; Ctrl+C to stop.

  usbmodem1101  esp32s3-7cdfa1b2c3d4  ✓ provisioned                      36s
  usbmodem1201  esp32s3-7cdfa1b2c9e0  ⟳ flashing 61%
  usbmodem1301  esp32s3-7cdfa1b2d011  ✗ no hello within 60s · marked Failed

  Session: 41 provisioned · 2 failed · avg 38s
```

### Commands

| Command                                                                                                                                | Does                                                                              |
|----------------------------------------------------------------------------------------------------------------------------------------|-----------------------------------------------------------------------------------|
| `login [--host <url>] [--context <name>]`                                                                                              | Sign in; on a new host, ask for a context name and a station                      |
| `context list\|current\|use <name>\|rename <old> <new>\|delete <name>`                                                                 | Manage contexts                                                                   |
| `logout` · `whoami`                                                                                                                    | Clear the current context's token · show user, role, context, host and station    |
| `config get\|set <key> [value]`                                                                                                        | Settings of the current context: `station`, `default_profile`, `firmware_channel` |
| `ports`                                                                                                                                | Connected boards with chip type and hardware id                                   |
| `profile list\|show\|create <type>\|delete`                                                                                            | Manage connectivity profiles: `wifi`, `cellular`, `lorawan`                       |
| `firmware list [--model] [--channel]`                                                                                                  | Releases available for a model                                                    |
| `provision [--profile] [--firmware <version\|stable\|beta>] [--port <path> \| --ports all] [--watch] [--force-flash] [--json] [--yes]` | Provision one board, or every connected board                                     |
| `device list [--unassigned] [--state <state>]`                                                                                         | Devices the API knows                                                             |
| `device show <id\|hardwareId>`                                                                                                         | State, last seen, bin, firmware, who provisioned it                               |
| `device disable\|enable <id>`                                                                                                          | Suspend or restore the device's broker login                                      |
| `device revoke <id>`                                                                                                                   | Retire the device and revoke its broker login                                     |

### Configuration

```toml
# ~/.config/openkoqis/config.toml, or the path in OPENKOQIS_CONFIG
current_context = "almaty"
cache_dir       = "~/.cache/openkoqis/firmware"

[contexts.almaty]
host             = "https://api.almaty.openkoqis.example"
station          = "bench-01"
default_profile  = "city-ltem"
firmware_channel = "stable"

[contexts.staging]
host             = "https://api.staging.openkoqis.example"
station          = "bench-01"
default_profile  = "demo-wifi"
firmware_channel = "beta"
```

Each context's tokens are kept in the operating system's keychain under the context name, never in this file. The
firmware cache is shared: a release is identified by its hashes, not by the backend it came from.

### Exit codes

| Code | Meaning                                          |
|------|--------------------------------------------------|
| `0`  | Every board provisioned                          |
| `1`  | Invalid arguments                                |
| `2`  | No context, not signed in, or missing permission |
| `3`  | No board found, or a serial error                |
| `4`  | Flashing or hash check failed                    |
| `5`  | API error                                        |
| `6`  | A board never came online                        |

## Open questions

- **Install client** — whether `BinInstall` requests come from the dashboard on a phone or from a field app that scans
  the device's label and reads GPS. See [domain-model.md](domain-model.md).
- **Labels** — whether the CLI prints a QR label with the device id at the end of provisioning, and on what printer.
- **Devices flashed by a vendor** — they need no ChipTune, but still need their device id and broker login written to
  them. Whether the CLI does that with a `provision` that skips flashing, or the vendor receives ids and logins in bulk,
  is undecided.

## Implementation status

Markers: ⚪ planned · 🟡 partial, diverges from this document · 🟢 matches this document.

| Item                            | Status | Notes                                                                            |
|---------------------------------|--------|----------------------------------------------------------------------------------|
| Firmware (HW-01 – HW-12)        | ⚪     | Separate repository, `OpenKoqis.Embedded`                                        |
| BinVentory device endpoints     | ⚪     |                                                                                  |
| ChipTune endpoints              | ⚪     |                                                                                  |
| Broker logins and ACLs          | ⚪     | Mosquitto runs with `allow_anonymous true`                                       |
| Sensorium ingestion             | 🟡     | `MqttClientService` exists but is never started; topics are not `devices/{id}/…` |
| Live events                     | ⚪     |                                                                                  |
| Published OpenAPI contract      | 🟡     | Per-version `/openapi/v1.json` and `GET /api/versions` exist; release artifact pending |
| CLI auth via `/api/v1/auth/*`   | 🟢     | Ory Kratos behind the API supports `Authorization: Bearer <sessionToken>`              |
| `openkoqis` CLI                 | ⚪     | Separate repository, `OpenKoqis.Cli`                                                   |
