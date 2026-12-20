import { readFileSync } from 'node:fs'
import { expect, test, type Page } from '@playwright/test'

const en: Record<string, string> = JSON.parse(readFileSync(new URL('../src/i18n/en.json', import.meta.url), 'utf8'))
const ru: Record<string, string> = JSON.parse(readFileSync(new URL('../src/i18n/ru.json', import.meta.url), 'utf8'))
async function setup(page: Page, locale: 'en' | 'ru', work = true, expired = false) {
  const requests: string[] = [], errors: string[] = []
  page.on('pageerror', error => errors.push(error.message))
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
  await page.route('**/api/v1/**', route => {
    const path = new URL(route.request().url()).pathname
    requests.push(path)
    if (path === '/api/v1/auth/me') return route.fulfill({ json: { id: 'owner', email: 'work@example.test', displayName: 'Work user', accountType: work ? 'Work' : 'Personal', organizationId: work ? 'company' : null, uiLocale: locale, answerLanguage: 'en', timeZone: 'UTC' } })
    if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'csrf' } })
    if (path === '/api/v1/auth/company/recovery') return route.fulfill({ json: { required: false } })
    if (path === '/api/v1/auth/work-cli-consent/fixture') return expired ? route.fulfill({ status: 404, json: {} }) : route.fulfill({ json: { clientName: 'Sensei++ Work agent', account: 'owner', scopes: ['openid', 'profile', 'offline_access', 'work:model:invoke'] } })
    return route.fulfill({ status: 404, json: {} })
  })
  return { requests, errors, text: (key: string) => locale === 'ru' ? ru[key] ?? key : en[key] ?? key }
}
for (const locale of ['en', 'ru'] as const) {
  test(`${locale} Work consent explains direct requests and company key scope`, async ({ page }, info) => {
    const f = await setup(page, locale)
    await page.goto('/agent/work/authorize?request=fixture')
    await expect(page.getByRole('heading', { name: f.text('Connect Work agent'), exact: true })).toBeVisible()
    await expect(page.getByText(f.text('Obtain the company model key only for repositories you can access. Model requests go directly from the device to the company-configured endpoint.'))).toBeVisible()
    await expect(page.getByText(f.text('The model key stays in process memory. This connection does not grant access to Personal history or company management.'))).toBeVisible()
    await expect(page.getByRole('button', { name: f.text('Allow this connection'), exact: true })).toBeEnabled()
    expect(f.requests.some(path => path.includes('/cli-consent/'))).toBe(false)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    expect(f.errors).toEqual([])
    await page.screenshot({ path: `.tmp/issue63-work-consent/${info.project.name}-${locale}.png`, fullPage: true })
  })
  test(`${locale} Personal account cannot consent to Work access`, async ({ page }) => {
    const f = await setup(page, locale, false)
    await page.goto('/agent/work/authorize?request=fixture')
    await expect(page.getByRole('alert')).toHaveText(f.text('A Work account is required. Sign out, then restart Work sign-in from the CLI.'))
    await expect(page.getByRole('link', { name: f.text('Sign out'), exact: true })).toHaveAttribute('href', '/sign-out')
    await expect(page.getByRole('button', { name: f.text('Allow this connection'), exact: true })).toHaveCount(0)
    expect(f.requests.some(path => path.includes('consent'))).toBe(false)
  })
}
test('expired Work authorization has a concrete restart action', async ({ page }) => {
  await setup(page, 'en', true, true)
  await page.goto('/agent/work/authorize?request=fixture')
  await expect(page.getByRole('alert')).toHaveText('This connection request has expired. Start sign-in again from the app or CLI.')
  await expect(page.getByRole('button', { name: 'Allow this connection', exact: true })).toHaveCount(0)
})
