import { expect, test, type Page } from '@playwright/test'
import ru from '../src/i18n/ru.json' with { type: 'json' }

async function setup(page: Page, locale: 'en' | 'ru') {
  const control = { state: 'Connected', error: false, manager: true, pending: true, revoked: true, connected: true }
  const configurations = new Map<string, { enabled: boolean; clientId: string; instance: string }>()
  const actions: { path: string; body: unknown }[] = []
  const errors: string[] = []; page.on('pageerror', e => errors.push(e.message))
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
  await page.route('**/api/v1/**', async route => {
    const req = route.request(); const url = new URL(req.url()); const path = url.pathname; const instanceId = url.searchParams.get('instance') ?? '00000000-0000-0000-0000-000000000000'
    if (req.method() !== 'GET') actions.push({ path, body: req.postData() ? req.postDataJSON() : null })
    const account = { id: 'work-owner', email: 'manager@example.test', displayName: 'Company manager', accountType: 'Work', organizationId: 'company-1', uiLocale: locale, answerLanguage: 'en', timeZone: 'UTC' }
    if (path.endsWith('/auth/me')) return route.fulfill({ json: account })
    if (path.endsWith('/auth/connections')) return route.fulfill({ json: [] })
    if (path.endsWith('/auth/csrf')) return route.fulfill({ json: { token: 'fixture-csrf' } })
    if (path.endsWith('/identity/users/work-owner')) return route.fulfill({ json: { ...account, versionToken: 'djE6MQ' } })
    if (path.endsWith('/organizations/current')) return route.fulfill({ json: { id: 'company-1', name: 'Demo company', isManager: control.manager } })
    if (path.endsWith('/gitlab/instances')) return route.fulfill({ json: [{ instanceId: '00000000-0000-0000-0000-000000000000', instance: 'https://gitlab.com' }, ...[...configurations].map(([instanceId, c]) => ({ instanceId, instance: c.instance }))] })
    if (path.endsWith('/gitlab/connection')) {
      if (req.method() === 'DELETE') { control.state = 'Disconnected'; return route.fulfill({ json: { providerRevocationConfirmed: control.revoked } }) }
      if (instanceId !== '00000000-0000-0000-0000-000000000000') return route.fulfill({ json: { state: 'Disconnected', username: '', providerUserId: null, configured: configurations.has(instanceId), instance: configurations.get(instanceId)?.instance ?? 'https://gitlab.com' } })
      return control.error ? route.fulfill({ status: 503, json: { title: 'Unavailable' } }) : route.fulfill({ json: { state: control.state, username: 'gavriki', providerUserId: 101, configured: control.connected, lastError: '' } })
    }
    if (path.endsWith('/gitlab/configuration')) {
      if (req.method() === 'PUT') { if (instanceId === '00000000-0000-0000-0000-000000000000') control.state = 'ReconnectRequired'; else configurations.set(instanceId, req.postDataJSON()); return route.fulfill({ json: {} }) }
      if (instanceId !== '00000000-0000-0000-0000-000000000000') { const saved = configurations.get(instanceId); return route.fulfill({ json: { enabled: saved?.enabled ?? false, clientId: saved?.clientId ?? '', instance: saved?.instance ?? 'https://gitlab.com', hasSecret: !!saved, instanceLocked: !!saved, versionToken: 'djE6MQ', callbackUrl: 'https://sensei.example.test/api/v1/organizations/company-1/gitlab/callback' } }) }
      return route.fulfill({ json: { enabled: true, clientId: 'demo-oauth-client', hasSecret: true, instance: 'https://gitlab.com', instanceLocked: true, versionToken: 'djE6Mg', callbackUrl: 'https://sensei.example.test/api/v1/organizations/company-1/gitlab/callback' } })
    }
    if (path.endsWith('/gitlab/pending')) return route.fulfill({ json: control.pending && instanceId === '00000000-0000-0000-0000-000000000000' ? [{ ownerId: 'employee-1', displayName: 'Employee Ivan', email: 'ivan@company.example.test', username: 'ivan-example', providerUserId: 202, version: 3 }] : [] })
    if (path.endsWith('/gitlab/pending/employee-1')) { control.pending = false; return route.fulfill({ status: 204 }) }
    if (path.endsWith('/gitlab/sync')) return route.fulfill({ json: [{ repositoryId: 'repo-1', name: 'Sensei integration demo', decision: 'Allowed', error: '', expiresAt: '2026-12-04T21:30:00Z' }] })
    if (path.endsWith('/gitlab/start')) return route.fulfill({ status: 403, json: { code: 'recent_authentication_required' } })
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
  return { control, actions, errors }
}
for (const locale of ['en', 'ru'] as const) {
  test(`GitLab employee and manager settings (${locale})`, async ({ page }, info) => {
    const f = await setup(page, locale)
    const text = (key: string) => locale === 'ru' ? (ru as Record<string, string>)[key] ?? key : key
    await page.goto('/settings')
    await expect(page.getByRole('heading', { name: text('GitLab connection'), exact: true })).toBeVisible()
    await expect(page.getByText(text('GitLab is connected.'), { exact: true })).toBeVisible()
    await expect(page.getByRole('textbox', { name: text('OAuth application ID'), exact: true })).toHaveValue('demo-oauth-client')
    await expect(page.locator('input[name="clientSecret"]')).toHaveValue('')
    await expect(page.getByText('Employee Ivan', { exact: true })).toBeVisible()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: info.outputPath(`gitlab-${locale}.png`), fullPage: true })
    await page.getByRole('button', { name: text('Check GitLab permissions'), exact: true }).click()
    await expect(page.getByText('Sensei integration demo', { exact: true })).toBeVisible()
    await expect(page.getByText(text('Repository access verified.'), { exact: true })).toBeVisible()
    await page.getByRole('textbox', { name: text('Identity review reason') }).fill('Verified employee owns this GitLab identity')
    await page.getByRole('button', { name: text('Approve identity'), exact: true }).click()
    await expect(page.getByText(text('No GitLab identities awaiting review.'))).toBeVisible()
    expect(f.actions.find(x => x.path.endsWith('/pending/employee-1'))?.body).toEqual({ approve: true, reason: 'Verified employee owns this GitLab identity', version: 3 })
    f.control.revoked = false
    await page.getByRole('button', { name: text('Disconnect GitLab'), exact: true }).click()
    await expect(page.getByText(text('Disconnecting stops repository access through Sensei immediately. Reconnect GitLab to restore access.'))).toBeVisible()
    await page.getByRole('button', { name: text('Confirm disconnect'), exact: true }).click()
    await expect(page.getByText(text('GitLab is disconnected from Sensei. Revocation in GitLab was not confirmed. Revoke access in GitLab Authorized applications.'))).toBeVisible()
    await page.getByRole('button', { name: text('Connect GitLab'), exact: true }).click()
    await expect(page.getByRole('alert')).toContainText(text('Sign in again, then retry the GitLab action.'))
    expect(f.errors).toEqual([])
  })
}
test('GitLab loading failure recovers to pending identity with manager controls hidden for an employee', async ({ page }) => {
  const f = await setup(page, 'en'); f.control.manager = false; f.control.error = true
  await page.goto('/settings'); await expect(page.getByRole('alert')).toHaveText('Could not load the GitLab connection.')
  f.control.error = false; f.control.state = 'PendingReview'
  await page.getByRole('button', { name: 'Try again', exact: true }).click()
  await expect(page.getByText('GitLab identity is awaiting company manager review.', { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Check GitLab permissions' })).toHaveCount(0)
  await expect(page.getByRole('heading', { name: 'Company GitLab configuration' })).toHaveCount(0)
  expect(f.errors).toEqual([])
})

for (const locale of ['en', 'ru'] as const) test(`GitLab self-managed instance configuration ${locale}`, async ({ page }, info) => {
  const f = await setup(page, locale)
  const text = (key: string) => locale === 'ru' ? (ru as Record<string, string>)[key] ?? key : key
  await page.goto('/settings')
  await page.getByRole('button', { name: text('Add GitLab server'), exact: true }).click()
  await page.getByLabel(text('GitLab HTTPS base URL'), { exact: true }).fill('https://gitlab.company.test:8443/gitlab')
  await page.getByLabel(text('OAuth application ID'), { exact: true }).fill('company-oauth-client')
  await page.locator('input[name="clientSecret"]').fill('synthetic-company-secret')
  await page.locator('input[name="enabled"]').check()
  await page.getByRole('button', { name: text('Save GitLab configuration'), exact: true }).click()
  await expect(page.getByLabel(text('GitLab server'), { exact: true })).toContainText('https://gitlab.company.test:8443/gitlab')
  await expect(page.getByLabel(text('GitLab HTTPS base URL'), { exact: true })).toHaveAttribute('readonly', '')
  expect(f.actions.some(x => x.path.endsWith('/configuration') && (x.body as { instance?: string }).instance === 'https://gitlab.company.test:8443/gitlab')).toBe(true)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.screenshot({ path: info.outputPath(`gitlab-instance-${locale}.png`), fullPage: true, animations: 'disabled' })
  await page.getByLabel(text('GitLab server'), { exact: true }).selectOption('00000000-0000-0000-0000-000000000000')
  await expect(page.getByText(text('GitLab is connected.'), { exact: true })).toBeVisible()
  expect(f.errors).toEqual([])
})
