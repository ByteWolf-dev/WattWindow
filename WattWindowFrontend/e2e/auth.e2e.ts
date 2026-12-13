import { expect, test } from '@playwright/test';
import { PASSWORD, register } from './helpers';

test('register, sign out, sign back in and return to the page that needed it', async ({ page }) => {
  const username = await register(page);
  await expect(page.getByRole('navigation', { name: 'Main' })).toContainText(username);
  await expect(page.getByRole('link', { name: 'Dashboard' })).toHaveAttribute('aria-current', 'page');

  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(page).toHaveURL(/\/login/);

  // A signed-out visitor is sent to sign in and comes back afterwards.
  await page.goto('/runs');
  await expect(page).toHaveURL(/\/login\?returnUrl=%2Fruns$/);

  await page.getByLabel('Username').fill(username);
  await page.getByLabel('Password').fill('wrong password!!');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('alert')).toHaveText('Invalid username or password.');

  await page.getByLabel('Password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page).toHaveURL(/\/runs$/);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Scheduled runs');
});

test('register checks its fields before asking the server', async ({ page }) => {
  await page.goto('/register');
  await page.getByLabel('Username').fill('a!');
  await page.getByLabel('Password', { exact: true }).fill('short');
  await page.getByLabel('Repeat password').fill('other');
  await page.getByRole('button', { name: 'Create account' }).click();
  await expect(page.locator('.error')).toHaveText([
    '3–50 characters: letters, digits, _ and -.',
    'At least 12 characters (at most 128).',
    'The passwords do not match.',
  ]);
  await expect(page).toHaveURL(/\/register$/);
});

test('keyboard: skip link, focus after navigation, unknown pages', async ({ page }) => {
  await register(page);
  // On a fresh page load the first Tab reaches the skip link.
  await page.goto('/dashboard');
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
  await page.keyboard.press('Tab');
  await expect(page.getByRole('link', { name: 'Skip to content' })).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(page.locator('main')).toBeFocused();

  await page.getByRole('link', { name: 'Appliances' }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Appliances');
  await expect(page.locator('main')).toBeFocused();

  await page.goto('/no-such-page');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Page not found');
  await page.getByRole('link', { name: 'Go to the dashboard' }).click();
  await expect(page).toHaveURL(/\/dashboard$/);
});

test('the legal notice and privacy page opens from the footer without signing in', async ({ page }) => {
  await page.goto('/login');
  await page.getByRole('link', { name: 'Legal notice and privacy' }).click();
  await expect(page).toHaveURL(/\/legal$/);
  await expect(page.getByRole('heading', { name: 'Impressum' })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Privacy policy' })).toBeVisible();
});
