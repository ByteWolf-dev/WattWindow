# WattWindow ⚡

WattWindow is a smart electricity scheduling application that helps users reduce energy costs by identifying the cheapest electricity price windows and automatically scheduling appliances through MQTT and Home Assistant.

## Features

- Automatic electricity price fetching from the aWATTar API.
- Electricity price dashboard for today and tomorrow.
- Cheapest-window calculation based on appliance runtime and power consumption.
- Automated smart plug control through MQTT.
- Estimated electricity savings and monthly statistics.
- Achievements and gamification.
- Persistent background scheduling and retry mechanisms.

## Tech Stack

- **Backend:** C# / .NET 10 / ASP.NET Core Web API
- **Frontend:** Angular / TypeScript / Chart.js
- **Database:** PostgreSQL / Entity Framework Core
- **IoT:** MQTTnet / Mosquitto / Home Assistant
- **Testing:** xUnit / Testcontainers
- **Deployment:** Docker / GitHub Actions

## Project Purpose

WattWindow is the second of five portfolio projects focused on developing practical software engineering skills, with an emphasis on background services, asynchronous processing, database design, external API integration and IoT communication.

## Scheduler

The scheduler worker runs by default (`Scheduler:Enabled`, default `true`) and every 2 seconds publishes all due switch commands of all users (up to 50 per tick).

- Overdue OFF commands are always sent before ON commands.
- ON is sent at most 3 times (15 s acknowledgement timeout each) and never after the run window has ended.
- OFF is never given up: it is resent with backoff (15 s, 30 s, 60 s … max 5 min) until a device confirms it.
- A run only counts as *Completed* (and towards savings and achievements) if it was switched on and off within 5 minutes of its planned window. Runs that were interrupted, late or never confirmed are *Failed* and excluded.
- Test mode: `Scheduler:TestRunId=<id>` restricts the worker to one run. Only allowed in Development.

## Simulated devices: safety limitations

WattWindow currently controls **simulated smart plugs only**; scheduling a run on a non-simulated plug is rejected. The simulator (Development only) is a stand-in for real hardware and has known limits:

- Plug state lives in memory. After a restart the simulator resumes the last state the backend recorded, not what a physical device would actually be doing.
- An acknowledgement only means the simulator accepted the command. Nothing measures real power draw, so energy and savings are estimates from the appliance's configured wattage and runtime.
- The development Mosquitto config (`mosquitto/mosquitto.conf`) allows anonymous access without TLS. Production uses `mosquitto/production.conf` with logins and per-device topic rules (see Security).
- If the backend, broker or simulator is down at the planned end time, the appliance stays on until OFF gets through; nothing on the device side switches it off by itself.
- Real plugs would need their own fail-safe (a device-side auto-off timer), authenticated MQTT and state read back from the device before this is used with real appliances.

## Security

**Authentication and sessions**
- Every endpoint requires a signed-in user unless it is marked `[AllowAnonymous]` (only register, login and the CSRF token).
- Session cookie: `HttpOnly`, `SameSite=Lax`, `Secure` and named `__Host-WattWindow.Auth` outside Development. It expires after 8 h without activity (`Auth:IdleTimeoutHours`) and after 7 days at the latest, even if the user stays active (`Auth:MaxSessionHours`).
- A login with an unknown username costs the same hashing work as one with a wrong password, so response times don't reveal which accounts exist.
- Every query on appliances, smart plugs, runs, savings, statistics and achievements filters by the signed-in user. Another user's ID returns 404.

**CSRF:** a global filter checks the antiforgery token on every POST/PUT/DELETE. The SPA reads it from `GET /api/auth/csrf` and sends it as the `X-XSRF-TOKEN` header.

**Rate limiting** (fixed window per minute, `429` with `Retry-After`):
- login and register: 10 per client IP (`RateLimiting:AuthPermitsPerMinute`)
- everything: 120 per signed-in user, or per IP when signed out (`RateLimiting:PermitsPerMinute`)

**Requests and responses**
- Request bodies are capped at 64 KB (`Limits:MaxRequestBodyBytes`), and DTOs validate ranges and lengths.
- Conflicts return only messages written for the user (`BusinessRuleException`). Database and library errors return a generic error, and production never sends stack traces.
- Responses carry `X-Content-Type-Options`, `X-Frame-Options: DENY` and `Referrer-Policy`. Production also sends HSTS and a `Content-Security-Policy`.
- MQTT payloads are logged only at Debug level, shortened, with control characters removed. Messages over 1 KB are dropped.
- Price import (`/api/priceimport`), the raw aWATTar proxy, the MQTT test endpoints and Swagger exist only in Development.

**Deployment: same origin, no CORS**
- Serve the Angular build and the API from one origin through a reverse proxy (for example `/` → frontend, `/api` → backend). CORS is deliberately not configured, so browsers block calls from any other site.
- The backend trusts `X-Forwarded-For`/`-Proto` only from loopback and from `ForwardedHeaders:KnownProxies`. Without this, every client would share the proxy's IP for rate limiting.
- Set `AllowedHosts` to the public host name. Pass secrets (database password, `Mqtt:Password`) through environment variables or user secrets, never through `appsettings.json`.

**MQTT broker**
- Use `mosquitto/production.conf` + `mosquitto/acl`: no anonymous access, one account for the backend (`wattwindow-backend`), and one per plug named after its device number. A plug may only read its own `set` topic and write its own `state`/`ack` topics, so plug 42 cannot fake plug 43's state or switch it.
- Backend settings: `Mqtt:Host`, `Mqtt:Port`, `Mqtt:ClientId`, `Mqtt:Username`, `Mqtt:Password`, `Mqtt:UseTls`.
- Keep the broker on an internal Docker network without a published port. Plugs outside the server connect over the TLS listener (8883).

## Configuration

| File | Used for |
|---|---|
| `appsettings.json` | Shared defaults: aWATTar URL, MQTT port and client IDs, `AllowedHosts=localhost` |
| `appsettings.Development.json` | Local PostgreSQL, local broker (`127.0.0.1`), any host |
| `appsettings.Production.json` | Broker host `mosquitto` (Docker service name), JSON console logs with scopes |

Production has no connection string in any file. Set these as environment variables:

```
ASPNETCORE_ENVIRONMENT=Production
ConnectionStrings__DefaultConnection=Host=postgres;Database=WattWindow;Username=wattwindow;Password=...
AllowedHosts=wattwindow.example.com
Mqtt__Username=wattwindow-backend
Mqtt__Password=...
```

The app refuses to start when `ConnectionStrings:DefaultConnection`, `Mqtt:Host` or `Mqtt:ClientId` is missing. Every running backend needs its own `Mqtt:ClientId`: two clients with the same ID keep disconnecting each other.

## Health check

`GET /health` (no login, no rate limit) checks PostgreSQL and the MQTT connection and returns `200 Healthy` or `503 Unhealthy` without details. Use it for the Docker `healthcheck` or the reverse proxy.

## Logging

Logs use message templates, so values like `CommandId`, `AttemptNumber` and `MqttTopic` stay separate fields. Production writes one JSON object per line including the log scope: every line logged while a command is published carries its `CommandId`, and every line logged while an MQTT message is handled carries its `MqttTopic`.

## Testing

Needs the .NET 10 SDK and a running Docker. The end-to-end tests start their own PostgreSQL and Mosquitto containers (Testcontainers), so no local database or broker is needed and nothing is left behind.

```
./scripts/test-backend.ps1                        # Windows
./scripts/test-backend.sh                         # Linux / macOS / CI
./scripts/test-backend.ps1 -Filter RecoveryTests  # one area
./scripts/test-backend.ps1 -Repeat 2              # twice in a row, to catch tests that depend on leftovers
```

The script builds, runs every test, writes `.trx` results to `WattWindowBackend/TestResults/` and fails if a test container is left running.

| Area | Tests |
|---|---|
| Authentication, CSRF, rate limits, sessions | `AuthEndpointTests`, `SecurityTests`, `AuthServiceTests` |
| Appliances and smart plugs | `ApplianceEndpointTests`, `SmartPlugEndpointTests`, `ApplianceServiceTests`, `SmartPlugStateServiceTests` |
| Price import and recommendations | `PriceEndpointTests`, `PriceImportServiceTests`, `CheapestWindowCalculator` tests |
| Scheduling and cancellation | `ScheduledRunFlowTests`, `ConcurrentSchedulingTests`, `SchedulerReadinessTests` |
| MQTT execution | `MqttAcknowledgementTests`, `SimulatorCommandGuardTests` |
| Broker outage and backend crash recovery | `RecoveryTests` (real workers; the broker is stopped mid-run, or the backend dies between claiming and publishing a command) |
| Savings and statistics | `SavingsAndStatisticsServiceTests`, `ScheduledRunFlowTests` |
| Achievements | `AchievementServiceTests`, `AchievementConcurrencyTests` |
| Health check | `HealthEndpointTests` |

Every end-to-end test registers its own users and plugs, and the recovery tests schedule only their own run (`Scheduler:TestRunId`), so tests don't depend on each other's data. Each test class also passes when run on its own.

## Project Status

🚧 Currently under development.

---

*Disclaimer: This README was generated with the assistance of AI.*