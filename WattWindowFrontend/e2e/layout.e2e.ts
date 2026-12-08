import { expect, test } from '@playwright/test';
import { addAppliance, addPlug, api, findOverflow, register } from './helpers';

// Long but realistic names: the hardest case for cards, lists and tables.
const LONG_PLUG = 'Steckdose Waschküche links neben dem Wäschetrockner';
const LONG_APPLIANCE = 'Kühlgefrierkombinationseinbaugerät (Keller)';

const WIDTHS = [320, 390, 768, 1024, 1440];

test('nothing sticks out on any page or state, from a small phone to a desktop', async ({ page }) => {
  test.setTimeout(240_000);
  await register(page);
  const plug = await addPlug(page, LONG_PLUG);
  const kitchen = await addPlug(page, 'Kitchen plug');
  // A plug can only be deleted once it reported OFF; the simulator answers within a second.
  await api(page, 'POST', `/api/smartplug/${kitchen}/off`);
  const appliance = await addAppliance(page, LONG_APPLIANCE, plug);
  const tomorrow = new Date(Date.now() + 86_400_000).toLocaleDateString('en-CA', { timeZone: 'Europe/Vienna' });
  const scheduled = await page.request.post('/api/scheduledrun', {
    data: { applianceId: appliance, date: tomorrow },
    headers: { 'X-XSRF-TOKEN': decodeURIComponent((await page.context().cookies()).find((c) => c.name === 'XSRF-TOKEN')!.value) },
  });

  const problems: string[] = [];
  const check = async (state: string) => {
    await page.waitForLoadState('networkidle');
    for (const p of await findOverflow(page)) problems.push(`${page.viewportSize()!.width}px ${state}: ${p}`);
  };

  for (const width of WIDTHS) {
    await page.setViewportSize({ width, height: 900 });

    await page.goto('/dashboard');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Electricity prices');
    await check('dashboard');
    if (width < 960) {
      await page.getByRole('button', { name: 'Menu' }).click();
      await check('menu open');
      await page.keyboard.press('Escape');
    }

    await page.goto('/appliances');
    await check('appliance list');
    await page.goto('/appliances/new');
    await page.getByRole('button', { name: 'Add appliance' }).click();
    await check('appliance form with errors');
    await page.goto(`/appliances/${appliance}`);
    await check('appliance details');
    await page.getByRole('button', { name: 'Delete' }).click();
    await check('appliance delete confirmation');
    await page.goto(`/appliances/${appliance}/edit`);
    await check('appliance edit form');

    await page.goto('/smart-plugs');
    await check('plug list');
    await page.getByRole('button', { name: 'Add plug' }).first().click();
    await page.locator('form').getByRole('button', { name: 'Add plug' }).click();
    await check('add plug form with errors');
    await page.goto('/smart-plugs');
    const card = page.locator('app-plug-card').filter({ hasText: 'Kitchen plug' });
    await card.getByRole('button', { name: 'Edit' }).click();
    await check('plug edit form');
    await page.goto('/smart-plugs');
    await page.locator('app-plug-card').filter({ hasText: 'Kitchen plug' }).getByRole('button', { name: 'Delete' }).click();
    await check('plug delete confirmation');

    await page.goto(`/runs?appliance=${appliance}`);
    await page.getByRole('button', { name: 'Find cheapest window' }).click();
    await expect(page.locator('.result, .problem').first()).toBeVisible();
    await check('run planning result');
    if (scheduled.ok()) {
      await page.locator('section[aria-labelledby=g-upcoming] li').getByRole('button', { name: 'Cancel run' }).click();
      await check('cancel run confirmation');
    }

    await page.goto('/savings');
    await page.getByText('Show as table').click();
    await check('savings with table');
    await page.goto('/achievements');
    await check('achievements');
    await page.goto('/no-such-page');
    await check('page not found');
  }

  await api(page, 'POST', '/api/auth/logout');
  for (const width of WIDTHS) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto('/login');
    await page.getByRole('button', { name: 'Sign in' }).click();
    await check('sign-in with errors');
    await page.goto('/register');
    await page.getByRole('button', { name: 'Create account' }).click();
    await check('register with errors');
  }

  expect(problems, problems.join('\n')).toEqual([]);
});
