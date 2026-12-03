import { selectInterfaceLanguage } from './helpers/account-menu'
import { expect, test, type Page } from '@playwright/test'
import type { DeveloperProfile } from '../src/profile/ProfilePage'

function profile(): DeveloperProfile {
  return {
    account: { displayName: 'Developer', email: 'developer@example.test', createdAt: '2026-09-03T09:00:00Z' },
    focus: { specialization: 'backend', stack: 'C#, .NET' },
    statistics: { assessedTopics: 1, totalTopics: 2, codeChecks: 1 },
    topics: [
      { id: 'collections', key: 'collections-fixture', name: 'Collections', description: 'Collection operations and their cost.', estimate: .375, codeChecks: 1, learningFamilies: 2 },
      { id: 'async', key: 'async-fixture', name: 'Async operations', description: 'Asynchronous operations.', estimate: null, codeChecks: 0, learningFamilies: 0 },
      { id: 'folder', key: 'folder-fixture', name: 'Navigation folder', description: 'Grouping only.', isFolder: true, estimate: null, codeChecks: 0, learningFamilies: 0 },
    ],
    recentChanges: [{ id: 'check-1', kind: 'codeCheck', title: 'Personal project check', receivedAt: '2026-12-03T09:00:00Z', path: '/practice/code-checks?check=check-1', impacts: [{ conceptId: 'collections', name: 'Collections', before: .25, after: .375, score: .5, applied: true }] }],
    updatedAt: '2026-12-03T09:00:00Z',
  }
}
async function setup(page: Page, value: DeveloperProfile, failure = false) {
  const control = { fail: failure }
  await page.addInitScript(() => localStorage.setItem('sensei:locale:v1', 'en'))
  await page.route('**/health', route => route.fulfill({ json: { status: 'Healthy' } }))
  await page.route('**/api/v1/**', route => {
    const path = new URL(route.request().url()).pathname.replace(/\/$/, '')
    if (path === '/api/v1/auth/me') return route.fulfill({ json: { id: 'profile-owner', ...value.account, uiLocale: 'en' } })
    if (path === '/api/v1/profile') return control.fail ? route.fulfill({ status: 503, json: { detail: 'Profile temporarily unavailable.' } }) : route.fulfill({ json: value })
    if (path === '/api/v1/learning/reading-materials') return route.fulfill({ json: [] })
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
  return control
}

test('profile filters concept estimates without treating folders or unknown concepts as zero', async ({ page }) => {
  const value = profile(); await setup(page, value); await page.goto('/profile')
  await expect(page.locator('.profile-topic')).toHaveCount(1)
  await expect(page.locator('.profile-topic')).toContainText('38%')
  await expect(page.locator('.profile-topic a')).toHaveAttribute('href', '/profile/concepts/collections')
  await page.getByRole('combobox', { name: 'Show concepts', exact: true }).selectOption('all')
  await expect(page.locator('.profile-topic')).toHaveCount(2)
  const unknown = page.locator('.profile-topic').filter({ hasText: 'Async operations' })
  await expect(unknown).toContainText('No estimate yet'); await expect(unknown.locator('meter')).toHaveCount(0)
  await page.getByRole('searchbox', { name: 'Find a concept' }).fill('missing')
  await expect(page.getByText('No concepts match this view.', { exact: true })).toBeVisible()
  await page.getByRole('searchbox', { name: 'Find a concept' }).fill('')
  value.topics[0].estimate = 7 / 12
  await page.getByRole('button', { name: 'Refresh profile' }).click()
  await expect(page.locator('.profile-topic').filter({ hasText: 'Collections' })).toContainText('58%')
  await selectInterfaceLanguage(page, 'ru')
  await expect(page.getByRole('heading', { name: 'Знания по концептам', exact: true })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
})

test('first-time profile and a recoverable load error retain concept navigation', async ({ page }) => {
  const value = profile(); value.topics = value.topics.map(concept => ({ ...concept, estimate: null, codeChecks: 0, learningFamilies: 0 })); value.recentChanges = []
  const control = await setup(page, value, true); await page.goto('/profile')
  await expect(page.getByRole('heading', { name: 'Could not load your profile' })).toBeVisible()
  control.fail = false; await page.getByRole('button', { name: 'Try again' }).click()
  await expect(page.locator('.profile-topic')).toHaveCount(0)
  await page.getByRole('button', { name: 'Show all concepts', exact: true }).click()
  await expect(page.locator('.profile-topic')).toHaveCount(2)
  await expect(page.locator('meter')).toHaveCount(0)
  await expect(page.locator('.profile-topic a').first()).toHaveAttribute('href', /^\/profile\/concepts\//)
})
