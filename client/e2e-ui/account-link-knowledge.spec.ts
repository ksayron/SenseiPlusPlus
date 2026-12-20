import { expect, test, type Page } from '@playwright/test'
import { readFileSync } from 'node:fs'
import { toggleNightAppearance } from './helpers/account-menu'
const ru: Record<string, string> = JSON.parse(readFileSync(new URL('../src/i18n/ru.json', import.meta.url), 'utf8'))
const en: Record<string, string> = JSON.parse(readFileSync(new URL('../src/i18n/en.json', import.meta.url), 'utf8'))
const tr = (locale: string, text: string) => (locale === 'ru' ? ru[text] : en[text]) ?? text
const concept = 'bbbbbbbb-0000-4000-8000-000000000001'
const reportId = 'bbbbbbbb-0000-4000-8000-000000000002'
const requestId = 'bbbbbbbb-0000-4000-8000-000000000003'
const linkRequestId = 'bbbbbbbb-0000-4000-8000-000000000004'

async function setup(page: Page, locale: 'en' | 'ru', work = false) {
  const control = { linked: true, recent: true, approved: false, revoked: false, value: .7, reportState: 'Pending', historyOnly: false, observed: false, policy: false, offboarded: false }
  const calls: { path: string; method: string; body: unknown }[] = [], errors: string[] = []
  page.on('pageerror', e => errors.push(e.message))
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  const account = { id: work ? 'manager-owner' : 'personal-owner', email: work ? 'manager@example.test' : 'person@example.test', displayName: 'Developer', accountType: work ? 'Work' : 'Personal', organizationId: work ? 'company' : null, uiLocale: locale, answerLanguage: 'en', timeZone: 'UTC' }
  await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
  await page.route('**/api/v1/**', route => {
    const req = route.request(), path = new URL(req.url()).pathname.replace(/\/$/, ''), method = req.method()
    const body = req.postData() ? req.postDataJSON() : null; calls.push({ path, method, body })
    if (path === '/api/v1/auth/me') return route.fulfill({ json: account })
    if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'fixture-csrf' } })
    if (work && path === '/api/v1/auth/step-up') return route.fulfill({ json: { enabled: false, fresh: control.recent } })
    if (path === '/api/v1/auth/reauthentication') return control.recent ? route.fulfill({ status: 204 }) : route.fulfill({ status: 403, json: { code: 'recent_authentication_required' } })
    if (path === '/api/v1/auth/reauthenticate') { control.recent = true; return route.fulfill({ status: 204 }) }
    if (path === '/api/v1/auth/methods') return route.fulfill({ json: { hasPassword: true, profiles: [] } })
    if (path === '/api/v1/auth/connections' || path === '/api/v1/auth/providers') return route.fulfill({ json: [] })
    if (path === '/api/v1/auth/account-link') return route.fulfill({ json: { id: control.linked ? 'link-id' : null, peerName: 'Work developer', peerEmail: 'work@example.test', peerType: 'Work', version: 1, versionToken: 'djE6MQ' } })
    if (path === '/api/v1/auth/account-link/requests' && method === 'POST') return route.fulfill({ json: { id: linkRequestId, state: 'Pending', initiatorEmail: account.email, candidateEmail: null, initiatorType: account.accountType, expiresAt: '2030-12-05T15:00:00Z', versionToken: 'djE6MQ', code: 'a'.repeat(64) } })
    if (path === `/api/v1/auth/account-link/requests/${linkRequestId}`) return route.fulfill({ json: { id: linkRequestId, state: 'Claimed', initiatorEmail: account.email, candidateEmail: 'work@example.test', initiatorType: account.accountType, expiresAt: '2030-12-05T15:00:00Z', versionToken: 'djE6Mg' } })
    if (path.endsWith(`/${linkRequestId}/confirm`)) { control.linked = true; return route.fulfill({ json: {} }) }
    if (path === '/api/v1/auth/account-link/link-id' && method === 'DELETE') { control.linked = false; return route.fulfill({ status: 204 }) }
    if (path === `/api/v1/work-knowledge/requests/${requestId}`) {
      if (method === 'POST') { control.approved = body.approve; return route.fulfill({ status: 204 }) }
      return route.fulfill({ json: { id: requestId, reviewId: 'review', modelRecipient: 'Corporate model through developer VPN', state: 'Pending', expiresAt: '2030-12-05T15:00:00Z', concepts: [{ id: concept, name: 'Cancellation propagation' }] } })
    }
    if (path === '/api/v1/work-knowledge/authorizations') return route.fulfill({ json: { items: control.approved && !control.revoked ? [{ id: requestId, modelRecipient: 'Corporate model through developer VPN', expiresAt: '2030-12-05T15:00:00Z' }] : [] } })
    if (path === `/api/v1/work-knowledge/authorizations/${requestId}` && method === 'DELETE') { control.revoked = true; return route.fulfill({ status: 204 }) }
    if (path === '/api/v1/work-knowledge/values') return route.fulfill({ json: { items: [{ conceptId: concept, name: 'Cancellation propagation', value: control.observed ? null : control.value, observed: control.observed, version: 3, reportId }], source: 'WorkAgentReported' } })
    if (path === '/api/v1/work-knowledge/reports') return route.fulfill({ json: { items: control.reportState === 'Withdrawn' ? [] : [{ id: reportId, state: control.reportState, application: { estimatesWillApply: !control.historyOnly, digest: 'effect-digest' }, digest: 'fixture-digest', createdAt: '2026-12-05T10:00:00Z', appliedAt: null, report: { assessedAt: '2026-12-05T09:00:00Z', activities: [{ kind: 'ExplanationReceived', result: 'Unknown' }], model: 'Review model', assessmentPolicy: 'work-knowledge-agent-v2', concepts: [{ conceptId: concept, previousValue: .7, newValue: .55, state: 'Changed', feedback: 'Propagation is understood. Lifetime handling still needs clarification.', assistance: 'HintUsed', answerAware: false, evidence: [{ kind: 'TechnologyObserved', result: 'Observed', assistance: 'Unspecified', answerAware: false, freshCase: false }, { kind: 'UnderstandingAssessed', result: 'Partial', assistance: 'None', answerAware: false, freshCase: true }] }] } }], nextCursor: null } })
    if (path === `/api/v1/work-knowledge/reports/${reportId}/apply`) { if (!control.historyOnly) control.value = .55; control.reportState = control.historyOnly ? 'HistoryOnly' : 'Applied'; return route.fulfill({ json: { id: reportId, state: 'Applied', digest: 'fixture-digest' } }) }
    if (path === `/api/v1/work-knowledge/reports/${reportId}/deletion`) return route.fulfill({ json: { count: 2, digest: 'deletion-digest', reportIds: [reportId, 'dependent-report'] } })
    if (path === `/api/v1/work-knowledge/reports/${reportId}/withdraw`) { control.value = .7; control.reportState = 'Withdrawn'; return route.fulfill({ status: 204 }) }
    if (path === '/api/v1/profile') return route.fulfill({ json: { account: { ...account, createdAt: '2026-01-01T00:00:00Z' }, focus: { specialization: '', stack: 'C#' }, technologies: [], retainedTechnologies: [{ name: 'C#', reportIds: [reportId] }], statistics: { assessedTopics: 1, totalTopics: 1, codeChecks: 0 }, topics: [{ id: concept, key: 'fixture-cancellation', name: 'Cancellation propagation', estimate: .83, learningFamilies: 2, codeChecks: 0 }], recentChanges: [], updatedAt: '2026-12-05T10:00:00Z' } })
    if (path === '/api/v1/organizations/current') return route.fulfill({ json: { id: 'company', name: 'Engineering company', isManager: true } })
    if (path === '/api/v1/organizations/company/knowledge-transfer-policy') {
      if (method === 'PUT') control.policy = body.enabled
      return route.fulfill({ json: { enabled: control.policy, versionToken: 'djE6MQ', version: 1 } })
    }
    if (path === '/api/v1/organizations/company/employees') return route.fulfill({ json: { items: control.offboarded ? [] : [{ id: 'employee', displayName: 'Developer', email: 'employee@example.test' }], nextCursor: null } })
    if (path === '/api/v1/organizations/company/offboarded-employees') return route.fulfill({ json: { ownerIds: control.offboarded ? ['employee'] : [], employees: control.offboarded ? [{ id: 'employee', displayName: 'Developer', email: 'employee@example.test' }] : [] } })
    if (path.endsWith('/employees/employee/offboard')) { control.offboarded = true; return route.fulfill({ status: 204 }) }
    if (path === '/api/v1/organizations/company/invitations') return route.fulfill({ json: [] })
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
  return { control, calls, errors }
}

for (const locale of ['en', 'ru'] as const) {
  test(`link proof, reauthentication and independent unlink (${locale})`, async ({ page }, info) => {
    const f = await setup(page, locale); f.control.linked = false; f.control.recent = false
    await page.goto('/settings')
    await page.getByRole('button', { name: tr(locale, 'Start account link'), exact: true }).click()
    await page.getByLabel(tr(locale, 'Account password'), { exact: true }).fill('Fixture-Password1!')
    await page.getByRole('button', { name: tr(locale, 'Confirm with password'), exact: true }).click()
    await expect(page.getByLabel(tr(locale, 'Link code'), { exact: true })).toHaveValue('a'.repeat(64))
    await page.getByRole('button', { name: tr(locale, 'Refresh request'), exact: true }).click()
    await expect(page.getByText('work@example.test', { exact: false }).first()).toBeVisible()
    await page.reload()
    await expect(page.getByRole('button', { name: tr(locale, 'Confirm account link'), exact: true })).toBeVisible()
    await page.getByRole('button', { name: tr(locale, 'Confirm account link'), exact: true }).click()
    await expect(page.getByRole('status')).toContainText(tr(locale, 'Accounts linked.'))
    await page.getByRole('button', { name: tr(locale, 'Unlink accounts'), exact: true }).click()
    await expect(page.getByText(tr(locale, 'Saved Personal records remain. New transfers stop and review access is revoked.'))).toBeVisible()
    await page.screenshot({ path: info.outputPath(`link-${locale}.png`), fullPage: true })
    await page.getByRole('button', { name: tr(locale, 'Unlink accounts'), exact: true }).click()
    await expect(page.getByRole('status')).toContainText(tr(locale, 'Accounts unlinked.'))
    expect(f.calls.filter(x => x.path.endsWith(`/${linkRequestId}/confirm`))).toHaveLength(1)
    expect(f.errors).toEqual([])
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  })

  test(`current-values-only disclosure and revocation (${locale})`, async ({ page }, info) => {
    const f = await setup(page, locale)
    await page.goto(`/settings?knowledgeRequest=${requestId}`)
    await expect(page.getByText('Corporate model through developer VPN', { exact: false })).toBeVisible()
    await expect(page.getByText(tr(locale, 'The review agent requests current Work-derived values for these concepts only. Personal history, Practice estimates, answers, and interviews are excluded.'))).toBeVisible()
    await page.screenshot({ path: info.outputPath(`authorization-${locale}.png`), fullPage: true })
    await page.getByRole('button', { name: tr(locale, 'Authorize concept values'), exact: true }).click()
    await expect(page.getByRole('status')).toContainText(tr(locale, 'Review access authorized. Return to the agent.'))
    await page.getByRole('button', { name: tr(locale, 'Revoke review access'), exact: true }).click()
    await expect(page.getByText(tr(locale, 'No active review access. Start a knowledge connection from the review agent.'))).toBeVisible()
    expect(f.control.revoked).toBe(true); expect(f.errors).toEqual([])
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  })

  test(`private decrease, exact confirmation, separate practice and deletion (${locale})`, async ({ page }, info) => {
    const f = await setup(page, locale)
    await page.goto(`/profile?knowledgeReport=${reportId}`)
    await expect(page.locator('.profile-topic')).toContainText('83')
    const report = page.locator('.knowledge-report')
    await expect(report).toContainText('70'); await expect(report).toContainText('55')
    await expect(report).toContainText('Lifetime handling still needs clarification.')
    await page.screenshot({ path: info.outputPath(`knowledge-${locale}.png`), fullPage: true })
    await page.getByRole('button', { name: tr(locale, 'Confirm and save to Personal'), exact: true }).click()
    await expect(page.getByRole('status')).toContainText(tr(locale, 'Knowledge values saved to Personal.'))
    await expect(page.locator('#retained-work-knowledge > ul')).toContainText('55')
    await expect(page.locator('.profile-topic')).toContainText('83')
    const apply = f.calls.find(x => x.path.endsWith('/apply'))!; expect(apply.body).toEqual({ digest: 'fixture-digest', applicationDigest: 'effect-digest' })
    await toggleNightAppearance(page)
    await page.screenshot({ path: info.outputPath(`knowledge-light-${locale}.png`), fullPage: true })
    f.control.recent = false
    await page.getByRole('button', { name: tr(locale, 'Delete this assessment'), exact: true }).click()
    await expect(page.locator('.link-confirmation')).toContainText('2')
    await page.getByRole('button', { name: tr(locale, 'Delete assessment'), exact: true }).click()
    const confirmation = page.getByRole('alertdialog')
    await confirmation.locator('input[type=password]').fill('fixture-password')
    await confirmation.locator('button[type=submit]').click()
    await expect(confirmation).toBeHidden()
    await expect(page.getByRole('status')).toContainText(tr(locale, 'Knowledge assessment deleted.'))
    await expect(page.locator('#retained-work-knowledge > ul')).toContainText('70')
    await expect(page.locator('.profile-topic')).toContainText('83')
    expect(f.errors).toEqual([]); expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  })

  test(`standing company policy and permanent offboarding (${locale})`, async ({ page }, info) => {
    const f = await setup(page, locale, true)
    await page.goto('/settings')
    await page.getByRole('link', { name: tr(locale, 'Policies'), exact: true }).click()
    await page.getByRole('button', { name: tr(locale, 'Enable knowledge transfer'), exact: true }).click()
    await expect(page.getByText(tr(locale, 'Knowledge transfer is enabled.'))).toBeVisible()
    await page.getByRole('link', { name: tr(locale, 'People'), exact: true }).click()
    await page.getByRole('button', { name: tr(locale, 'Permanently offboard employee') + ': Developer', exact: true }).click()
    await expect(page.getByText(tr(locale, 'This ends Work access and the Personal link. Saved Personal records remain. This action cannot be undone.'))).toBeVisible()
    await page.getByRole('dialog', {name:tr(locale,'Permanently offboard this Work account?')}).getByRole('button', { name: tr(locale, 'Permanently offboard employee'), exact: true }).click()
    await expect(page.locator('[data-tone=success]').filter({hasText:tr(locale,'Work account permanently offboarded.')})).toBeVisible()
    await expect(page.getByRole('button', { name: tr(locale, 'Permanently offboard employee') + ': Developer', exact: true })).toHaveCount(0)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: info.outputPath(`departed-employee-${locale}.png`), fullPage: true, animations: 'disabled' })
    expect(f.control.offboarded).toBe(true); expect(f.errors).toEqual([])
    expect(f.calls.some(x => x.path.startsWith('/api/v1/work-knowledge'))).toBe(false)
  })
}

for (const locale of ['en', 'ru'] as const) {
  test(`prepared Personal report saves history after departure without replacing newer estimates (${locale})`, async ({ page }, info) => {
    const f = await setup(page, locale); f.control.historyOnly = true; f.control.linked = false; f.control.value = .8
    await page.goto(`/profile?knowledgeReport=${reportId}`)
    await expect(page.getByText(tr(locale, 'Current estimates have changed. This saves the report to history without changing current estimates.'))).toBeVisible()
    await expect(page.locator('.knowledge-report')).toContainText(tr(locale, 'Observation recorded'))
    await expect(page.locator('.knowledge-report')).toContainText(tr(locale, 'Explanation received'))
    await page.screenshot({ path: info.outputPath(`history-only-preview-${locale}.png`), fullPage: true, animations: 'disabled' })
    await page.getByRole('button', { name: tr(locale, 'Confirm and save to Personal'), exact: true }).click()
    await expect(page.getByRole('status')).toContainText(tr(locale, 'Report saved to history. Current estimates are unchanged.'))
    await expect(page.locator('.knowledge-report')).toContainText(tr(locale, 'Saved as history; estimates unchanged'))
    expect(f.control.value).toBe(.8)
    const call = f.calls.find(x => x.path.endsWith('/apply'))!
    expect(call.body).toEqual({ digest: 'fixture-digest', applicationDigest: 'effect-digest' })
    await page.screenshot({ path: info.outputPath(`history-only-saved-${locale}.png`), fullPage: true, animations: 'disabled' })
    expect(f.errors).toEqual([]); expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  })
  test(`observed technology stays unassessed and can supply suggestions (${locale})`, async ({ page }, info) => {
    const f = await setup(page, locale); f.control.observed = true; f.control.reportState = 'Applied'
    await page.goto('/profile')
    await expect(page.getByText(tr(locale, 'Observed in Work; not assessed'))).toBeVisible()
    await expect(page.getByRole('heading', { name: tr(locale, 'Practice from Work results') })).toBeVisible()
    await page.screenshot({ path: info.outputPath(`observation-${locale}.png`), fullPage: true, animations: 'disabled' })
    expect(f.errors).toEqual([]); expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  })
}
