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

/**
 * Nothing on the page sticks out of the box it sits in: every visible element stays inside its
 * parent (unless the parent scrolls, like a wide table), and the page itself does not scroll sideways.
 * Returns a readable list of offenders, empty when the layout is fine.
 */
export async function findOverflow(page: Page): Promise<string[]> {
  return page.evaluate(() => {
    const problems: string[] = [];
    const root = document.documentElement;
    if (root.scrollWidth > root.clientWidth + 1) problems.push(`page scrolls sideways (${root.scrollWidth}px > ${root.clientWidth}px)`);
    const describe = (el: Element) => {
      const text = (el.textContent ?? '').trim().replace(/\s+/g, ' ').slice(0, 40);
      const cls = el.classList.length ? '.' + [...el.classList].join('.') : '';
      return `<${el.tagName.toLowerCase()}${cls}>${text ? ` "${text}"` : ''}`;
    };
    for (const el of document.querySelectorAll('body *')) {
      const parent = el.parentElement;
      if (!parent || el.closest('.visually-hidden, .skip-link, svg')) continue;
      const style = getComputedStyle(el);
      if (style.display === 'none' || style.visibility === 'hidden' || style.position === 'fixed' || style.position === 'absolute') continue;
      const box = el.getBoundingClientRect();
      if (box.width === 0 || box.height === 0) continue;
      const parentStyle = getComputedStyle(parent);
      if (/(auto|scroll|hidden|clip)/.test(parentStyle.overflowX)) continue;
      const outer = parent.getBoundingClientRect();
      const right = box.right - outer.right;
      const left = outer.left - box.left;
      if (right > 1 || left > 1) problems.push(`${describe(el)} sticks out of ${describe(parent)} by ${Math.round(Math.max(right, left))}px`);
    }
    // Text cut off inside its own box (e.g. a button label that does not fit).
    for (const el of document.querySelectorAll('button, a, h1, h2, h3, p, td, th, label, span, .badge, strong')) {
      const style = getComputedStyle(el);
      if (style.display === 'none' || el.closest('.visually-hidden, .skip-link')) continue;
      if (style.textOverflow === 'ellipsis') continue; // shortened on purpose, full text in a title
      if (/(hidden|clip)/.test(style.overflowX) && el.scrollWidth > el.clientWidth + 1) problems.push(`${describe(el)} is cut off`);
    }
    return [...new Set(problems)];
  });
}
