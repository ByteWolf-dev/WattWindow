# WattWindow ⚡

WattWindow runs household appliances in the cheapest hours of the day. It reads the hourly Austrian electricity prices, finds the cheapest time window for each appliance and switches its smart plug on and off at the right moment over MQTT. Afterwards it shows how much that saved compared with running the appliance at its usual time.

**Live demo: [watt.lykos.work](https://watt.lykos.work)**: *Try the demo* on the sign-in page fills in the demo login.
The demo has one shared account with five simulated smart plugs, four appliances (dishwasher, washing machine, EV charger, tumble dryer), three months of sample runs and a few planned runs that really switch the simulated plugs. The electricity prices are real; the plugs and the past runs are not. New accounts are closed there, and the demo account is reset every night, so feel free to change anything.

![Savings page of the demo account](docs/screenshots/savings.png)

| | |
|---|---|
| ![Electricity price dashboard](docs/screenshots/dashboard.png) | ![Planning the cheapest window for a run](docs/screenshots/runs.png) |
| ![Simulated smart plugs](docs/screenshots/smart-plugs.png) | ![Achievements](docs/screenshots/achievements.png) |

## Features

**Electricity prices**
- Hourly day-ahead prices for Austria, imported automatically from the aWATTar API (today, and tomorrow as soon as they are published).
- Dashboard with the current price, today's average, the cheapest and most expensive hours, and bar charts for today and tomorrow.

**Appliances and smart plugs**
- Appliances with runtime, power, an allowed time window (also past midnight, e.g. 22:00–06:00) and the time you would usually start them.
- Smart plugs that can be switched by hand and always show their last reported state.

**Planning and automatic switching**
- Finds the cheapest window for an appliance on a given day and shows the estimated cost next to the cost at the usual time.
- Scheduled runs switch the plug on and off by themselves. Every command is acknowledged by the plug; ON is retried a few times and never sent late, OFF is retried until it gets through.
- Runs can be cancelled, and conflicting runs are refused.
- Runs survive restarts: commands are stored in the database, so a crash or a broker outage never loses or doubles a switch.

**Savings and statistics**
- Monthly savings compared with the usual start times, per appliance and per run, with a 12-month chart and a table view.
- Run counts by status (completed, failed, cancelled) and estimated energy.

**Achievements**
- Seven milestones for completed runs, savings and energy, with progress bars, awarded in the background.

**Usable everywhere**
- Works on phones, in light and dark mode, and with the keyboard and screen readers (skip link, focus handling, labelled forms, charts with table alternatives).

**Home Assistant**
- `homeassistant/wattwindow_plug.yaml` lets a real switch in Home Assistant act as a WattWindow plug: it carries out WattWindow's commands, refuses expired ones and reports the real state back. The public demo only uses simulated plugs.

## Tech stack

- **Backend:** C# / .NET 10 / ASP.NET Core Web API, background workers
- **Frontend:** Angular 21 (standalone components, signals) / TypeScript / Chart.js
- **Database:** PostgreSQL / Entity Framework Core
- **IoT:** MQTT (MQTTnet, Mosquitto) / Home Assistant
- **Logging:** Serilog (structured JSON)
- **Testing:** xUnit + Testcontainers (backend), Vitest (frontend), Playwright (end-to-end, desktop and phone)
- **Deployment:** Docker Compose, nginx, GitHub Actions, images on GitHub Container Registry

## How it works

1. A background worker imports the hourly prices from aWATTar into PostgreSQL every hour, with retries, timeouts and a circuit breaker. Pages and the scheduler only read the local copy.
2. For a planned run, the backend tries every start time inside the appliance's window and picks the one with the lowest cost (power × runtime × hourly price).
3. Scheduling a run stores an ON and an OFF command. The scheduler worker publishes them on time to `wattwindow/plugs/<n>/set`.
4. The plug (simulated, or Home Assistant) switches, reports its state and acknowledges the command. A run only counts as completed when both commands were confirmed in time.
5. Completed runs feed the savings, statistics and achievements.

## Design decisions

- **Same origin instead of CORS.** nginx serves the app and forwards `/api` to the backend, so the session cookie can be `__Host-`, `HttpOnly` and `SameSite=Lax`, and no other site can call the API from a browser.
- **The database is the queue.** Switch commands are rows with a status, due time and attempt count, claimed with a database update. That makes them safe across crashes and restarts.
- **Acknowledged commands.** Each command carries an ID and an attempt number, so retries are recognised and late commands are refused by the plug.
- **Estimates, said plainly.** Plugs only report on and off, so costs and savings are estimates, and the interface labels them that way.
- **Secure by default.** Cookie sessions with CSRF protection, rate limits on sign-in and on the whole API, request size limits, security headers and a strict Content-Security-Policy, per-user checks on every query, and an MQTT broker with an account and topic rules per device.

## Run it yourself

```
cp .env.example .env      # set the passwords
docker compose up -d --build
```

Then open http://localhost:10200. This starts PostgreSQL, Mosquitto, the API and nginx with the Angular app; the database is set up on the first start. `DEMO=true` in `.env` adds the simulated plugs and the demo account, and `REGISTRATION=true` opens sign-up (closed by default).

## Tests and CI

- `./scripts/test-backend.sh` (or `.ps1`): unit tests plus end-to-end API tests against real PostgreSQL and Mosquitto containers, including broker outages and backend crashes in the middle of a run.
- `WattWindowFrontend`: `npx ng test` for unit tests, `npm run e2e` for Playwright (details in [its README](WattWindowFrontend/README.md)).
- GitHub Actions runs all of it on every push, then starts the whole Docker stack and runs the Playwright tests against it. On `main` it publishes the images to `ghcr.io/bytewolf-dev/wattwindow-api` and `wattwindow-web`.
- The live demo deploys itself: a small agent on the server checks `main` every minute, pulls new commits, rebuilds with Docker Compose and checks `/health`. Nobody logs in to the server to ship a change.

## Credits

Electricity prices: [aWATTar](https://www.awattar.at) (Austrian day-ahead market prices from EPEX Spot, via the public aWATTar API). WattWindow is not affiliated with aWATTar.

---

*Disclaimer: This README was generated with the assistance of AI.*
