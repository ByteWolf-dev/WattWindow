import { expect, test } from '@playwright/test';
import { addAppliance, addPlug, expectNoSideScroll, register } from './helpers';

test('every page fits a phone screen and the menu works with touch and keyboard', async ({ page }) => {
  await register(page);
  const plug = await addPlug(page, 'Hall plug');
  await addAppliance(page, 'Kettle with a rather long name for a small screen', plug);

  const menu = page.getByRole('button', { name: 'Menu' });
  for (const [link, heading] of [
    ['Dashboard', 'Electricity prices'],
    ['Appliances', 'Appliances'],
    ['Smart plugs', 'Smart plugs'],
    ['Runs', 'Scheduled runs'],
    ['Savings', 'Savings'],
    ['Achievements', 'Achievements'],
  ]) {
    await menu.click();
    await expect(menu).toHaveAttribute('aria-expanded', 'true');
    await page.getByRole('link', { name: link, exact: true }).click();
    await expect(menu).toHaveAttribute('aria-expanded', 'false');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText(heading);
    await page.waitForLoadState('networkidle');
    await expectNoSideScroll(page);
  }

  await menu.click();
  await page.keyboard.press('Escape');
  await expect(page.getByRole('navigation', { name: 'Main' })).toBeHidden();
  await expect(menu).toBeFocused();
});
