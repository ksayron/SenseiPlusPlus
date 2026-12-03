import { toggleNightAppearance } from './helpers/account-menu'
import { expect, test } from '@playwright/test'
import { fileURLToPath } from 'node:url'

test('journals are absent from the client and old links open the knowledge profile', async ({ page }, info) => {
  const journalRequests: string[] = []
  await page.addInitScript(() => localStorage.setItem('sensei:locale:v1', 'en'))
  await page.route('**/health', route => route.fulfill({ json: { status: 'Healthy' } }))
  await page.route('**/api/v1/**', route => {
    const path = new URL(route.request().url()).pathname.replace(/\/$/, '')
    if (path.startsWith('/api/v1/work/episodes') || path.startsWith('/api/v1/experience')) journalRequests.push(path)
    if (path === '/api/v1/auth/me') return route.fulfill({ json: { id: 'retired-owner', displayName: 'Demo developer', email: 'demo@example.test' } })
    if (path === '/api/v1/profile') return route.fulfill({ json: {
      account: { displayName: 'Demo developer', email: 'demo@example.test', createdAt: '2026-09-03T09:00:00Z' },
      focus: { specialization: 'Backend developer', stack: 'C#, .NET, PostgreSQL' },
      statistics: { assessedTopics: 1, totalTopics: 2, codeChecks: 8, reflections: 4, experienceEntries: 4 },
      topics: [{ id: 'collections', key: 'collections', name: 'Collections and the cost of an operation', estimate: .375, codeChecks: 2, learningFamilies: 0 }],
      recentChecks: [], updatedAt: '2026-12-02T09:00:00Z'
    } })
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
  await page.goto('/')
  await expect(page.getByRole('heading', { name: 'Quick actions' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Check your understanding of code', exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'View topic estimates', exact: true })).toBeVisible()
  await expect(page.locator('a[href^="/reflect"], a[href^="/experience"]')).toHaveCount(0)
  await expect(page.locator('.reflection-panel, .journal-preview, .prompt-card')).toHaveCount(0)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  for (const theme of ['light', 'night']) {
    if (theme === 'night') await toggleNightAppearance(page)
    await page.getByRole('heading', { level: 1 }).click()
    await page.evaluate(() => window.scrollTo(0, 0))
    await page.screenshot({ path: fileURLToPath(new URL(`../../.tmp/retired-journals/${info.project.name}-home-${theme}.png`, import.meta.url)), fullPage: true })
  }
  for (const oldPath of ['/reflect', '/experience?entry=old-id', '/experience/old-entry', '/reflect/old-episode']) {
    await page.goto(oldPath)
    await expect(page).toHaveURL(/\/profile$/)
    await expect(page.getByRole('heading', { name: 'Knowledge by topic', exact: true })).toBeVisible()
    await expect(page.locator('.profile-activity > div')).toHaveCount(2)
    await expect(page.locator('.profile-activity')).not.toContainText('Reflections')
    await expect(page.locator('.profile-activity')).not.toContainText('Experience')
    await expect(page.locator('a[href^="/reflect"], a[href^="/experience"]')).toHaveCount(0)
  }
  expect(journalRequests).toEqual([])
})
