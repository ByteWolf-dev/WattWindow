import { expect, test } from '@playwright/test';

test('the demo button fills in the demo login, which shows the sample history', async ({ page, request }) => {
  const options = await (await request.get('/api/auth/options')).json();
  test.skip(!options.demo, 'This backend has no demo account (Demo:Enabled).');

  await page.goto('/login');
  await page.getByRole('button', { name: 'Try the demo' }).click();
  await expect(page.getByLabel('Username')).toHaveValue('demo');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page).toHaveURL(/\/dashboard$/);
  await expect(page.getByRole('navigation', { name: 'Main' })).toContainText('demo');

  await page.getByRole('link', { name: 'Appliances' }).click();
  await expect(page.getByRole('link', { name: 'EV charger' })).toBeVisible();

  await page.getByRole('link', { name: 'Savings' }).click();
  await page.getByText('Show as table').click();
  // Three months of runs: the last months of the year are not all empty.
  await expect(page.locator('details tbody td', { hasText: /[1-9]/ }).first()).toBeVisible();

  await page.getByRole('link', { name: 'Achievements' }).click();
  await expect(page.getByRole('heading', { name: /of 7 unlocked/ })).toBeVisible();
});
