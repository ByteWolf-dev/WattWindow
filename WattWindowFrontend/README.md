# WattWindow frontend

Angular 21 single-page app for the WattWindow backend.

## Development

1. Start Postgres and Mosquitto, then the backend (`dotnet run --launch-profile http` in `WattWindowBackend/Web`, port 5030).
2. Install and start the frontend:

```bash
npm install
npm start
```

Open http://localhost:4200. `ng serve` forwards `/api` and `/health` to `http://localhost:5030` (see `proxy.conf.json`), so the browser only ever talks to one origin. That keeps the auth cookie and the `XSRF-TOKEN` cookie (both `SameSite=Strict`) working without CORS.

## Configuration

`src/environments/environment.ts` is the production file; `environment.development.ts` replaces it in development builds (`angular.json` → `fileReplacements`). Both use `apiUrl: '/api'`, because in production the app is served from the same origin as the backend. Change `apiUrl` there if the API ever moves to another host (the backend would then also need CORS).

## Authentication

The session is the backend's HttpOnly auth cookie; the app never sees it. On startup `AuthService.init()` fetches a CSRF token (`GET /api/auth/csrf`) and asks who is signed in (`GET /api/auth/me`) before the first route guard runs. The CSRF token is tied to the user, so it is fetched again after login, logout and an expired session. Any 401 from the API outside `/api/auth` sends the user to `/login?returnUrl=...`.

## Structure

- `src/app/core/`: `AuthService` (signed-in user, CSRF token), route guards, the 401 interceptor and `errorMessage()` for readable API errors
- `src/app/pages/login`, `src/app/pages/register`: sign-in and registration forms
- `src/app/pages/dashboard/`: electricity price dashboard (current price, today, tomorrow, history)
- `src/app/pages/appliances/`: appliance list, details, create/edit form (runtime, wattage, operating window, baseline, smart plug) and delete with a "disable instead" fallback
- `src/app/pages/smart-plugs/`: simulated smart plugs: reported ON/OFF state, manual switching, add/edit/delete and the restrictions the backend enforces (active runs, assigned appliances, run history)
- `src/app/pages/runs/`: plan a run (cheapest window, energy, cost against the usual start time), schedule and cancel runs, and follow upcoming, running, completed, failed and cancelled runs with automatic refresh
- `src/app/pages/savings/`: monthly savings and statistics (month picker, estimated energy, cost at the usual time vs with WattWindow, savings per appliance, run status counts, 12-month savings chart); negative savings and negative prices are shown as such, and every figure is marked as an estimate
- `src/app/pages/achievements/`: all seven achievements with locked/unlocked state, progress bars, current values, unlock times and overall completion; refreshes every 30 s and announces achievements that unlock while the page is open
- `src/app/shared/price-chart/`: Chart.js wrapper; `src/app/shared/prices.ts`: ct/kWh formatting on the Vienna clock, cheapest/most expensive hours, gap-aware time axis
- `src/app/models/api.models.ts`: TypeScript interfaces matching the backend DTOs
- `src/app/shared/`: reusable pieces: `PageHeader`, `EmptyState`, and the `ConfirmDialog` directive for every "are you sure?" box (announced as an alert dialog, focused when it opens, closed with Escape)
- `src/app/pages/not-found-page.ts`: page for unknown URLs
- `src/styles.css`: colour tokens (light and dark), cards, buttons, form fields, badges, action rows and confirmation boxes shared by all pages
- `e2e/`: Playwright end-to-end tests (see below)

## Commands

```bash
npm start          # dev server with proxy
npm run build      # production build into dist/
npm test -- --watch=false   # unit and component tests (Vitest)
npm run e2e        # end-to-end tests (Playwright), see below
```

## Accessibility

- Every page has one `h1`, every form field a label, and errors are announced (`role="alert"`, status messages with `role="status"`).
- After each route change focus moves to the page content, so screen readers start reading the new page. The skip link jumps straight to the content.
- Confirmation boxes take focus when they open and close with Escape; Escape also closes the mobile menu.
- Charts have a text label and a "Show as table" view; colours are never the only signal (labels, icons or signs go with them).

## End-to-end tests

`e2e/` drives the real app in Chrome against the real backend, database and simulated plugs:

| File | Workflow |
| --- | --- |
| `auth.e2e.ts` | register, sign out, sign in with a wrong and the right password, return to the page that needed it; form checks; skip link, focus after navigation, unknown pages |
| `devices.e2e.ts` | add a smart plug, add an appliance using it, edit it, delete it (confirmation, Escape) |
| `runs.e2e.ts` | plan the cheapest window, schedule it, conflict on a second try, cancel it; empty savings and achievements for a new account |
| `mobile.e2e.ts` | phone viewport: every page through the menu, no sideways scrolling, Escape closes the menu |
| `layout.e2e.ts` | every page and state (forms with errors, confirmations, menu, tables) at 320, 390, 768, 1024 and 1440 px with long names: nothing may stick out of its box or make the page scroll sideways |
| `demo.e2e.ts` | *Try the demo* fills in the demo login, which shows the sample history (skipped where the backend has no demo) |

Start the `wattwindow-db` and `wattwindow-mqtt` containers, then:

```bash
npm run e2e
```

Playwright starts the backend (with a higher sign-in rate limit, because every test registers its own user) and `ng serve`, or reuses them if they already run; if you reuse your own backend, start it with `RateLimiting__AuthPermitsPerMinute=1000`. It uses the installed Chrome; on CI it runs Playwright's Chromium (`npx playwright install chromium`). The run needs electricity prices for today or tomorrow in the database for the scheduling test, which skips itself otherwise. Afterwards every test user (`pw_...`) and its data is deleted from the development database through `docker exec wattwindow-db psql`. Reports go to `e2e-report/`, failure traces to `e2e-results/`.

Against the Docker stack instead (CI does this; `AUTH_PERMITS_PER_MINUTE=1000` in `.env`):

```bash
E2E_BASE_URL=http://localhost:10200 E2E_DB_CONTAINER=wattwindow-db-1 E2E_DB_USER=wattwindow npx playwright test
```

## Production build

```bash
npm run build
```

Writes the optimised app to `dist/WattWindowFrontend/browser/` (hashed file names, every page in its own lazily loaded chunk; about 290 kB initially, 82 kB compressed). The build fails if the initial bundle passes 1 MB or a component's styles pass 8 kB. Serve that folder from the same origin as the API and send unknown paths to `index.html`, so deep links like `/runs?appliance=3` work after a reload. The `Dockerfile` and `nginx.conf` here do exactly that, and add a Content-Security-Policy (critical CSS inlining is turned off in `angular.json` because it needs an inline event handler).
