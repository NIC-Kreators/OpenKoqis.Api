# Domain Model

Self-hosted garbage management system — bounded contexts, aggregates, and the
relationships between them.

> [!warning] This is not documentation of the current codebase.
> It describes the **desired** state of the domain, not what is implemented today.
> The project is in active development and `src/` lags behind — when the two
> disagree, the code is the thing that's wrong. See [README.md](README.md) for the
> convention, and the status table at the bottom of this document for how far along
> each piece is.

Field-level definitions (properties, types, value objects) live in
[data-model.md](data-model.md). This document covers only the shape of the domain:
what the contexts are, what lives in each, and how they reference each other.

## Contexts

Seven Bounded Contexts. Each has its own model and its own ubiquitous language; only
four of them are required for the system to function.

| Context | Status | Holds |
| --- | --- | --- |
| **Humans** | core | `Role`, `User`, `Identity` (Keycloak) |
| **BinVentory** | core | `Bin`, `BinGroup`, `Device`, `BinInstall` |
| **Sensorium** | core | No aggregates — the ingestion pipeline |
| **TruckBrain** | core | `RouteEngine`, `Route` |
| **Geography** | optional | `Location` |
| **TimeMachine** | optional | `BinCleaning`, `BinHistory`, `Alert` |
| **ChipTune** | optional | `FirmwareRelease`, `ConnectivityProfile` |

**Geography** can be switched off entirely — the system is usable with zero
`Location`s, with bins addressed purely by their coordinates. Every reference to a
location is therefore nullable by design, not by accident.

**TimeMachine** can be switched off too: it holds the historical and event-shaped
records (telemetry history, cleaning log, alerts). Without it, a bin still has a
current state; it just has no past.

**ChipTune** can be switched off as well: it tunes the chips — firmware builds and the
network settings written to boards. Devices that arrive already flashed are registered
and given broker logins in BinVentory without it.

Beneath the contexts sits the **Shared kernel**: the `Entity` / `ValueObject` base
types, common validation rules, coordinates, and the authorization vocabulary —
`Resource` and `Access`. It is not a context and owns no aggregates; every module may
depend on it, and it depends on none of them.

## Diagram

```mermaid
classDiagram
    namespace Shared {
        class Resource {
            <<Value Object>>
        }

        class Access {
            <<Value Object>>
            resource:permission,permission
        }
    }

    namespace Humans {
        class Identity {
            <<Aggregate Root>>
            may be external
        }

        class User {
            <<Aggregate Root>>
        }

        class Role {
            <<Aggregate Root>>
            RBAC + ABAC
        }
    }

    namespace Geography {
        class Location {
            <<Aggregate Root>>
        }
    }

    namespace BinVentory {
        class Bin {
            <<Aggregate Root>>
            IRoutingDestination
        }

        class BinGroup {
            <<Aggregate Root>>
            IRoutingDestination
        }

        class Device {
            <<Aggregate Root>>
            Capabilities
        }

        class BinInstall {
            <<Aggregate Root>>
            Pending / Approved / Rejected
        }
    }

    namespace Sensorium {
        class IngestionPipeline {
            <<Pipeline>>
            validate · route · clean
        }
    }

    namespace ChipTune {
        class FirmwareRelease {
            <<Aggregate Root>>
        }

        class ConnectivityProfile {
            <<Aggregate Root>>
            WiFi / Cellular / LoRaWan
        }
    }

    namespace TimeMachine {
        class BinCleaning {
            <<Aggregate Root>>
        }

        class BinHistory {
            <<Aggregate Root>>
        }

        class Alert {
            <<Aggregate Root>>
        }
    }

    namespace TruckBrain {
        class RouteEngine {
            <<Black Box>>
        }
    }

    Identity "1" --> "1" User : authenticates
    Role "0..1" --> "0..*" User : assigned to
    Role "0..*" --> "1" User : CreatedBy
    Role "1" *-- "1..*" Access : bundles
    User "1" *-- "0..*" Access : DedicatedAccess
    Access ..> Resource : granted on
    User "0..*" --> "0..1" Location : LocatedAt
    Bin "0..*" --> "0..1" Location : LocatedAt
    BinGroup "0..*" --> "0..1" Location : LocatedAt
    Bin "0..*" --> "0..1" BinGroup : CAN be in group
    Alert "0..*" --> "1" Bin : raised on
    BinCleaning "0..*" --> "1" Bin : performed on
    BinHistory "0..*" --> "1" Bin : recorded for
    RouteEngine ..> Bin : Destination
    RouteEngine ..> BinGroup : Destination
    BinInstall "0..*" --> "1" Device : installs
    BinInstall "0..*" --> "0..1" Bin : on
    Device "0..*" --> "1" User : RegisteredBy
    IngestionPipeline ..> Device : routes readings from
    IngestionPipeline ..> Bin : publishes readings for

    note for Location "Optional context. The app is fully usable with no Locations at all."
    note for RouteEngine "Unknown structure. Consumes IRoutingDestination, returns a Route."
    note for Bin "Caches CurrentTelemetry and ActiveAlert from TimeMachine — see Open questions"
```

## Humans (core)

**`Identity`** — Authentication, delegated to **Keycloak**. The domain stores no
credential of any kind; `User` keeps only the profile and authorization data that
belong to this system, linked to a Keycloak subject.

OpenKoqis works with the Keycloak it ships with, with no setup, and equally with a Keycloak the operator already runs:
one shared with other services, or federated from LDAP. From any Keycloak it needs only:

- four settings: base URL, realm, client id, client secret;
- one confidential client with direct access grants and a service account. The service account holds the
  `realm-management` roles `manage-users`, `view-users`, `query-users`, `query-clients`, `view-clients` and
  `manage-clients`; fine-grained admin permissions can narrow it to that one client;
- the realm's *Verify Profile* required action disabled, or first and last name optional in its user profile.
  OpenKoqis creates identities without names, and Keycloak's default profile blocks their sign-in.

It provisions no realm settings, mappers, realm roles or groups, and changes nothing outside its own client except the
users themselves. A Keycloak user maps to an `Identity` whose login is the username when that is a valid `Login`,
otherwise the email; a user with neither cannot be linked.

Access reaches tokens as client roles of that client: one role per `resource:permission`, and one composite role
`role-{id}` per `Role` holding its accesses. A user is mapped to its role's composite plus the roles of its dedicated
access, and Keycloak's built-in `resource_access.{clientId}.roles` claim carries the result. Changing a role reaches
every user assigned to it without touching them.

**`Role`** — A named bundle of at least one `Access` entry, each pairing a resource
with the permissions granted on it. Roles are a convenience for assigning the same
access to many users, not the authorization mechanism itself — `Access` is. A role
records the `User` who created it.

Authorization is **RBAC and ABAC together, or either one alone**. An operator can run
with roles only, with attribute rules only, or with both layered. Which the market
actually wants is unknown, so the model keeps all three viable rather than committing
early.

`Access` and `Resource` live in the Shared kernel, not in Humans: every module checks
access, while only Humans assigns it. Each module declares the resources it owns —
BinVentory says `bin` exists, Humans never learns what a bin is. The full list is
composed at startup for role-building UIs. See
[data-model.md](data-model.md) for the mechanism.

**`User`** — A person in the system, signing in with a `Login` — a username, an email,
or a phone number. Effective permissions are computed, not stored: `Role.Accesses`
merged with the user's own `DedicatedAccess`, one entry per resource, so a single user
can be granted something without inventing a role for them. Grants only ever add;
there is no deny. Soft-deleted with a 7-day retention window before the record
actually goes.

The **root** user is the escape hatch that bypasses the check. There is exactly one;
it has no role and no dedicated access, and neither can be changed.

A `User` is optionally `LocatedAt` a `Location` — the field is meaningless when
Geography is disabled.

## BinVentory (core)

**`Bin`** — The physical container, and the center of the model. Carries its own
coordinates so it is addressable with Geography switched off, its lifecycle `State`
(`Working` / `Cleaning` / `NotAvailable` / `Disabled`), and its `BinType`
(`Dumpster` / `CityBin`). It also caches the latest telemetry reading and the
currently-open alert for read performance.

**`BinGroup`** — A cluster of bins collected at one point — the case where a truck
servicing one of them services all of them, so routing should treat them as a single
stop. Holds a cached fill level computed from its members.

Both implement **`IRoutingDestination`**: the contract TruckBrain consumes. That is
the whole of the coupling between BinVentory and TruckBrain — a destination is a point
with a fill level and an id, not a `Bin`.

BinVentory also owns the hardware fitted to bins: what each device is, which bin it is
in, and whether it may talk. Devices and bins share an invariant — one device per bin,
one bin per device — and installing onto a new bin creates the bin, so they belong to
one model.

**`Device`** — The sensor unit fitted to a bin: one controller board with one hardware
id, one firmware and one broker identity, carrying several sensors. A device is not a
bin. It exists from the moment it is registered, long before anyone knows which bin it
will go into — and a bin outlives the devices fitted to it, since a broken unit is
replaced, not the bin. What a device can measure is its `Capabilities`; a bin's
telemetry is only as complete as the device currently in it.

A device moves through `Registered` → `Flashed` → `Provisioned` → `Installed` →
`Retired`, with `Failed` reachable from any bench state. A working device can be
`Disabled` and enabled again — stolen and recovered, under maintenance, sending junk.
Retiring is final: a retired device is never enabled again, and a board that comes
back to life is provisioned as a new device. The full lifecycle and who moves it are in
[device-provisioning.md](device-provisioning.md).

**`BinInstall`** — Binding a device to a bin on site. Requested by the installer,
either onto an existing bin or with the details of a new one (its coordinates are only
known in the field), then approved or rejected. An approved, not-yet-removed
`BinInstall` is the device's **active installation**. Two invariants: a bin has at
most one active installation, and so does a device. Removing a device closes the
installation and keeps it as the record of which device fed which bin, and when.

Credentials are not part of the model. The broker — or a certificate authority — is the
source of truth for who may connect, and OpenKoqis stores no password, hash or key.
What the domain decides is whether a device may talk; carrying that out on the broker
is the job of one infrastructure port, with a single adapter per deployment chosen by
what the hardware supports:

| Domain change         | Broker side                                             |
| ---                   | ---                                                     |
| Provisioned           | Grant: create a login allowed only on `devices/{id}/#`  |
| Disabled / enabled    | Suspend or restore that login                           |
| Retired               | Delete the login and disconnect the device              |

The secret exists in OpenKoqis only for the moment of granting: it is handed to the
provisioning bench once, written to the board, and forgotten.

## Sensorium (core)

The ingestion pipeline: every message a device sends passes through it on its way to
the rest of the system. It owns no aggregates, and it never decides anything about
devices or bins — it turns raw messages into readings that can be trusted.

```
MQTT → parse → validate → route → clean → "reading accepted for bin X"
                                              ├─→ BinVentory  (current state)
                                              └─→ TimeMachine (history)
```

- **Validate** — a reading that breaks a value object's rules (a fill level of `999`)
  is rejected outright. It is invalid, not an outlier.
- **Route** — Sensorium keeps its own in-memory routing table, device id → bin and
  capabilities, built from BinVentory's events (device registered, install approved or
  removed, device retired). Routing a message never calls another module. A message
  from an unknown device is dropped and counted; a device with no active installation
  only reports that it was seen.
- **Clean** — noise is removed per device from a short window of recent readings. The
  filter is deliberately asymmetric: a spike that falls back (`50, 95, 52`) is noise,
  but a drop that holds (`80, 10, 12`) is a cleaning and passes through — it is the
  event the system most needs to see.
- **Alerts bypass cleaning.** A smoke alert is published the moment it arrives.

Sensorium never sees a credential. The broker checks a device's login once, at
connect, and its access rules guarantee that only device X can publish on
`devices/X/…`; by the time a message reaches Sensorium, its topic already proves who
sent it.

The load is modest — 10,000 bins reporting every 15 minutes is about 11 messages a
second — so a single instance is the expected deployment. The filter's window lives
in memory, so running several instances requires every device's messages to reach
the same one; MQTT shared subscriptions do not guarantee that.

## ChipTune (optional)

Tunes the chips: what firmware a device runs and what network it joins. Today that
happens on the flashing bench; over-the-air firmware updates belong here too once
they exist. ChipTune knows devices only by id. Switched off, devices that arrive
already flashed are still registered and given logins in BinVentory.

**`FirmwareRelease`** — A published firmware build for one hardware model: version,
release channel, the radios it supports, and the hashed binaries to flash. Written once.

**`ConnectivityProfile`** — A named, versioned set of network settings written to
devices at provisioning: `WiFi`, `Cellular` or `LoRaWan`, each with its own settings
shape and an optional encrypted secret. Profiles live on the server so every operator
and every batch uses the same one by name.

## Geography (optional)

**`Location`** — A named place: a city, or a sub-area of one when a city is too large
to be covered as a single unit. Self-referencing via `ParentLocationId`, so the
hierarchy is arbitrarily deep without a separate `Area` type. A location is either a
single point or, given three or more points, an area.

Nothing in the system requires a `Location` to exist. `User`, `Bin`, and `BinGroup`
all reference it optionally, and disabling the context means those references are
simply never set.

## TimeMachine (optional)

Historical data only. BinVentory stays the source of truth for what is true *now* —
a bin's current telemetry, its open alert, when it was last cleaned all live on `Bin`.
TimeMachine exists so the record of what *was* true doesn't overwhelm the core.

That split is why the context is optional: history is the expensive part of the system,
most of it never read, and an operator who doesn't want to pay for it can switch
TimeMachine off and keep a fully working system.

**`BinCleaning`** — A fact: this bin was emptied at this time.

**`BinHistory`** — The telemetry log: one `BinState` reading per entry. This is the
high-volume table in the system, and the reason the context is separable — it is a
natural candidate for a time-series store rather than the relational one.

**`Alert`** — Raised when a bin needs attention: `AlmostFull`, `Disconnected`,
`SmokeDetected`, `LifeDetected`, `RealShitDetected`. Unlike the other two it has a
lifecycle — it is resolved, at a time, by a user — which makes it the one aggregate
here with an invariant worth protecting.

## TruckBrain (optional)

**`RouteEngine`** — A black box. Its internal structure is deliberately undecided:
route optimization is an algorithmic and geospatial problem, not a transactional one,
and it is expected to own storage suited to that.

What it must not do is reach into the other contexts. Its input is a set of
`IRoutingDestination`s plus explicit business constraints (shift length, alert
priority weighting, location eligibility) passed in as parameters. Its output is a
`Route` — an ordered list of destinations. Constraints are domain rules even though
the solver is not; they belong on the wire, not hardcoded in the algorithm.

Live driver positions and the continuous tracking stream stay inside TruckBrain. The
domain receives discrete facts back, never the raw feed.

## Open questions

- **`Route` ownership** — `Route` is listed under TruckBrain, but it's the one
  RouteEngine output the rest of the system needs to read (which truck goes where,
  in what order). Decide whether it's a TruckBrain aggregate the core queries, or a
  core aggregate TruckBrain writes into.

- **Attribute rules have no representation yet** — `Access` is `(Resource, Permissions)`
  with no attributes, so it can express "drivers may read bins" but not "drivers may
  read bins in their own location". Given `User.LocationId` exists, that second form
  is likely wanted. Adding a scope or predicate to `Access` and filtering in query
  handlers are different implementations, so this is worth settling before the
  permission check is built.

- **`BinGroup` and `Location`** — the canvas gives `BinGroup` a required
  `LocationId`, but Geography is optional. Either that reference is nullable like
  every other one, or `BinGroup` quietly depends on a context that can be turned off.

- **Group-level operations** — a `BinCleaning` and an `Alert` both pin to a single
  `Bin`. If a truck services a whole `BinGroup` as one stop, is that N cleanings or
  one group cleaning?

- **Who requests a `BinInstall`** — the dashboard used on a phone, or a dedicated
  field app that scans the device's label and reads GPS. The domain is the same either
  way; the answer decides how much the request can be trusted to carry correct
  coordinates.

- **Approving a `BinInstall`** — whether approval needs a second person, or an
  installer holding `bin-install:approve` may approve their own request.

- **Can Sensorium be optional** — Sensorium is core on the assumption that every
  deployment has sensors. If OpenKoqis should also run with no hardware at all, fill
  levels entered by hand, Sensorium becomes optional and `Bin`'s current state needs a
  second, manual source.

- **The noise filter** — a median of the last three readings removes spikes at almost
  no cost, but holds every reading back by one reporting interval. A Hampel filter
  (median plus median absolute deviation over a longer window) reacts without the
  delay but needs a few readings to warm up after a device starts. Which trade-off a
  dispatcher prefers is undecided.

## Implementation status

Markers: ⚪ planned · 🟡 partial, diverges from this document · 🟢 matches this document.

| Context / Aggregate | Status | Notes                                                                       |
|---------------------|--------|-----------------------------------------------------------------------------|
| Shared kernel       | 🟡     | No coordinate types yet; no module declares `Resource`s                     |
| Humans — `Identity` | 🟡     | Keycloak adapter exists; no API exposes it                                  |
| Humans — `Role`     | 🟢     | Persisted in Postgres and projected into Keycloak; not exposed by an API    |
| Humans — `User`     | 🟡     | Persisted in Postgres; the live API still uses the legacy `User`            |
| Geography           | ⚪      |                                                                             |
| BinVentory          | 🟡     | `Bin` exists; no `BinGroup`, `Device` or `BinInstall`                       |
| Sensorium           | 🟡     | Only an unstarted `MqttClientService`; no validation, routing or cleaning   |
| TimeMachine         | 🟡     | `Alert`, `CleaningLog` exist inside the core                                |
| TruckBrain          | ⚪      |                                                                             |
| ChipTune            | ⚪      |                                                                             |
| Module separability | 🟡     | Humans has its own `Domain` project; the rest is still in the legacy layers |

`src/` also contains `ShiftLog`, which has no counterpart in this model — shifts were
dropped from the target domain and the type is expected to go with the refactor.
