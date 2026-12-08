import { defineConfig, devices } from '@playwright/test';

/**
 * End-to-end tests against the real backend (PostgreSQL, MQTT broker and simulated plugs).
 * Start the `wattwindow-db` and `wattwindow-mqtt` containers first; the backend and `ng serve`
 * are started here, or reused when they already run.
 *
 * E2E_BASE_URL=http://localhost:10200 runs the same tests against a running Docker stack instead
 * (its API must allow more sign-ins per minute: AUTH_PERMITS_PER_MINUTE in .env).
 */
const baseURL = process.env['E2E_BASE_URL'];

export default defineConfig({
  testDir: './e2e',
  testMatch: '**/*.e2e.ts',
  timeout: 60_000,
  expect: { timeout: 10_000 },
  retries: process.env['CI'] ? 1 : 0,
  reporter: [['list'], ['html', { open: 'never', outputFolder: 'e2e-report' }]],
  outputDir: 'e2e-results',
  globalTeardown: './e2e/teardown.ts',
  use: {
    baseURL: baseURL ?? 'http://localhost:4200',
    // The installed Chrome locally; CI installs Playwright's Chromium (npx playwright install chromium).
    channel: process.env['CI'] ? undefined : 'chrome',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [
    { name: 'desktop', use: { ...devices['Desktop Chrome'] }, testIgnore: '**/mobile.e2e.ts' },
    { name: 'mobile', use: { ...devices['Pixel 7'] }, testMatch: '**/mobile.e2e.ts' },
  ],
  webServer: baseURL ? [] : [
    {
      command: 'dotnet run --project ../WattWindowBackend/Web --launch-profile http',
      // 200 only once the database and the MQTT broker are reachable.
      url: 'http://localhost:5030/health',
      // Every test registers its own user; the default of 10 sign-ins per minute would block the suite.
      env: { RateLimiting__AuthPermitsPerMinute: '1000' },
      reuseExistingServer: true,
      timeout: 180_000,
    },
    { command: 'npm start', url: 'http://localhost:4200', reuseExistingServer: true, timeout: 180_000 },
  ],
});
