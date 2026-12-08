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
- `src/app/shared/price-chart/`: Chart.js wrapper; `src/app/shared/prices.ts`: ct/kWh formatting on the Vienna clock, cheapest/most expensive hours, gap-aware time axis
- `src/app/models/api.models.ts`: TypeScript interfaces matching the backend DTOs
- `src/app/shared/`: reusable components (`PageHeader`, `EmptyState`)
- `src/app/pages/placeholder-page.ts`: stand-in page for every route until each feature page is built
- `src/styles.css`: colour tokens (light and dark), cards, buttons and form fields shared by all pages

## Commands

```bash
npm start          # dev server with proxy
npm run build      # production build into dist/
npm test -- --watch=false   # unit tests (Vitest)
```
