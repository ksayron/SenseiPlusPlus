import { readFileSync } from 'node:fs'
const ru: Record<string, string> = JSON.parse(readFileSync(new URL('../src/i18n/ru.json', import.meta.url), 'utf8'))
import { expect, test, type Page } from '@playwright/test'
import { selectInterfaceLanguage, toggleNightAppearance } from './helpers/account-menu'

async function setup(page: Page, locale: 'en' | 'ru') {
  const control = { type: 'Work', fail: false, empty: false, offline: false, displayName: 'Work developer', hasAgent: false, revoked: false, confirmed: false }
  const requests: string[] = []
  const errors: string[] = []
  page.on('pageerror', error => errors.push(error.message))
  const reading = { lastOpenedAt: null as string | null, isRead: false, isBookmarked: false, blockIndex: 0, version: 0 }
  const concept = { id: 'c1', name: 'Cancellation', key: 'fixture', description: 'Passing cancellation to an operation.' }
  const material = { id: 'material-1', title: 'Cancellation in practice', summary: 'Passing cancellation to an operation.', locale, concepts: [concept], reading }
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
  await page.route('**/api/v1/**', async route => {
    const request = route.request(); const path = new URL(request.url()).pathname.replace(/\/$/, '')
    requests.push(path)
    const account = { id: control.type === 'Work' ? 'work-owner' : 'personal-owner', displayName: control.type === 'Work' ? control.displayName : 'Personal developer', email: 'developer@example.test', uiLocale: locale, answerLanguage: 'en', timeZone: 'UTC', accountType: control.type, organizationId: control.type === 'Work' ? 'company-1' : null }
    if (path === '/api/v1/auth/step-up') return route.fulfill({ json: { enabled: false, fresh: false } })
    if (path === '/api/v1/auth/me') return control.offline ? route.abort('internetdisconnected') : route.fulfill({ json: account })
    if (path === '/api/v1/interviews/access') return route.fulfill({ json: { canConduct: false } })
    if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'csrf' } })
    if (path === '/api/v1/auth/connections') return route.fulfill({ json: control.hasAgent ? [{ id: 'work-agent', createdAt: new Date().toISOString(), expiresAt: new Date(Date.now() + 86400000).toISOString(), revoked: control.revoked }] : [] })
    if (path === '/api/v1/auth/reauthentication') return route.fulfill({ status: control.confirmed ? 204 : 403 })
    if (path === '/api/v1/auth/methods') return route.fulfill({ json: { hasPassword: true, profiles: [] } })
    if (path === '/api/v1/auth/reauthenticate') { control.confirmed = true; return route.fulfill({ status: 204 }) }
    if (path === '/api/v1/auth/connections/work-agent/revoke') {
      expect(control.confirmed).toBe(true)
      expect(request.headers()['x-csrf-token']).toBe('csrf')
      control.revoked = true; return route.fulfill({ status: 204 })
    }
    if (path === '/api/v1/learning/reading-catalogue') return route.fulfill({ json: { topics: [], materials: [material] } })
    if (path === '/api/v1/learning/retired-concepts') return route.fulfill({ json: { conceptIds: [] } })
    if (path === '/api/v1/learning/reading-materials') return route.fulfill({ json: [material] })
    if (path === '/api/v1/learning/reading-materials/material-1') return route.fulfill({ json: { material, blocks: [{ kind: 'heading', text: material.title }, { kind: 'paragraph', text: material.summary }] } })
    if (path === '/api/v1/learning/material-views') { reading.version++; return route.fulfill({ json: {} }) }
    if (path.endsWith('/material-1/state')) {
      const body = request.postDataJSON(); if (body.action === 'bookmark') reading.isBookmarked = body.value
      if (body.action === 'read') reading.isRead = body.value
      reading.version++; return route.fulfill({ json: reading })
    }
    if (path === '/api/v1/organizations/current') return control.fail ? route.fulfill({ status: 503, json: { title: 'Unavailable' } }) : route.fulfill({ json: { id: 'company-1', name: 'Example Engineering Company', isManager: true } })
    if (path === '/api/v1/organizations/company-1/projects') return route.fulfill({ json: { items: control.empty ? [] : [
      { id: 'project-1', name: 'Purchasing platform', summary: 'Supplier quotations, purchase requests and contract approvals.', role: 'Lead' },
      { id: 'project-2', name: 'Developer tools', summary: 'Repository integrations and review preparation.', role: 'Developer' },
      { id: 'project-3', name: 'Shared services', summary: 'Read-only project summaries.', role: 'Observer' },
    ], nextCursor: null } })
    if (path === '/api/v1/identity/users/work-owner') {
      if (request.method() === 'PUT') control.displayName = request.postDataJSON().displayName
      return route.fulfill({ json: { ...account, versionToken: 'djE6MQ' } })
    }
    if (path.endsWith('/gitlab/connection')) return route.fulfill({ json: { state: 'Disconnected', configured: false, username: '', lastError: '' } })
    if (path.endsWith('/gitlab/configuration')) return route.fulfill({ json: { enabled: false, clientId: '', hasSecret: false, versionToken: 'djE6MQ', callbackUrl: null } })
    if (path.endsWith('/gitlab/pending')) return route.fulfill({ json: [] })
    if (path === '/api/v1/profile') return route.fulfill({ json: { account, focus: { specialization: '', stack: '' }, statistics: { assessedTopics: 0, totalTopics: 0, codeChecks: 0 }, topics: [], recentChanges: [] } })
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
  return { control, requests, errors }
}

for (const locale of ['en', 'ru'] as const) {
  test(`Work agent can be revoked after account confirmation (${locale})`, async ({ page }, info) => {
    const f = await setup(page, locale); f.control.hasAgent = true
    const text = (key: string) => locale === 'ru' ? ru[key] ?? key : key
    await page.goto('/settings')
    await expect(page.getByRole('heading', { name: text('Work agent connections'), exact: true })).toBeVisible()
    await page.getByRole('button', { name: text('Revoke connection'), exact: true }).click()
    await expect(page.getByRole('heading', { name: text('Confirm your account'), exact: true })).toBeVisible()
    await page.getByLabel(text('Account password'), { exact: true }).fill('fixture password')
    await page.getByRole('button', { name: text('Confirm with password'), exact: true }).click()
    await expect(page.getByText(text('Revoked'), { exact: true })).toBeVisible()
    await expect(page.getByRole('button', { name: text('Revoke connection'), exact: true })).toHaveCount(0)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    expect(f.errors).toEqual([])
    await page.screenshot({ path: `.tmp/issue63-work-consent/${info.project.name}-revoke-${locale}.png`, fullPage: true })
  })
  test(`work account has only knowledge, work and settings (${locale})`, async ({ page }, testInfo) => {
    const fixture = await setup(page, locale)
    await page.goto('/')
    await expect(page).toHaveURL(/\/learn$/)
    await expect(page.getByRole('heading', { name: locale === 'ru' ? ru['Learning materials'] : 'Learning materials', exact: true })).toBeVisible()
    for (const route of ['/practice', '/interviews', '/learn/roadmaps/old', '/agent/authorize?request=old']) {
      await page.goto(route); await expect(page).toHaveURL(/\/learn$/)
    }
    await page.goto('/learn/materials/material-1')
    await expect(page.getByRole('heading', { name: 'Cancellation in practice', exact: true })).toBeVisible()
    await page.getByRole('button', { name: locale === 'ru' ? ru['Add bookmark'] : 'Add bookmark', exact: true }).click()
    await expect(page.getByRole('button', { name: locale === 'ru' ? ru['Remove bookmark'] : 'Remove bookmark', exact: true })).toHaveAttribute('aria-pressed', 'true')
    await expect(page.locator('.material-concepts a')).toHaveCount(0)
    await page.goto('/work')
    await expect(page.locator('.v2-location').getByRole('link', { name: 'Example Engineering Company' })).toBeVisible()
    await expect(page.locator('.v2-project-rows > li')).toHaveCount(3)
    for (const [project, role] of [['Purchasing platform',locale === 'ru' ? 'Лид проекта':'Project lead'],['Developer tools',locale === 'ru' ? 'Разработчик':'Developer'],['Shared services',locale === 'ru' ? 'Наблюдатель':'Observer']]) {
      await expect(page.locator('.v2-project-rows > li').filter({has: page.getByRole('link',{name:project,exact:true})}).locator('.v2-role-badges')).toHaveText(role)
    }
    await expect(page.locator('.main-nav a[href="/practice"], .main-nav a[href="/interviews"], .main-nav a[href="/profile"]')).toHaveCount(0)
    await page.screenshot({ path: testInfo.outputPath(`work-${locale}.png`), fullPage: true })
    await toggleNightAppearance(page)
    await page.screenshot({ path: testInfo.outputPath(`work-light-${locale}.png`), fullPage: true })
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.goto('/settings')
    await expect(page.getByRole('heading', { name: locale === 'ru' ? 'Рабочий аккаунт' : 'Work account', exact: true })).toBeVisible()
    await expect(page.locator('.offline-page')).toHaveCount(0)
    await expect(page.getByRole('textbox', { name: locale === 'ru' ? ru['Display name'] : 'Display name' })).toHaveCount(0)
    await expect(page.locator('a[href="/profile"]').last()).toBeVisible()
    await page.screenshot({ path: testInfo.outputPath(`work-settings-${locale}.png`), fullPage: true })
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    expect(fixture.requests).not.toContain('/api/v1/profile')
    expect(fixture.requests).not.toContain('/api/v1/learning/topics')
    expect(fixture.requests.some(path => /\/(sessions|code-checks|knowledge-changes|sync)(\/|$)/.test(path))).toBe(false)
    expect(fixture.errors).toEqual([])
  })
}

test('work projects recover from errors and render a factual empty state', async ({ page }) => {
  const fixture = await setup(page, 'en'); fixture.control.fail = true
  await page.goto('/work'); await expect(page.getByRole('alert')).toHaveText('Could not load company projects.')
  fixture.control.fail = false; fixture.control.empty = true
  await page.getByRole('button', { name: 'Try again' }).click(); await expect(page.getByText('No projects assigned.', { exact: true })).toBeVisible()
  await selectInterfaceLanguage(page, 'ru'); await expect(page.getByText('Нет назначенных проектов.', { exact: true })).toBeVisible()
})

test('switching to work preserves personal pending records and cannot unlock them as a work session', async ({ page }) => {
  const fixture = await setup(page, 'en'); fixture.control.type = 'Personal'
  await page.goto('/learn')
  await page.evaluate(async () => {
    await new Promise<void>((resolve, reject) => {
      const request = indexedDB.open('sensei-offline', 2)
      request.onupgradeneeded = () => { if (!request.result.objectStoreNames.contains('workspaces')) request.result.createObjectStore('workspaces', { keyPath: 'owner' }) }
      request.onerror = () => reject(request.error)
      request.onsuccess = () => {
        const tx = request.result.transaction('workspaces', 'readwrite')
        tx.objectStore('workspaces').put({ owner: 'personal-owner', enabled: true, activePack: '', account: { id: 'personal-owner', displayName: 'Personal developer', accountType: 'Personal' }, operations: [{ id: 'pending-private-answer', payload: { answer: 'Private draft' } }], packs: [] })
        tx.oncomplete = () => { request.result.close(); localStorage.setItem('sensei-offline-owner', 'personal-owner'); resolve() }
      }
    })
  })
  fixture.control.type = 'Work'; await page.evaluate(() => window.dispatchEvent(new Event('focus')))
  await page.goto('/work'); await expect(page.locator('.v2-project-rows > li')).toHaveCount(3)
  expect(await page.evaluate(() => localStorage.getItem('sensei-offline-owner'))).toBeNull()
  const pending = () => page.evaluate(async () => new Promise<string>((resolve, reject) => {
    const request = indexedDB.open('sensei-offline', 2)
    request.onerror = () => reject(request.error)
    request.onsuccess = () => { const value = request.result.transaction('workspaces').objectStore('workspaces').get('personal-owner'); value.onsuccess = () => { resolve(value.result.operations[0].payload.answer); request.result.close() } }
  }))
  expect(await pending()).toBe('Private draft')
  fixture.control.offline = true; await page.reload()
  await expect(page.getByRole('heading', { name: 'Could not connect', exact: true })).toBeVisible()
  await expect(page.locator('.work-page')).toHaveCount(0); expect(await pending()).toBe('Private draft')
  fixture.control.offline = false; fixture.control.type = 'Personal'; await page.goto('/learn')
  await expect(page.locator('.main-nav a[href="/practice"]')).toHaveCount(1); expect(await pending()).toBe('Private draft')
})

for (const locale of ['en', 'ru'] as const) {
  test('Personal invitation inbox entry and retry in ' + locale, async ({ page }) => {
    const label = (key: string) => locale === 'ru' ? ru[key] ?? key : key
    const f = await setup(page, locale); f.control.type = 'Personal'
    let finish!: () => void
    const gate = new Promise<void>(resolve => { finish = resolve })
    let mode = 'fail'
    await page.route('**/api/v1/auth/company/invitations', async route => {
      await gate
      return mode === 'fail' ? route.fulfill({ status: 503, json: {} }) : route.fulfill({ json: mode === 'populated' ? [{ id: 'inv-1', company: 'Smart Labs', state: 'Pending', localActivationUrl: '/company/activate/inv-1' }] : [] })
    })
    await page.goto('/')
    await page.locator('.account-menu-trigger').click()
    const link = page.locator('.account-menu-popup').getByRole('link', { name: label('Company invitations') })
    await expect(link.locator('svg.lucide-mail')).toHaveCount(1)
    await link.click()
    await expect(page).toHaveURL(/\/company\/invitations$/)
    await expect(page.locator('.app-shell')).toBeVisible()
    await expect(page.getByRole('heading', { name: label('Company invitations'), level: 1 })).toBeVisible()
    const loader = page.locator('[data-slot="loading-state"]').filter({ hasText: label('Loading company invitations:') })
    await expect(loader).toBeVisible()
    await expect(loader.locator('[data-slot="skeleton"]')).not.toHaveCount(0)
    await expect(loader.locator('[data-slot="spinner"]')).toBeVisible()
    await expect(loader.locator('.sr-only')).toHaveText(label('Loading company invitations:'))
    await expect(loader.locator('.sr-only')).toHaveCSS('width', '1px')
    finish()
    await expect(page.getByRole('alert').filter({ hasText: label('Could not load company invitations.') })).toBeVisible()
    mode = 'empty'
    await page.getByRole('button', { name: label('Try again'), exact: true }).click()
    await expect(page.getByText(label('No pending invitations.'), { exact: true })).toBeVisible()
    await expect(page.getByRole('button', { name: label('Verify company email') })).toBeVisible()
    mode = 'populated'; await page.reload()
    await expect(page.getByRole('heading', { name: 'Smart Labs' })).toBeVisible()
    await expect(page.getByRole('link', { name: label('Open local activation link') })).toHaveAttribute('href', '/company/activate/inv-1')
    await page.getByRole('link', { name: label('Back to Home') }).click()
    await expect(page).toHaveURL(/\/$/)
    expect(f.errors).toEqual([])
  })
}

for (const manager of [true, false]) {
  test('Work invitation inbox is hidden for ' + (manager ? 'manager' : 'employee'), async ({ page }) => {
    const f = await setup(page, 'en')
    await page.route('**/api/v1/organizations/current', route => route.fulfill({ json: { id: 'company-1', name: 'Smart Labs', isManager: manager } }))
    await page.route('**/api/v1/organizations/company-1/employees?*', route => route.fulfill({json:{items:[],nextCursor:null}}))
    await page.route('**/api/v1/organizations/company-1/invitations', route => route.fulfill({ json: [{ id: 'i1', displayName: 'Incoming teammate', email: 'teammate@example.test', state: 'Pending' }] }))
    await page.goto('/company/invitations')
    await expect(page).toHaveURL(/\/work$/)
    await expect(page.locator('.v2-location').getByRole('link', { name: 'Smart Labs' })).toBeVisible()
    await expect(page.locator('a[href="/company/invitations"]')).toHaveCount(0)
    await page.locator('.account-menu-trigger').click()
    await expect(page.locator('.account-menu-popup')).toBeVisible()
    await expect(page.locator('a[href="/company/invitations"]')).toHaveCount(0)
    await page.keyboard.press('Escape')
    const people = page.getByRole('link', { name: 'People', exact: true })
    if (manager) {
      await people.click()
      await page.getByRole('link',{name:'Manage people'}).click()
      await expect(page).toHaveURL(/settings\?section=people/)
      await page.getByRole('tab',{name:/Invitations/}).click()
      await expect(page.getByText('Incoming teammate', { exact: true })).toBeVisible()
      await expect(page.getByRole('button', { name: 'Reissue activation link' })).toBeVisible()
      await expect(page.getByRole('button', { name: 'Add employee' })).toBeVisible()
    } else await expect(people).toHaveCount(0)
    expect(f.requests).not.toContain('/api/v1/auth/company/invitations')
    expect(f.errors).toEqual([])
  })
}

test('Personal Home counts every active topic but the library does not repage that list', async ({ page }) => {
  const fixture = await setup(page, 'en')
  fixture.control.type = 'Personal'
  const cursors: (string | null)[] = []
  await page.route('**/api/v1/learning/topics?*', route => {
    const cursor = new URL(route.request().url()).searchParams.get('cursor')
    cursors.push(cursor)
    const topic = (name: string, isActive: boolean) => ({ concept: { id: name, name, isActive, description: name } })
    return route.fulfill({ json: cursor === 'next'
      ? { items: [topic('Cancellation', true), topic('Tasks', true)], nextCursor: null }
      : { items: [topic('Retired', false)], nextCursor: 'next' } })
  })
  await page.goto('/')
  await expect(page.locator('.professional-focus h2')).toContainText('Cancellation')
  await expect(page.locator('.professional-metric strong').first()).toHaveText('2')
  const callsAtHome = cursors.length
  expect(cursors.slice(-2)).toEqual([null, 'next'])
  await page.locator('.professional-library-link').click()
  await expect(page.locator('.material-filters')).toBeVisible()
  await page.getByRole('searchbox').fill('Cancellation')
  await expect(page.locator('.material-card')).toHaveCount(1)
  expect(cursors).toHaveLength(callsAtHome)
  expect(fixture.errors).toEqual([])
})
