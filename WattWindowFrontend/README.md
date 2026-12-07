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

## Structure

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
