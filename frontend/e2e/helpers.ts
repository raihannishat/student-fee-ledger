import { expect, type Page } from '@playwright/test';

export const apiUrl = process.env.E2E_API_URL ?? 'http://localhost:8080';

export const unique = (prefix: string) => `${prefix} ${Date.now().toString(36)}${Math.floor(Math.random() * 1e4)}`;

export function randomMobile(): string {
  return `017${Math.floor(10_000_000 + Math.random() * 89_999_999)}`;
}

/** Creates a branch and a two-course program through the Setup screen and selects the branch. */
export async function setUpBranchAndProgram(page: Page) {
  const branch = unique('E2E Branch');
  const program = unique('E2E Program');

  await page.goto('/setup');
  await page.getByLabel('New branch name').fill(branch);
  await page.getByRole('button', { name: 'Create branch' }).click();
  await expect(page.getByRole('cell', { name: branch })).toBeVisible();

  await page.getByLabel('Program name').fill(program);
  await page.getByLabel('Course 1 name').fill('Frontend');
  await page.getByLabel('Course 1 fee').fill('5000');
  await page.getByRole('button', { name: '+ Add course' }).click();
  await page.getByLabel('Course 2 name').fill('Backend');
  await page.getByLabel('Course 2 fee').fill('7000');
  await page.getByRole('button', { name: 'Create program' }).click();
  await expect(page.getByRole('heading', { name: program })).toBeVisible();

  const option = page.getByLabel('Your branch').locator('option', { hasText: branch });
  await page.getByLabel('Your branch').selectOption((await option.getAttribute('value'))!);
  return { branch, program };
}

/** Admits a student with both courses and a 15% discount; returns to the student page. */
export async function admitStudent(page: Page, program: string) {
  const name = unique('Student');
  await page.goto('/admission');
  await page.getByLabel('Student name').fill(name);
  await page.getByLabel('Mobile number').fill(randomMobile());
  await page.getByLabel('Program').selectOption({ label: program });
  await page.getByLabel(/Frontend/).check();
  await page.getByLabel(/Backend/).check();
  await page.getByLabel('Discount (%)').fill('15');
  await page.getByRole('button', { name: 'Save admission' }).click();
  await expect(page.getByText(`${name} has been admitted`)).toBeVisible();
  await page.getByRole('link', { name: /Open student/ }).click();
  await expect(page.getByRole('heading', { name })).toBeVisible();
  return name;
}
