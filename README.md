# aeroflow-local

Run the whole AeroFlow platform locally with **.NET Aspire** (ADR-0014 / platform-handbook#55).

Production hosting stays on Azure Container Apps via `workload.yaml`. This repo is the **local inner loop only**. Azure Service Bus spend is deferred (ADR-0013): local emulator only, zero Azure messaging cost for now.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.100 or later; `global.json` rolls forward to the latest 10.0.x feature band). This repo targets `net10.0`; the sibling `svc-*` repos still target `net8.0`, which the AppHost references without trouble
- **Docker Desktop** (or another free container runtime) **running** — Service Bus emulator, SQL Server companion, and Keycloak
- About **4 GB free RAM** for the SQL Server image used by the Service Bus emulator (plus headroom for Keycloak and the .NET projects)
- Git

Optional: [Aspire workload / CLI](https://learn.microsoft.com/dotnet/aspire/fundamentals/setup-tooling) for `aspire run`. Plain `dotnet run` on the AppHost is enough — **no paid tooling**.


Optional: a GitHub personal access token with the `read:packages` scope, stored in your **user-level** NuGet config (not this repository). GitHub Packages requires authentication even though the org is public. Once the sibling `svc-*` services restore `AeroFlow.ServiceDefaults` from `https://nuget.pkg.github.com/aeroflow-air/index.json` (0.1.1), `dotnet build` of this AppHost needs that token. Until those service PRs land, the siblings still restore from their committed `lib/packages` feeds and a token is not required. This repo does not create or store the token.

```bash
dotnet nuget add source https://nuget.pkg.github.com/aeroflow-air/index.json \
  --name aeroflow-air \
  --username YOUR_GITHUB_USERNAME \
  --password YOUR_TOKEN \
  --store-password-in-clear-text
```

If the source already exists, update the credentials instead of adding it twice. A source-only `nuget.config` in this repo makes the feed visible when restoring from the AppHost directory. Details: [lib-service-defaults consume guide](https://github.com/aeroflow-air/lib-service-defaults#consume).


## Clone layout (required)

The AppHost uses **ProjectReference** to the real service repos. Clone them as **siblings** of this repo:

```text
parent/
  aeroflow-local/          ← this repository
  svc-gate-allocation/     ← https://github.com/aeroflow-air/svc-gate-allocation
  svc-flight-status/       ← https://github.com/aeroflow-air/svc-flight-status
  svc-baggage-reclaim/     ← https://github.com/aeroflow-air/svc-baggage-reclaim
  backstage/               ← https://github.com/aeroflow-air/backstage (optional, developer portal)
```

Example:

```bash
mkdir -p ~/aeroflow && cd ~/aeroflow
git clone https://github.com/aeroflow-air/aeroflow-local.git
git clone https://github.com/aeroflow-air/svc-gate-allocation.git
git clone https://github.com/aeroflow-air/svc-flight-status.git
git clone https://github.com/aeroflow-air/svc-baggage-reclaim.git
cd aeroflow-local
```

**Why not submodules?** Aspire needs compile-time project references for typed `AddProject<Projects.*>` and a smooth F5 experience. Sibling clones keep each `svc-*` repo independent (own CI, own releases) while still giving a one-command whole-platform run. Submodules would pin commits and add friction for day-to-day service work; package references would require publishing every local change. Documented siblings are the lightest option that still compiles.

## Run it locally (first time)

All of this is **zero-cost** open-source tooling (no paid Aspire or Azure subscriptions required for the happy path).

### 1. Clone the sibling layout

```bash
mkdir -p ~/aeroflow && cd ~/aeroflow
# either:
gh repo clone aeroflow-air/aeroflow-local
gh repo clone aeroflow-air/svc-gate-allocation
gh repo clone aeroflow-air/svc-flight-status
gh repo clone aeroflow-air/svc-baggage-reclaim
# or:
git clone https://github.com/aeroflow-air/aeroflow-local.git
git clone https://github.com/aeroflow-air/svc-gate-allocation.git
git clone https://github.com/aeroflow-air/svc-flight-status.git
git clone https://github.com/aeroflow-air/svc-baggage-reclaim.git
cd aeroflow-local
```

### 2. Build

```bash
dotnet build AeroFlow.Local.sln
```

### 3. Run the AppHost (HTTP profile)

```bash
cd src/AeroFlow.Local.AppHost
dotnet run --launch-profile http
```

The `http` profile sets `ASPIRE_ALLOW_UNSECURED_TRANSPORT=true` so Aspire accepts an HTTP dashboard URL without a dev certificate.

**HTTPS option:** trust a local cert once, then use the `https` profile:

```bash
dotnet dev-certs https --trust
dotnet run --launch-profile https
```

### 4. First-run image pulls

On the first start Docker will pull (free public images):

- `mcr.microsoft.com/azure-messaging/servicebus-emulator:1.1.2`
- `mcr.microsoft.com/mssql/server:2022-latest`
- `quay.io/keycloak/keycloak:26.3`
- `docker.io/library/postgres:18.3` (only if the `backstage` sibling is cloned)

SQL + the emulator can take a few minutes; wait until the dashboard shows resources as **Running**.

### 5. Aspire dashboard

Watch the AppHost console for a line like:

```text
Login to the dashboard at http://localhost:15134/login?t=<token>
```

Open that URL (token is required). You should see **identity**, **messaging** (+ topic/subscription + `messaging-mssql`), **ops-dashboard**, the three real `svc-*` projects, and the five placeholders — all **Running**.

### 6. Expected endpoints

| Target | Paths | Expected |
|--------|-------|----------|
| Placeholders + ops-dashboard | `/health`, `/alive`, `/ping` | `200` |
| ops-dashboard UI | `/` (ops workbench), `/board` (FIDS kiosk), `/gates`, `/belts`, `/events` | Live airport dashboard (Blazor Server) |
| `svc-gate-allocation` | `/health`, `/api/gates/ping` | `200` (`/alive` and `/ping` are not mapped yet) |
| `svc-flight-status` | `/health`, `/api/flights/ping` | `200` |
| `svc-baggage-reclaim` | `/health` | `200` (API arrives with platform-handbook#69) |
| Keycloak (`identity`) | `http://localhost:8080` (e.g. `/realms/master`) | Admin / OIDC UI |

Aspire assigns dynamic host ports for the three real services (their sibling `launchSettings` pin `:8080`, which would clash with Keycloak — the AppHost clears that host port). Placeholders use fixed ports in **5101–5107** via their own `launchSettings.json`.

### Troubleshooting

**`ASPIRE_ALLOW_UNSECURED_TRANSPORT` / HTTPS validation error**  
Using `http` without the env var: *"The 'applicationUrl' setting must be an https address…"*. Prefer `--launch-profile http` (already sets the env var), or trust a cert and use `https`.

**Port clashes on `:8080` or `:5000`**  
Keycloak owns **8080**. Real services must not also bind it (handled in AppHost). Placeholders without `launchSettings` used to race on Kestrel’s default **:5000** — each now has a unique profile port (5101–5107).

**Service Bus emulator exits with `SQL DB Unhealthy`**  
The emulator container must reach the SQL companion on the Aspire Docker network. On some **Linux / nested Docker** hosts, `iptables-legacy` can leave `FORWARD DROP` so container↔container traffic fails even when both containers look “Up”. **Linux-only** workaround (not needed on Docker Desktop for Mac/Windows in the usual setup):

```bash
sudo iptables-legacy -I FORWARD 1 -i br-+ -j ACCEPT
sudo iptables-legacy -I FORWARD 2 -o br-+ -j ACCEPT
```

Then restart the AppHost. Also confirm Docker Desktop (or the daemon) is running and you have ~4 GB free RAM for SQL Server.

**Every container shows `Runtime unhealthy` / `dial tcp [::1]:2375 ... actively refused`**  
Aspire is talking to the wrong Docker endpoint, usually a leftover `DOCKER_HOST=tcp://localhost:2375` or a non-default docker context. On Windows (PowerShell):

```powershell
echo $env:DOCKER_HOST                                              # should be empty
[Environment]::SetEnvironmentVariable("DOCKER_HOST", $null, "User")  # clear it permanently
Remove-Item Env:DOCKER_HOST -ErrorAction SilentlyContinue           # clear it in this session
docker context use desktop-linux
docker info                                                         # must succeed before dotnet run
```

Open a new terminal afterwards. On macOS/Linux: `unset DOCKER_HOST`, `docker context use default` (or `desktop-linux` with Docker Desktop).

**`messaging` shows `Running (Unhealthy)` for 2–5 minutes on first start**  
Expected: the Service Bus emulator waits for the SQL Server companion to initialise. Just wait; dependent services start once it turns healthy. If it persists beyond ~5 minutes, check the `messaging-mssql` console log in the dashboard and Docker Desktop's memory allocation (Settings → Resources; give it at least 4 GB).

**`docker` permission denied**  
Add your user to the `docker` group (or use Docker Desktop’s integration), then open a new shell.

**Windows notes:** confirmed working with Docker Desktop (WSL 2 backend). Run commands from PowerShell, make sure `docker info` works first, and don't set `DOCKER_HOST`; the Linux iptables step above is not needed.

## One command (after the first-time setup)

```bash
dotnet run --project src/AeroFlow.Local.AppHost --launch-profile http
```

Or from the AppHost directory: `dotnet run --launch-profile http`. The Aspire dashboard login URL is printed in the console.

## Live flight simulator

`flight-simulator` (`src/AeroFlow.Local.FlightSimulator`) is a worker that makes the local airport busy. Once `messaging` is healthy it publishes flight lifecycle events to the `flight-events` topic as JSON: **Scheduled → (Delayed →) Boarding → Departed → Landed**, with **Cancelled** as a branch off Scheduled or Delayed. It uses the Aspire client integration (`Aspire.Azure.Messaging.ServiceBus`) against the local emulator, so it costs nothing.

- **Contract:** `src/AeroFlow.Local.FlightEvents/FlightEvent.cs`. The message `Subject` and the `eventType` property hold the event type, and `CorrelationId` holds the flight id.
- **Subscribers:** each placeholder has its own subscription (`flight-events/svc-<name>`, created by the AppHost) and logs every event it receives, for example `catering received Boarding for BA2699 LHR->FRA [SIM-00001]`.
- **Real services:** `svc-gate-allocation` and `svc-flight-status` read their own subscriptions (`flight-events/gate-allocation` and `flight-events/flight-status`). Flight status adds each `Scheduled` flight and moves it through Boarding, Departed and Landed (`GET /api/flights/{flightNumber}`). Gate allocation gives each flight departing LHR a gate when it's scheduled, retimes it on a delay and frees it on Departed or Cancelled (`GET /api/gates`). Their logs show lines such as `BA2699 is now Departed after Departed` and `AllocateGate for BA2699 after Scheduled`.
- **Gate events:** each gate change gate allocation makes from a flight event is published to **`gate-events`** as `GateAssigned`, `GateChanged` (a delay retimes the window, or the gate moves) or `GateReleased` (svc-gate-allocation#8). Its logs show `Published GateAssigned for BA2699 at gate 12`.
- **Baggage reclaim:** `svc-baggage-reclaim` reads `flight-events/baggage-reclaim`. When a flight lands at LHR it assigns a belt, simulates the bags coming off and publishes `BeltAssigned`, `BagsOnBelt`, the odd `BagDelayed`, `LastBagOnBelt` and `ReclaimComplete` to the **`baggage-events`** topic, which the ops dashboard will read through `baggage-events/ops-dashboard` (#53). Its logs show `AssignBelt for BA2699 after Landed` and `Published BagsOnBelt for BA2699 on belt 1`. Speed it up or slow it down with `Baggage__*` settings (for example `Baggage__TickSeconds`, `Baggage__BagsPerTick`; see the svc-baggage-reclaim README).
- **Flight numbers** use two-character airline codes (`AF`, `BA`, `U2`, `FR`, `KL`, `LH`, `VS`, `BY`) because both services only accept that shape.
- **Ops dashboard (live):** open the `ops-dashboard` endpoint from the Aspire dashboard. It reads its own `ops-dashboard` subscription on **`flight-events`**, **`gate-events`** and **`baggage-events`** (all created by the AppHost) and keeps an in-memory view of the airport. Duplicate event ids are ignored and unreadable messages are dead-lettered. All three topics have **duplicate detection** on (10-minute window): publishers use deterministic message ids and retry failed sends from an outbox, so a copy that slipped through is dropped by the bus, and the dashboard drops any that remain ([ADR-0017](https://github.com/aeroflow-air/platform-handbook/blob/main/docs/decisions/0017-reliable-event-publishing.md)). The flight simulator also keeps unsent events and retries them next tick instead of dropping them. On startup it also loads the current flights, gates and belts from `svc-flight-status` (`/api/flights/departures/LHR` and `/arrivals/LHR`), `svc-gate-allocation` (`/api/gates`) and `svc-baggage-reclaim` (`/belts`) through service discovery, so a restart doesn't show an empty airport (platform-handbook#74). Events layer on top and win over the loaded data. A service that is down is retried every 5 s for about two minutes and named in the top bar (`snapshot 19:59:00 · no gates`); the **Refresh** button reloads on demand. Settings: `Snapshot__*` (for example `Snapshot__HomeAirport`).
  - **`/` Overview** is the ops workbench: nav, health strip, snapshot refresh, the scenario control, and the existing panels.
  - **`/board` is a fullscreen FIDS kiosk** (no nav, no scenario control): a live clock, split departures and arrivals boards (Time, Flight, Destination or Origin, Gate or Belt, Status) in LED / split-flap typography, and a baggage reclaim strip. The AeroFlow wordmark links back to Overview. Status colours cover Scheduled, Boarding, Departed, Delayed, Landed and Cancelled; gate and belt show `TBA` until assigned.

    ![The /board FIDS kiosk](docs/fids-board.png)

  - **Gates:** a tile per gate seen in `gate-events`, showing the flight and on/off-block window, or free.
  - **Baggage belts:** each belt's flights moving through waiting, bags on belt, last bag and complete, with delayed bags counted.
  - **Event stream:** the latest 200 events across all three topics.
  - Finished flights drop off after 10 minutes and cleared belts after 2. State starts empty on restart; initial load from the service APIs is #74. The health strip polls `/health` on flight status, gate allocation and baggage reclaim (`HealthStrip__*`).
- **Traces:** in the dashboard, under **Traces**, a `flight-simulator: simulator tick` trace contains the send spans and the receive spans from the placeholders and real services.

### Tune or pause

Settings are in the `Simulator` section of `src/AeroFlow.Local.FlightSimulator/appsettings.json`. That file is reloaded while the simulator runs, so editing it takes effect without a restart. You can also set them as `Simulator__*` environment variables on the resource in `AppHost.cs`.

| Setting | Default | Meaning |
|---------|---------|---------|
| `Enabled` | `true` | `false` pauses publishing (the loop idles and resumes when set back to `true`) |
| `TickSeconds` | `5` | Seconds between ticks; each tick advances every active flight one step |
| `NewFlightProbability` | `0.6` | Chance of scheduling a new flight per tick |
| `MaxActiveFlights` | `8` | Cap on flights in progress |
| `DelayProbability` / `CancelProbability` | `0.15` / `0.05` | Disruption rates |
| `Seed` | `42` | Seeded random generator; the same seed replays the same flights (good for demos) |

Example (AppHost): `.WithEnvironment("Simulator__TickSeconds", "2")` or `.WithEnvironment("Simulator__Enabled", "false")`.

## What runs

| Resource | How | Notes |
|----------|-----|--------|
| **messaging** | Azure Service Bus via `RunAsEmulator()` | Free local emulator + SQL companion container; topic `flight-events` |
| **identity** | Keycloak container (`Aspire.Hosting.Keycloak`) | Free OSS OIDC stand-in; stable host port **8080** |
| **ops-dashboard** | Blazor Server app in this repo, live from `flight-events`, `gate-events` and `baggage-events` ([ADR-0016](https://github.com/aeroflow-air/platform-handbook/pull/81)) | Live airport UI at `/`, plus `/health`, `/alive`, `/ping` |
| **svc-gate-allocation** | Sibling project reference | Real service; assigns and frees gates from `flight-events/gate-allocation` |
| **svc-flight-status** | Sibling project reference | Real service; updates flight state from `flight-events/flight-status` |
| **svc-baggage-reclaim** | Sibling project reference | Real service; belts and bags from `flight-events/baggage-reclaim`, publishes `baggage-events` |
| **svc-turnaround** … **svc-terminal** | Placeholders in `src/placeholders/` | `/health` + `/ping`; log `flight-events` from their own subscription |
| **flight-simulator** | Worker in this repo | Publishes simulated flight lifecycle events to `flight-events` |
| **postgres** / **backstage-db** | Postgres container (`Aspire.Hosting.PostgreSQL`), database `backstage` | Only with the `backstage` sibling; see [Developer portal](#developer-portal-backstage) |
| **backstage** | Sibling `backstage` checkout, `yarn start` (`Aspire.Hosting.JavaScript`) | Developer portal UI on **:3000**, backend on **:7007** |

Service discovery and connection strings are injected by the AppHost — no hand-set local secrets for the happy path.

### Why Keycloak for identity?

- **Free container** (no Azure / Entra cost in the inner loop)
- Real **OIDC** so JWT validation matches the eventual Entra path (#51)
- First-class **Aspire hosting integration**
- Apache-2.0 licensed

Exact Entra product choice remains with #51; this is the local plug-in only.

## Developer portal (Backstage)

The AppHost can also run the [AeroFlow Air developer portal](https://github.com/aeroflow-air/backstage)
(ADR-0024, [platform-handbook#123](https://github.com/aeroflow-air/platform-handbook/pull/123)) against a local
Postgres container. It is **optional**: if there is no Backstage checkout, the AppHost skips the `backstage`,
`postgres` and `backstage-db` resources and the airport stack starts as before.

**Extra prerequisites:** Node 24 with Corepack enabled (`corepack enable`), so `yarn` resolves to the
version pinned in the Backstage repo. Docker for Postgres, as for the rest of the stack.

1. Clone it as a sibling (see [Clone layout](#clone-layout-required)):

   ```bash
   cd ~/aeroflow && gh repo clone aeroflow-air/backstage
   ```

   Somewhere else? Point the AppHost at it with `Backstage:Path` (absolute, or relative to the AppHost
   directory), for example `dotnet user-secrets set Backstage:Path /src/backstage` in
   `src/AeroFlow.Local.AppHost`, or the `Backstage__Path` environment variable. No submodule and no
   vendored copy: the Backstage repo keeps its own CI and releases, the same as the `svc-*` siblings.

2. Give it a read-only GitHub token (classic PAT: `public_repo`, `read:org`, `read:user`, `user:email`; see
   the Backstage README for why). Store it in user secrets, never in the repo:

   ```bash
   cd src/AeroFlow.Local.AppHost
   dotnet user-secrets set Parameters:github-token <token>
   ```

   If it is not set, the Aspire dashboard asks for it on start.

3. Run the AppHost as usual. The `backstage` resource runs `yarn install` first (a separate installer resource), then
   `yarn start --config ../../app-config.yaml --config ../../app-config.postgres.yaml` after `backstage-db`
   is healthy. Open **http://localhost:3000** and sign in as guest (local only). The first `yarn install`
   and frontend build take a few minutes.

Environment the AppHost passes to Backstage (names match `app-config.postgres.yaml` and
`app-config.production.yaml` in the Backstage repo):

| Variable | Value |
|----------|-------|
| `POSTGRES_HOST` | `postgres` endpoint host |
| `POSTGRES_PORT` | `postgres` endpoint host port |
| `POSTGRES_USER` | `postgres` user name reference |
| `POSTGRES_PASSWORD` | generated `postgres-password` parameter |
| `POSTGRES_DB` | `backstage` (one database, a schema per plugin) |
| `GITHUB_ORG` | `aeroflow-air` |
| `GITHUB_TOKEN` | `github-token` parameter (secret) |

Backstage binds its own fixed ports (3000 and 7007 from its `app-config.yaml`), so both endpoints are
unproxied and marked external so they show in the dashboard. Nothing here is hosted or deployed: running
Backstage anywhere but locally is a separate, future decision.

## Add a new service

1. Prefer a real `svc-*` repo cloned as a sibling when it exists.
2. Add a `ProjectReference` from `AeroFlow.Local.AppHost.csproj` (sibling path or `src/placeholders/...`).
3. In `AppHost.cs`, `AddProject<Projects.Your_Project>("resource-name")`, then `.WithReference(serviceBus)` / `.WithReference(keycloak)` as needed.
4. For placeholders still in this repo, reference `AeroFlow.Local.ServiceDefaults` and call `AddServiceDefaults()` + `MapDefaultEndpoints()`.
5. Restore and run the AppHost again.

## Build check

```bash
dotnet build AeroFlow.Local.sln
dotnet test AeroFlow.Local.sln
```

Requires the sibling clone layout above and the .NET 10 SDK.

## Related

- Planning ADR: [ADR-0014](https://github.com/aeroflow-air/platform-handbook/blob/main/docs/decisions/0014-aspire-local-development.md)
- Developer portal: [aeroflow-air/backstage](https://github.com/aeroflow-air/backstage), ADR-0024 ([platform-handbook#123](https://github.com/aeroflow-air/platform-handbook/pull/123))
- Event bus ADR: [ADR-0013](https://github.com/aeroflow-air/platform-handbook/blob/main/docs/decisions/0013-central-event-bus.md)
- Implementation issue: [platform-handbook#55](https://github.com/aeroflow-air/platform-handbook/issues/55)
- Planning issue: [platform-handbook#54](https://github.com/aeroflow-air/platform-handbook/issues/54)

## License

MIT — see [LICENSE](LICENSE).

## Demo scenarios

The ops dashboard has a **Scenario** panel (Overview and Board pages) that asks the flight simulator to change the
simulated airport. Effects arrive as normal `flight-events` lifecycle events, so every service reacts as it would to a
simulated event. The dashboard itself still never publishes events or writes to the services.

- **Delay a flight by N minutes:** pick a flight that hasn't started boarding, set the minutes (1–600) and press
  *Delay flight*. The simulator publishes a `Delayed` event (delays add up). The board shows `Delayed +N`, and
  svc-gate-allocation retimes the gate window (a `GateChanged` "retimed" event in the stream).
- Simulator endpoints (local demo only, no auth): `GET /scenarios/flights`, `POST /scenarios/delay`
  `{ "flightNumber": "BA123", "minutes": 45, "reason": "optional" }`.

### Simulator API docs

The simulator follows [ADR-0015](https://github.com/aeroflow-air/platform-handbook/blob/main/docs/decisions/0015-api-documentation-openapi-scalar.md) on the net9+ path: the built-in generator (`AddOpenApi` / `MapOpenApi`) serves `/openapi/v1.json`, and Scalar serves `/scalar`. Both are on when `ApiDocs:Enabled` is true (set in `appsettings.Development.json`, so on under Aspire) and off otherwise.

Every build also exports the document to `openapi/flight-simulator.json` (`Microsoft.Extensions.ApiDescription.Server`), which `catalog-info.yaml` points at. The export needs no Service Bus. Commit the file after changing an endpoint; the build rewrites it, so it shows in `git diff`. `OpenApiExportTests` fails if the file and the live document disagree.
