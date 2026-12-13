import { expect, test } from '@playwright/test';
import { register } from './helpers';

test('add a smart plug and an appliance that uses it, edit it, then delete it', async ({ page }) => {
  await register(page);

  // Smart plug (simulated; the backend offers them in development mode).
  await page.getByRole('link', { name: 'Smart plugs' }).click();
  await expect(page.getByText('No smart plugs yet.')).toBeVisible();
  await page.getByRole('button', { name: 'Add plug' }).click();
  await page.getByLabel('Name').fill('Kitchen plug');
  await page.getByLabel('Device number').fill(String(600_000 + Math.floor(Math.random() * 399_999)));
  await page.locator('form').getByRole('button', { name: 'Add plug' }).click();
  await expect(page.locator('app-plug-card h2')).toHaveText('Kitchen plug');

  // Appliance with that plug.
  await page.getByRole('link', { name: 'Appliances' }).click();
  await expect(page.getByText('No appliances yet.')).toBeVisible();
  await page.getByRole('link', { name: 'Add appliance' }).first().click();
  await page.getByRole('button', { name: 'Add appliance' }).click();
  await expect(page.getByText('Please fix the marked fields.')).toBeVisible();
  await page.locator('[formControlName=name]').fill('Dishwasher');
  await page.locator('[formControlName=runtimeMinutes]').fill('90');
  await page.locator('[formControlName=powerWatts]').fill('1800');
  await page.locator('[formControlName=earliestStartLocal]').fill('22:00');
  await page.locator('[formControlName=latestEndLocal]').fill('06:00');
  await page.locator('[formControlName=baselineStartLocal]').fill('19:00');
  await page.getByLabel('Plug that switches it').selectOption({ label: 'Kitchen plug' });
  await page.getByRole('button', { name: 'Add appliance' }).click();

  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Dishwasher');
  await expect(page.locator('dl')).toContainText('1 h 30 min');
  await expect(page.locator('dl')).toContainText('22:00–06:00 (past midnight)');
  await expect(page.locator('dl')).toContainText('Kitchen plug');

  await page.getByRole('link', { name: 'Edit' }).click();
  await page.locator('[formControlName=name]').fill('Dishwasher (kitchen)');
  await page.getByRole('button', { name: 'Save changes' }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Dishwasher (kitchen)');

  // The confirmation takes focus and Escape backs out of it.
  await page.getByRole('button', { name: 'Delete' }).click();
  const dialog = page.getByRole('alertdialog');
  await expect(dialog).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(dialog).toBeHidden();

  await page.getByRole('button', { name: 'Delete' }).click();
  await page.getByRole('button', { name: 'Yes, delete' }).click();
  await expect(page).toHaveURL(/\/appliances$/);
  await expect(page.getByText('No appliances yet.')).toBeVisible();
});

test('an offensive plug name is refused and the form says why', async ({ page }) => {
  await register(page);
  await page.getByRole('link', { name: 'Smart plugs' }).click();
  await page.getByRole('button', { name: 'Add plug' }).click();
  await page.getByLabel('Name').fill('F.u.c.k plug');
  await page.getByLabel('Device number').fill(String(600_000 + Math.floor(Math.random() * 399_999)));
  await page.locator('form').getByRole('button', { name: 'Add plug' }).click();
  await expect(page.getByText('Please choose a different name.')).toBeVisible();
  await expect(page.locator('app-plug-card')).toHaveCount(0);
});
