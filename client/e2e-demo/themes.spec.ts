import { test, expect } from '@playwright/test'
import { themes } from '../src/demo/themes'
import { fileURLToPath } from 'node:url'

test('resumes a retired palette using the component gallery', async ({ page }) => {
  await page.goto('/ui-demo.html')
  await page.evaluate(() => localStorage.setItem('sensei-ui-demo:color-theme:v1', 'dusk'))
  await page.reload()
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'coastal-night')
  await expect(page.getByRole('button', { name: 'Choose color theme. Current: Graphite Dark' })).toBeVisible()
  await page.evaluate(() => localStorage.setItem('sensei-ui-demo:color-theme:v1', 'botanical'))
  await page.reload()
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'coastal')
  await expect(page.getByRole('button', { name: 'Choose color theme. Current: Graphite Light' })).toBeVisible()
})

test('previews each palette, resumes the chosen theme', async ({ page }, testInfo) => {
  await page.goto('/ui-demo.html')
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'coastal')
  for (const theme of themes) {
    const picker = page.getByRole('button', { name: /^Choose color theme/ })
    await picker.click()
    const option = page.getByRole('button', { name: `${theme.name} ${theme.description}`, exact: true })
    await option.click()
    await expect(page.locator('html')).toHaveAttribute('data-theme', theme.id)
    await expect(option).toHaveAttribute('aria-pressed', 'true')
    await page.keyboard.press('Escape')
    await expect(picker).toBeFocused()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true)
    await page.screenshot({ path: fileURLToPath(new URL(`../../.tmp/retire-gallery/${testInfo.project.name}-theme-${theme.id}.png`, import.meta.url)), fullPage: true })
  }
  await page.reload()
  const lastTheme = themes.at(-1)!
  await expect(page.locator('html')).toHaveAttribute('data-theme', lastTheme.id)
  await expect(page.getByText(lastTheme.tokens.primary, { exact: true })).toBeVisible()
  await page.screenshot({ path: fileURLToPath(new URL(`../../.tmp/retire-gallery/${testInfo.project.name}-gallery.png`, import.meta.url)), fullPage: true })
  await page.getByRole('button', { name: /^Choose color theme/ }).click()
  await expect(page.getByRole('region', { name: 'Light themes' }).getByRole('button')).toHaveCount(3)
  await expect(page.getByRole('region', { name: 'Dark themes' }).getByRole('button')).toHaveCount(3)
  await page.screenshot({ path: fileURLToPath(new URL(`../../.tmp/retire-gallery/${testInfo.project.name}-theme-picker.png`, import.meta.url)) })
})
