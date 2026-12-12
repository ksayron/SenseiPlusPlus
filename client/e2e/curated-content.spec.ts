import { expect, test } from '@playwright/test'
import { learner } from './learner-fixture'

test('published article opens its exercises; bookmark and reading status survive reload', async ({ page }) => {
  const title = 'Program entry point'
  await learner(page)
  await page.goto('/learn/materials')
  await page.getByRole('searchbox').fill(title)
  const card = page.locator('a.material-card').filter({ has: page.getByRole('heading', { name: title, exact: true }) })
  await expect(card).toBeVisible()
  await card.click()
  await expect(page.getByRole('heading', { name: title, exact: true })).toBeVisible()
  await page.getByRole('link', { name: 'Lesson exercises' }).click()
  const group = page.locator('.lesson-exercises')
  await group.getByRole('textbox').fill('Hello, Lin!')
  await group.getByRole('button', { name: 'Check answer' }).click()
  await expect(group.getByRole('status')).toContainText('Correct')
  await expect(page.locator('.reader-footer button')).toHaveAttribute('aria-pressed', 'false')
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
