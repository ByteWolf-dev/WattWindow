import { APIResponse, Page, expect } from '@playwright/test';

/** Every test user starts with this, so the teardown can find and delete them. */
export const USER_PREFIX = 'pw_';
export const PASSWORD = 'correct horse battery staple';

/** A fresh account per test, so tests never share data. */
export async function register(page: Page): Promise<string> {
  const username = `${USER_PREFIX}${Date.now().toString(36)}${Math.floor(Math.random() * 1e4)}`;
  await page.goto('/register');
  await page.getByLabel('Username').fill(username);
  await page.getByLabel('Password', { exact: true }).fill(PASSWORD);
  await page.getByLabel('Repeat password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Create account' }).click();
  await expect(page).toHaveURL(/\/dashboard$/);
  return username;
}

/** Test data through the API, with the session cookie and the CSRF header the browser would send. */
export async function api(page: Page, method: 'GET' | 'POST' | 'PUT' | 'DELETE', path: string, data?: unknown): Promise<APIResponse> {
  const xsrf = (await page.context().cookies()).find((c) => c.name === 'XSRF-TOKEN')?.value ?? '';
  const res = await page.request.fetch(path, { method, data, headers: { 'X-XSRF-TOKEN': decodeURIComponent(xsrf) } });
  expect(res.ok(), `${method} ${path}: ${res.status()} ${await res.text()}`).toBe(true);
  return res;
}

export async function addPlug(page: Page, name: string): Promise<number> {
  const deviceNumber = 600_000 + Math.floor(Math.random() * 399_999);
  return (await (await api(page, 'POST', '/api/smartplug', { name, deviceNumber })).json()).id;
}

export async function addAppliance(page: Page, name: string, smartPlugId: number | null): Promise<number> {
  const body = {
    name, smartPlugId, runtimeMinutes: 60, powerWatts: 2000, isEnabled: true,
    earliestStartLocal: '00:00:00', latestEndLocal: '00:00:00', baselineStartLocal: '18:00:00',
  };
  return (await (await api(page, 'POST', '/api/appliance', body)).json()).id;
}

/** The page must not scroll sideways: everything fits the viewport width. */
export async function expectNoSideScroll(page: Page): Promise<void> {
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);
  expect(overflow, `page is ${overflow}px wider than the screen`).toBeLessThanOrEqual(0);
}
