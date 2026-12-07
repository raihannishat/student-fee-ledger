import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';

const pages = ['/students', '/admission', '/collections', '/dues', '/audit', '/setup'];

for (const path of pages) {
  test(`no serious accessibility problems on ${path}`, async ({ page }) => {
    await page.goto(path);
    await page.waitForLoadState('networkidle');
    const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa']).analyze();
    const serious = results.violations.filter((v) => v.impact === 'serious' || v.impact === 'critical');
    expect(serious.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`)).toEqual([]);
  });
}

test('main navigation can be reached and used with the keyboard', async ({ page }) => {
  await page.goto('/students');
  // Tab from the start of the page to the "Admission" link and open it with Enter.
  for (let i = 0; i < 10; i++) {
    await page.keyboard.press('Tab');
    if ((await page.evaluate(() => document.activeElement?.textContent)) === 'Admission') break;
  }
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(/\/admission$/);
  await expect(page.getByRole('heading', { name: 'Admission' })).toBeVisible();
});
