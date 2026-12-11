import { chromium, expect } from '@playwright/test';
const browser = await chromium.launch({ channel: process.env.PLAYWRIGHT_CHANNEL ?? (process.env.CI ? 'chromium' : 'msedge'), headless: true });
try {
  const page = await browser.newPage({ locale: 'en-US' });
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  await page.goto(process.env.SENSEI_UI_SMOKE_URL);
  await expect(page.getByText('Connected fixture', { exact: true })).toBeVisible();
  if (process.env.SENSEI_UI_SMOKE_PHASE === 'draft') {
    await page.getByRole('button', { name: 'Preview staged code', exact: true }).click();
    await page.getByRole('button', { name: 'Generate questions', exact: true }).click();
    await expect(page.getByRole('heading', { name: 'Checked arithmetic', exact: true })).toBeVisible();
    await page.getByLabel('Your answer', { exact: true }).fill('A checked context throws on overflow; it does not wrap.');
    await expect(page.getByRole('status').filter({ hasText: 'Saved locally' })).toBeVisible();
  } else if (process.env.SENSEI_UI_SMOKE_PHASE === 'resume') {
    await page.getByRole('button', { name: /Checked arithmetic/ }).click();
    // Resuming selects the first unanswered question. Check the saved first answer explicitly.
    await page.getByRole('button', { name: 'Choose a question 2', exact: true }).waitFor();
    await page.getByRole('button', { name: 'Choose a question 1', exact: true }).click();
    await expect(page.getByLabel('Your answer', { exact: true })).toHaveValue('A checked context throws on overflow; it does not wrap.');
    await expect(page.locator('.cm-content')).toContainText('local-preview-only-marker');
    await expect(page.locator('.cm-content')).not.toContainText('Changed');
    for (let i = 2; i <= 4; i++) {
      await page.getByRole('button', { name: 'Choose a question ' + i, exact: true }).click();
      await page.getByLabel('Your answer', { exact: true }).fill('A checked context throws on overflow, including boundary cases.');
    }
    await page.getByRole('button', { name: 'Get AI feedback', exact: true }).click();
    await expect(page.getByRole('heading', { name: 'AI feedback', exact: true })).toBeVisible();
    await page.getByRole('button', { name: 'Prepare reports', exact: true }).click();
    await expect(page.getByRole('alert')).toContainText('Staged code changed.');
    await expect(page.getByRole('button', { name: 'Confirm Personal saving', exact: true })).toHaveCount(0);
  } else {
    await page.getByRole('button', { name: /Checked arithmetic/ }).click();
    await page.getByRole('button', { name: 'Prepare reports', exact: true }).click();
    await page.getByRole('button', { name: 'Preview Personal report', exact: true }).click();
    await page.getByRole('button', { name: 'Confirm Personal saving', exact: true }).click();
    await expect(page.locator('.result-state').getByText('Synced', { exact: true })).toBeVisible();
    await page.reload();
    await expect(page.locator('.result-state').getByText('Synced', { exact: true })).toBeVisible();
    await expect(page.locator('.cm-content')).toContainText('local-preview-only-marker');
  }
  expect(errors).toEqual([]);
} finally { await browser.close(); }
