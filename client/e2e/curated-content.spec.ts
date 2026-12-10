import { expect, test } from '@playwright/test'
import { learner } from './learner-fixture'

test('published article opens its mini-lesson; bookmark and reading status survive reload', async ({ page }) => {
  const title = 'Program entry point'
  await learner(page)
  await page.goto('/learn/materials')
  await page.getByRole('searchbox').fill(title)
  const card = page.locator('a.material-card').filter({ has: page.getByRole('heading', { name: title, exact: true }) })
  await expect(card).toBeVisible()
  await card.click()
  await expect(page.getByRole('heading', { name: title, exact: true })).toBeVisible()
  await page.getByRole('link', { name: 'Mini-lessons for this material' }).click()
  const group = page.locator('.material-mini-lessons')
  await group.locator('summary').first().click()
  await expect(group.getByRole('heading', { name: 'Worked example' })).toBeVisible()
  await page.getByRole('button', { name: 'Add bookmark' }).click()
  await expect(page.getByRole('button', { name: 'Remove bookmark' })).toHaveAttribute('aria-pressed', 'true')
  await page.getByRole('button', { name: 'Mark as read' }).click()
  await expect(page.getByRole('button', { name: 'Mark as unread' })).toHaveAttribute('aria-pressed', 'true')
  await page.reload()
  await expect(page.getByRole('button', { name: 'Mark as unread' })).toHaveAttribute('aria-pressed', 'true')
  await page.goto('/learn/bookmarks')
  await expect(page.locator('a.material-card').filter({ hasText: title })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
})
