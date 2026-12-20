import { readFileSync } from 'node:fs'
import { expect, test, type Page } from '@playwright/test'
const translations: Record<string, string> = JSON.parse(readFileSync(new URL('../src/i18n/ru.json', import.meta.url), 'utf8'))

async function setup(page: Page, locale = 'en') {
  const control = { role: 'Lead', version: 1, conflict: false, writes: 0, failed: false }
  const text = (key: string) => locale === 'ru' ? translations[key] ?? key : key
  const settings = { instruction: 'Review public methods for null handling.', guidelines: 'Use explicit nullable annotations.', useCodeStyleFile: false, allowRepositoryContext: false, wikiLinks: [] as { title: string; url: string }[] }
  let rules = { schemaVersion: 1, organizationId: 'company', projectId: 'product', revision: 1, settings, createdBy: 'lead', createdAt: '2026-12-05T08:00:00Z' }
  const history = [rules]
  const errors: string[] = []; page.on('pageerror', error => errors.push(error.message))
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
  await page.route('**/api/v1/**', async route => {
    const request = route.request(), path = new URL(request.url()).pathname.replace(/\/$/, '')
    const envelope = (items: unknown[]) => route.fulfill({ json: { items, nextCursor: null } })
    if (path.endsWith('/auth/me')) return route.fulfill({ json: { id: 'lead', displayName: 'Alex Morgan', email: 'lead@example.test', accountType: 'Work', organizationId: 'company', uiLocale: locale, answerLanguage: 'en', timeZone: 'UTC' } })
    if (path.endsWith('/auth/csrf')) return route.fulfill({ json: { token: 'csrf' } })
    if (path.endsWith('/organizations/current')) return route.fulfill({ json: { id: 'company', name: 'Example Engineering', isManager: false, versionToken: 'company-1' } })
    const project = { id: 'product', name: 'Purchasing platform', summary: 'Supplier quotations and approvals.', role: control.role, versionToken: `v-${control.version}` }
    if (path.endsWith('/projects')) return envelope([project])
    if (path.endsWith('/projects/product')) return route.fulfill({ json: project })
    if (path.endsWith('/review-rules/history')) return envelope(history)
    if (path.endsWith('/review-rules')) {
      if (control.failed) return route.fulfill({ status: 403, json: { title: 'Access denied' } })
      if (request.method() === 'PUT') {
        control.writes++
        if (control.conflict) {
          control.conflict = false; control.version++
          rules = { ...rules, revision: rules.revision + 1, settings: { ...rules.settings, instruction: 'Rules saved by another lead.' } }; history.push(rules)
          return route.fulfill({ status: 412, json: { title: 'Precondition failed' } })
        }
        expect(request.headers()['if-match']).toBe(`"v-${control.version}"`)
        control.version++; rules = { ...rules, revision: rules.revision + 1, settings: request.postDataJSON() }; history.push(rules)
      }
      return route.fulfill({ json: { rules, versionToken: `v-${control.version}` } })
    }
    return envelope([])
  })
  await page.goto('/settings?project=product&section=reviews')
  const region = page.getByRole('region', { name: text('Project review rules'), exact: true })
  await expect(region.getByRole('textbox', { name: text('Review instruction'), exact: true })).toBeVisible()
  return { control, region, text, errors }
}

for (const locale of ['en', 'ru']) test(`lead edits versioned rules and downloads the demo contract (${locale})`, async ({ page }, testInfo) => {
  const { control, region, text, errors } = await setup(page, locale)
  await region.getByRole('textbox', { name: text('Review instruction'), exact: true }).fill('Review changed public APIs and their callers.')
  await region.getByLabel(text('Use root CODESTYLE.md from HEAD'), { exact: true }).check()
  await region.getByLabel(text('Allow additional repository reading'), { exact: true }).check()
  await region.getByLabel(text('Verified reviews'), { exact: true }).check()
  await region.getByLabel('Teams', { exact: true }).check()
  await region.getByLabel('https://app.slack.com', { exact: true }).check()
  await region.getByRole('button', { name: text('Add wiki reference'), exact: true }).click()
  await region.getByLabel(text('Reference title'), { exact: true }).fill('Architecture')
  await region.getByLabel(text('Article HTTPS URL'), { exact: true }).fill('https://wiki.example.invalid/design')
  await region.getByRole('button', { name: text('Save review rules'), exact: true }).click()
  await expect(page.locator('.v2-org-toast[data-tone=success]').getByText(text('Review rules saved on the server.'), { exact: true })).toBeVisible()
  await expect(region.getByRole('button', { name: text('Save review rules'), exact: true })).toBeEnabled()
  expect(control.writes).toBe(1)
  const downloadPromise = page.waitForEvent('download')
  await region.getByRole('button', { name: text('Download rules for local demo'), exact: true }).click()
  const download = await downloadPromise; const json = JSON.parse(readFileSync((await download.path())!, 'utf8'))
  expect(json.revision).toBe(2); expect(json.settings.allowRepositoryContext).toBe(true)
  expect(json.settings.verification).toEqual({version:1,exceptions:['Teams','https://app.slack.com']})
  expect(json.settings.wikiLinks).toEqual([{ title: 'Architecture', url: 'https://wiki.example.invalid/design' }])
  await region.getByText(text('Rules version history'), { exact: true }).click()
  await expect(region.locator('.rules-history > details')).toHaveCount(2)
  await expect(page.getByRole('heading', { name: text('Project review rules'), exact: true })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await region.screenshot({ path: testInfo.outputPath(`review-rules-${locale}.png`) })
  expect(errors).toEqual([])
})

test('conflicting save preserves the draft and requires explicit discard before using current rules', async ({ page }) => {
  const { control, region } = await setup(page)
  control.conflict = true
  await region.getByRole('textbox', { name: 'Review instruction', exact: true }).fill('Unsaved local rule draft.')
  await region.getByRole('button', { name: 'Save review rules', exact: true }).click()
  await expect(region.getByRole('alert')).toContainText('The draft is retained.')
  await expect(region.getByRole('textbox', { name: 'Review instruction', exact: true })).toHaveValue('Unsaved local rule draft.')
  await expect(region.getByRole('button', { name: 'Save review rules', exact: true })).toBeDisabled()
  await region.getByText('Compare current rules', { exact: true }).click()
  await expect(region.locator('.rules-conflict').getByText('Rules saved by another lead.', { exact: true })).toBeVisible()
  expect(control.writes).toBe(1)
  await region.getByRole('button', { name: 'Discard draft and load current rules', exact: true }).click()
  await expect(region.getByRole('textbox', { name: 'Review instruction', exact: true })).toHaveValue('Rules saved by another lead.')
  await expect(region.getByRole('button', { name: 'Save review rules', exact: true })).toBeEnabled()
})

test('revalidation removes privileged drafts and history after demotion and clears rules on failed reads', async ({ page }) => {
  const { control, region } = await setup(page)
  await region.getByRole('textbox', { name: 'Review instruction', exact: true }).fill('Private unsaved draft.')
  control.role = 'Developer'
  await page.evaluate(() => window.dispatchEvent(new Event('focus')))
  await expect(region.getByRole('button', { name: 'Save review rules', exact: true })).toHaveCount(0)
  await expect(region.locator('textarea')).toHaveCount(0)
  await expect(region.getByText('Rules version history', { exact: true })).toHaveCount(0)
  await expect(region.getByText('Review public methods for null handling.', { exact: true })).toBeVisible()
  control.failed = true
  await page.evaluate(() => window.dispatchEvent(new Event('focus')))
  await expect(region.getByRole('alert')).toContainText('Could not load review rules.')
  await expect(region.getByText('Review public methods for null handling.', { exact: true })).toHaveCount(0)
  expect(control.writes).toBe(0)
})
