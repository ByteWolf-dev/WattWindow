import { expect, test } from '@playwright/test';
import { addAppliance, addPlug, register } from './helpers';

test('plan the cheapest window, schedule it and cancel it', async ({ page }) => {
  await register(page);
  const plug = await addPlug(page, 'Laundry plug');
  const washer = await addAppliance(page, 'Washer', plug);

  await page.goto(`/appliances/${washer}`);
  await page.getByRole('link', { name: 'Plan a run' }).click();
  await expect(page).toHaveURL(new RegExp(`/runs\\?appliance=${washer}$`));
  await expect(page.getByLabel('Appliance')).toHaveValue(/.+/);
  await expect(page.locator('select').first().locator('option:checked')).toHaveText('Washer');

  // Today's prices may not cover a full hour any more late in the evening; tomorrow's then usually exist.
  const result = page.locator('.result');
  for (const day of [0, 1]) {
    await page.getByLabel('Day').selectOption({ index: day });
    await page.getByRole('button', { name: 'Find cheapest window' }).click();
    await expect(result.or(page.locator('.problem'))).toBeVisible();
    if (await result.isVisible()) break;
  }
  test.skip(!(await result.isVisible()), 'No electricity prices stored for today or tomorrow.');
  await expect(result.locator('dl')).toContainText('2 kWh');
  await expect(result.locator('dl')).toContainText('Estimated cost');

  await page.getByRole('button', { name: 'Schedule this run' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Washer is scheduled for' })).toBeVisible();
  const upcoming = page.locator('section[aria-labelledby=g-upcoming] li');
  await expect(upcoming).toHaveCount(1);
  await expect(upcoming).toContainText('Scheduled');

  // Same appliance and day again: the backend refuses, the page explains.
  await page.getByRole('button', { name: 'Find cheapest window' }).click();
  await page.getByRole('button', { name: 'Schedule this run' }).click();
  await expect(page.getByRole('alert')).toContainText('conflicting scheduled run');

  await upcoming.getByRole('button', { name: 'Cancel run' }).click();
  await expect(page.getByRole('alertdialog')).toBeFocused();
  await page.getByRole('button', { name: 'Yes, cancel run' }).click();
  const cancelled = page.locator('section[aria-labelledby=g-problem] li');
  await expect(cancelled).toContainText('Cancelled');
  await expect(page.getByText('Nothing planned.')).toBeVisible();
});

test('savings and achievements start empty for a new account', async ({ page }) => {
  await register(page);

  await page.getByRole('link', { name: 'Savings' }).click();
  await expect(page.getByText('Estimated', { exact: true })).toBeVisible();
  await expect(page.getByText('No runs this month.')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Next month' })).toBeDisabled();
  await page.getByRole('button', { name: 'Previous month' }).click();
  await expect(page).toHaveURL(/\/savings\?month=\d{4}-\d{2}$/);
  await expect(page.getByRole('table')).toHaveCount(0);
  await page.getByText('Show as table').click();
  await expect(page.locator('details tbody tr')).toHaveCount(12);

  await page.getByRole('link', { name: 'Achievements' }).click();
  await expect(page.getByRole('heading', { name: '0 of 7 unlocked' })).toBeVisible();
  await expect(page.locator('li.achievement')).toHaveCount(7);
  await expect(page.getByRole('progressbar')).toHaveCount(8);
  await expect(page.locator('li.achievement .badge')).toHaveText(Array(7).fill('Locked'));
});
