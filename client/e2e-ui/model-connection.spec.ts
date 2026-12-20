import { readFileSync } from 'node:fs'
import { expect, test, type Page } from '@playwright/test'

const ru: Record<string, string> = JSON.parse(readFileSync(new URL('../src/i18n/ru.json', import.meta.url), 'utf8'))

async function setup(page: Page, locale: 'en' | 'ru', manager = true) {
  const settings = { endpoint: 'https://model.corporate.example/v1/chat/completions', model: 'company-review', enabled: false, hasKey: false, keyAvailable: false, recipientRevision: 1, credentialRevision: 0, versionToken: 'version-1' }
  const policy = { enabled: false, versionToken: "policy-1" }
  const control = { cliWrites: 0, cliReads: 0, fail: false, conflict: false, writes: 0, reads: 0 }
  const errors: string[] = []
  page.on('pageerror', e => errors.push(e.message))
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  const text = (key: string) => locale === 'ru' ? ru[key] ?? key : key
  await page.route('**/health', r => r.fulfill({ json: { status: 'healthy' } }))
  await page.route('**/api/v1/**', async route => {
    const request = route.request(), path = new URL(request.url()).pathname.replace(/\/$/, '')
    if (path === '/api/v1/auth/me') return route.fulfill({ json: { id: 'owner', displayName: 'Alex Morgan', email: 'manager@example.test', accountType: 'Work', organizationId: 'company', uiLocale: locale, answerLanguage: 'en', timeZone: 'UTC' } })
    if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'csrf' } })
    if (path === '/api/v1/auth/company/recovery') return route.fulfill({ json: { required: false } })
    if (path === '/api/v1/organizations/current') return route.fulfill({ json: { id: 'company', name: 'Example Engineering', isManager: manager } })
    if (path.endsWith('/knowledge-transfer-policy')) return route.fulfill({ json: { enabled: false, versionToken: 'version-1' } })
    if (path.endsWith('/gitlab/instances') || path.endsWith('/gitlab/pending')) return route.fulfill({ json: [] })
    if (path.endsWith('/gitlab/connection')) return route.fulfill({ json: { state: 'Disconnected', configured: false, username: '' } })
    if (path.endsWith('/gitlab/configuration')) return route.fulfill({ json: { enabled: false, clientId: '', hasSecret: false, versionToken: 'gitlab-v1' } })
    if (path.endsWith('/model-connection/codex-cli')) {
      if (request.method() === 'GET') { control.cliReads++; return route.fulfill({ json: policy }) }
      expect(request.method()).toBe('PUT')
      expect(request.headers()['if-match']).toBe('"' + policy.versionToken + '"')
      expect(request.headers()['x-csrf-token']).toBe('csrf')
      expect(request.postDataJSON()).toEqual({ enabled: !policy.enabled })
      policy.enabled = !policy.enabled
      policy.versionToken = 'policy-' + (++control.cliWrites + 1)
      return route.fulfill({ json: policy })
    }
    if (path.endsWith('/model-connection')) {
      if (request.method() === 'GET') { control.reads++; return control.fail ? route.fulfill({ status: 503, json: { title: 'Unavailable' } }) : route.fulfill({ json: settings }) }
      if (control.conflict) return route.fulfill({ status: 412, json: { code: 'precondition_failed' } })
      expect(request.headers()['if-match']).toBe(`"${settings.versionToken}"`)
      expect(request.headers()['x-csrf-token']).toBe('csrf')
      const body = request.postDataJSON()
      if (body.apiKey) { settings.hasKey = true; settings.keyAvailable = true; settings.credentialRevision++ }
      if (body.endpoint !== settings.endpoint || body.model !== settings.model) settings.recipientRevision++
      settings.endpoint = body.endpoint; settings.model = body.model; settings.enabled = body.enabled
      settings.versionToken = `version-${++control.writes + 1}`
      return route.fulfill({ json: settings })
    }
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
  return { settings, control, errors, text, policy }
}

for (const locale of ['en', 'ru'] as const) {
  test(`Codex CLI policy works independently of the gateway (${locale})`, async ({ page }, testInfo) => {
    const { control, settings, errors, text, policy } = await setup(page, locale)
    await page.goto('/settings?section=integrations&integration=model')
    const button = (key: string) => page.getByRole('button', { name: text(key), exact: true })
    const dialog = page.getByRole('dialog', { name: /Codex CLI[?]/ })
    await button('Allow Codex CLI').click()
    await expect(dialog).toContainText('OpenAI')
    await dialog.getByRole('button', { name: text('Cancel'), exact: true }).click()
    await expect(dialog).toHaveCount(0)
    expect(control.cliWrites).toBe(0)
    for (const key of ['Allow Codex CLI', 'Disable Codex CLI']) {
      await button(key).click()
      await dialog.getByRole('button', { name: text(key), exact: true }).click()
      await expect(dialog).toHaveCount(0)
      await expect(button(key === 'Allow Codex CLI' ? 'Disable Codex CLI' : 'Allow Codex CLI')).toBeVisible()
      expect(policy.enabled).toBe(key === 'Allow Codex CLI')
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    }
    await page.screenshot({ path: testInfo.outputPath('codex-cli-policy.png'), fullPage: true })
    expect(control.cliWrites).toBe(2)
    expect(control.writes).toBe(0)
    expect(settings.enabled).toBe(false)
    expect(settings.hasKey).toBe(false)
    expect(errors).toEqual([])
  })

  test(`company manager configures and rotates a key without restoring it to the form (${locale})`, async ({ page }, testInfo) => {
    const { control, settings, errors, text } = await setup(page, locale)
    await page.goto('/work?section=integrations&integration=gitlab')
    await page.getByRole('tab', { name: text('Model connection'), exact: true }).click()
    await expect(page.getByRole('heading', { name: text('Company model connection') })).toBeVisible()
    const configure = page.getByRole('button', { name: locale === 'en' ? 'Configure model' : '\u041d\u0430\u0441\u0442\u0440\u043e\u0438\u0442\u044c \u043c\u043e\u0434\u0435\u043b\u044c', exact: true })
    await configure.click()
    const key = page.getByLabel(text('Replacement API key'), { exact: true })
    await key.fill('fixture-secret-one')
    await page.getByLabel(text('Enable company model connection'), { exact: true }).check()
    await page.getByRole('button', { name: text('Save model connection'), exact: true }).click()
    await expect(page.locator('[data-tone=success]')).toContainText(text('Company model connection saved.'))
    await expect(page.getByRole('dialog', {name:text('Company model connection'), exact:true})).toHaveCount(0)
    await configure.click()
    await expect(key).toHaveValue('')
    await expect(page.getByText(text('An API key is stored on the server. Leave the field empty to keep it.'))).toBeVisible()
    await key.fill('fixture-secret-two')
    await page.getByRole('button', { name: text('Save model connection'), exact: true }).click()
    await expect.poll(() => control.writes).toBe(2)
    await expect(page.getByRole('dialog', {name:text('Company model connection'), exact:true})).toHaveCount(0)
    await configure.click()
    await expect(key).toHaveValue('')
    expect(settings.credentialRevision).toBe(2); expect(settings.recipientRevision).toBe(1)
    await page.screenshot({ path: testInfo.outputPath(`model-connection-${locale}.png`), fullPage: true })
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    expect(await page.locator('body').innerText()).not.toContain('fixture-secret')
    expect(errors).toEqual([])
  })
}

test('manager recovers from load and stale-write errors without retaining the submitted key', async ({ page }) => {
  const { control, text } = await setup(page, 'en'); control.fail = true
  await page.goto('/work?section=integrations&integration=gitlab'); await page.getByRole('tab', { name: text('Model connection'), exact: true }).click()
  await expect(page.getByRole('alert')).toHaveText('Could not load the model connection.')
  control.fail = false; await page.getByRole('button', { name: 'Try again', exact: true }).click()
  await page.getByRole('button', { name: 'Configure model', exact: true }).click()
  control.conflict = true
  await page.getByLabel('Replacement API key', { exact: true }).fill('fixture-secret-on-failure')
  await page.getByRole('button', { name: 'Save model connection', exact: true }).click()
  await expect(page.getByRole('dialog').getByRole('alert')).toHaveText('Connection settings changed. Reload settings before saving again.')
  await expect(page.getByLabel('Replacement API key', { exact: true })).toHaveValue('')
  await page.getByRole('button', { name: 'Reload settings', exact: true }).click()
  await expect(page.getByRole('dialog').getByRole('alert')).toHaveCount(0)
})

test('project members have no company model settings control or metadata requests', async ({ page }) => {
  const { control } = await setup(page, 'en', false)
  await page.goto('/work?section=integrations&integration=gitlab'); await expect(page.getByRole('heading', { name: 'Example Engineering' })).toBeVisible()
  await expect(page.getByRole('tab', { name: 'Model connection', exact: true })).toHaveCount(0)
  expect(control.reads).toBe(0)
  expect(control.cliReads).toBe(0)
})
