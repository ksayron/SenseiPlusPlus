import { expect, test } from '@playwright/test'

test.use({ reducedMotion: 'reduce' })

test('Sign-in uses a loading skeleton and still shows an unavailable server error', async ({ page }) => {
  let finish!: () => void
  const verification = new Promise<void>(resolve => { finish = resolve })
  await page.route('**/api/v1/auth/me', async route => {
    await verification
    return route.fulfill({ status: 503, json: { title: 'Unavailable' } })
  })
  await page.goto('/')
  const loader = page.locator('[data-slot="loading-state"]')
  try {
    await expect(loader).toBeVisible()
    await expect(loader.locator('[data-slot="skeleton"]')).not.toHaveCount(0)
    const spinner = loader.locator('[data-slot="spinner"]')
    await expect(spinner).toBeVisible()
    await expect(spinner).toHaveCSS('animation-name', 'none')
    await expect(loader.locator('.sr-only')).toHaveCSS('width', '1px')
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  } finally { finish() }
  await expect(page.getByRole('alert')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Retry connection' })).toBeVisible()
  await expect(loader).toHaveCount(0)
})
