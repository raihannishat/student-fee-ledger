import { expect, test } from '@playwright/test';
import { admitStudent, apiUrl, setUpBranchAndProgram } from './helpers';

// The cashier's computer is in another time zone: every time must still be shown in Bangladesh time.
test.use({ timezoneId: 'America/New_York' });

test('admission, payment, double-click, reversal and daily collection', async ({ page, request }) => {
  const { program } = await setUpBranchAndProgram(page);
  await admitStudent(page, program);

  // 12,000 total, 15% discount = 1,800, payable 10,200.
  await expect(page.getByText('Tk 10,200').first()).toBeVisible();
  const studentId = page.url().split('/').pop()!;

  // A double click on "Take payment" must create exactly one payment.
  await page.getByLabel('Amount (Tk)').fill('3000');
  await page.getByRole('button', { name: 'Take payment' }).dblclick();
  await expect(page.getByText(/Receipt \d{10} saved/)).toBeVisible();
  let detail = await (await request.get(`${apiUrl}/students/${studentId}`)).json();
  expect(detail.payments).toHaveLength(1);
  expect(detail.due).toBe(7200);

  // Times are shown in Dhaka time, not New York time.
  const receivedAt = new Date(detail.payments[0].receivedAt);
  const dhakaTime = new Intl.DateTimeFormat('en-GB', {
    timeZone: 'Asia/Dhaka',
    hour: '2-digit',
    minute: '2-digit',
    hour12: true,
  }).format(receivedAt);
  await expect(page.getByRole('cell', { name: new RegExp(dhakaTime, 'i') }).first()).toBeVisible();

  // More than the due is refused before it reaches the server.
  await page.getByLabel('Amount (Tk)').fill('999999');
  await page.getByRole('button', { name: 'Take payment' }).click();
  await expect(page.getByText(/cannot be more than the due/)).toBeVisible();

  // A double click on "Reverse payment" reverses once.
  await page.getByRole('button', { name: 'Reverse', exact: true }).click();
  await page.getByLabel('Reason (required)').fill('Entered wrong amount');
  await page.getByRole('button', { name: 'Reverse payment' }).dblclick();
  await expect(page.getByText('Reversed', { exact: true })).toBeVisible();
  detail = await (await request.get(`${apiUrl}/students/${studentId}`)).json();
  expect(detail.payments[0].reversal.reason).toBe('Entered wrong amount');
  expect(detail.due).toBe(10200);

  await page.getByLabel('Amount (Tk)').fill('5000');
  await page.getByRole('button', { name: 'Take payment' }).click();
  await expect(page.getByText(/Receipt \d{10} saved/)).toBeVisible();

  // Printable receipt.
  await page.getByRole('link', { name: 'Print receipt' }).click();
  await expect(page.getByText('Money receipt')).toBeVisible();
  await expect(page.locator('.receipt-amount')).toContainText('Tk 5,000');

  // Daily collection: 8,000 collected, 3,000 reversed, 5,000 net.
  await page.goto('/collections');
  await expect(page.getByText('Net cash for the day')).toBeVisible();
  await expect(page.locator('.stat', { hasText: 'Net cash' })).toContainText('Tk 5,000');
  await expect(page.locator('.stat', { hasText: 'Reversed' })).toContainText('Tk 3,000');

  // Receipt audit stays clean.
  await page.goto('/audit');
  await expect(page.getByText('All branches: no missing and no duplicate receipt numbers.')).toBeVisible();
});

test('errors are explained, never a blank page', async ({ page }) => {
  await page.route('**/students?**', (route) => route.abort('connectionrefused'));
  await page.goto('/students');
  await expect(page.getByText(/Cannot reach the server/)).toBeVisible();
  await expect(page.getByRole('button', { name: 'Try again' })).toBeVisible();
  await page.unroute('**/students?**');

  await page.goto('/students/00000000-0000-0000-0000-000000000000');
  await expect(page.getByText('Student was not found.')).toBeVisible();
});

test('invalid admission input is shown next to the field', async ({ page }) => {
  const { program } = await setUpBranchAndProgram(page);
  await page.goto('/admission');
  await page.getByLabel('Student name').fill('Invalid Mobile');
  await page.getByLabel('Mobile number').fill('12345');
  await page.getByLabel('Program').selectOption({ label: program });
  await page.getByLabel(/Frontend/).check();
  await page.getByRole('button', { name: 'Save admission' }).click();
  await expect(page.getByText(/valid Bangladeshi mobile number/)).toBeVisible();
});
