import { expect, test } from '@playwright/test'

test.beforeEach(async ({ page }) => {
  let confirmed = false
  let revoked = false
  const expiresAt = new Date(Date.now() + 30 * 24 * 60 * 60 * 1000).toISOString()
  await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
  await page.route('**/api/v1/**', route => {
    const path = new URL(route.request().url()).pathname.replace(/\/$/, '')
    if (path === '/api/v1/auth/me') return route.fulfill({ json: { id: 'account-1', email: 'agent@example.test', displayName: 'Agent tester' } })
    if (path === '/api/v1/profile') return route.fulfill({ json: {
      account: { displayName: 'Agent tester', email: 'agent@example.test', avatarKey: 'robot', createdAt: '2026-10-03T10:00:00Z' },
      focus: { specialization: '', stack: '' }, statistics: { assessedTopics: 0, totalTopics: 0, codeChecks: 0 },
      topics: [], recentChanges: [], updatedAt: '2026-12-03T10:00:00Z',
    } })
    if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'csrf-fixture' } })
    if (path === '/api/v1/auth/cli-consent/fixture') return route.fulfill({ json: { clientName: 'Sensei++ local evidence agent', scopes: ['concepts:read', 'code-checks:write', 'offline_access'], account: 'account-1' } })
    if (path === '/api/v1/auth/providers') return route.fulfill({ json: [] })
    if (path === '/api/v1/auth/methods') return route.fulfill({ json: { hasPassword: true, profiles: [] } })
    if (path === '/api/v1/auth/connections') return route.fulfill({ json: [{ id: 'connection-1', createdAt: '2026-10-03T10:00:00Z', expiresAt, revoked }] })
    if (path === '/api/v1/auth/reauthentication') return route.fulfill({ status: confirmed ? 204 : 403 })
    if (path === '/api/v1/auth/reauthenticate') {
      expect(route.request().postDataJSON()).toEqual({ password: 'fixture password' })
      confirmed = true
      return route.fulfill({ status: 204 })
    }
    if (path.endsWith('/revoke')) {
      expect(confirmed).toBe(true)
      revoked = true
      return route.fulfill({ status: 204 })
    }
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
})

test('consent makes permissions and the current account inspectable', async ({ page }, info) => {
  await page.goto('/agent/authorize?request=fixture')
  await expect(page.getByRole('heading', { name: 'Connect your local evidence agent' })).toBeVisible()
  await expect(page.getByText('agent@example.test', { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Allow this connection' })).toBeEnabled()
  await expect(page.getByText('Watching stays local.', { exact: false })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBeTruthy()
  await page.screenshot({ path: `.tmp/agent-auth-visuals/${info.project.name}-consent.png`, fullPage: true })
})

test('Russian consent describes code synchronization without retired journals', async ({ page }, info) => {
  await page.addInitScript(() => localStorage.setItem('sensei:locale:v1', 'ru'))
  await page.goto('/agent/authorize?request=fixture')
  await expect(page.locator('.agent-boundary')).toContainText('Проверки кода отправляются при синхронизации')
  await expect(page.locator('.agent-panel')).not.toContainText(/рефлекси|подтверждать опыт|журнал опыта/i)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.screenshot({ path: `.tmp/agent-auth-visuals/${info.project.name}-consent-ru.png`, fullPage: true })
})

test('connection revocation requires password confirmation', async ({ page }) => {
  await page.goto('/connections')
  await page.getByRole('button', { name: 'Revoke connection', exact: true }).click()
  await page.getByRole('button', { name: 'Confirm change', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Confirm your account', exact: true })).toBeVisible()
  await page.getByLabel('Account password', { exact: true }).fill('fixture password')
  await page.getByRole('button', { name: 'Confirm with password', exact: true }).click()
  await expect(page.getByText('Revoked', { exact: true })).toBeVisible()
  await expect(page.getByLabel('Account password', { exact: true })).toHaveCount(0)
})
