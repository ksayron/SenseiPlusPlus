import { test, expect, devices, type BrowserContext, type Page } from '@playwright/test'
import type { Workspace, PackContent } from '../src/offline/types'
const origin = 'http://127.0.0.1:4173'

async function register(context: BrowserContext) {
  const token = (await (await context.request.get(origin + '/api/v1/auth/csrf')).json()).token
  const response = await context.request.post(origin + '/api/v1/auth/register', { headers: { 'X-CSRF-Token': token }, data: { email: `offline-${crypto.randomUUID()}@example.test`, password: 'Offline-Test-Password1!', displayName: 'Offline learner', uiLocale: 'en', answerLanguage: 'en', timeZone: 'UTC' } })
  expect(response.ok(), await response.text()).toBeTruthy()
  return await response.json() as { id: string; email: string }
}
async function saved(page: Page): Promise<Workspace> {
  return await page.evaluate(() => new Promise<Workspace>((resolve, reject) => {
    const request = indexedDB.open('sensei-offline')
    request.onsuccess = () => { const db = request.result; const get = db.transaction('workspaces', 'readonly').objectStore('workspaces').get(localStorage.getItem('sensei-offline-owner')); get.onsuccess = () => { resolve(get.result); db.close() }; get.onerror = () => reject(get.error) }
    request.onerror = () => reject(request.error)
  }))
}
async function enable(page: Page) {
  await page.goto('/learn/offline')
  await page.getByRole('button', { name: 'Enable and download', exact: true }).click()
  await expect(page.getByText('Ready for offline use', { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Update downloaded library', exact: true })).toBeEnabled()
}
async function start(page: Page, type: string, concept?: string) {
  await page.goto(`/learn/session-setup${concept ? '?conceptId=' + concept : ''}`)
  await page.getByRole('checkbox', { name: type, exact: true }).check()
  await page.getByRole('button', { name: /^Start \d+ exercises$/ }).click()
  await expect(page).toHaveURL(/\/learn\/sessions\//)
}

test('download, hard browser restart, offline learning and exactly-once reconciliation', async ({ playwright }, info) => {
  const profile = info.outputPath('persistent-profile')
  const options = { ...(info.project.name === 'narrow' ? devices['Pixel 7'] : devices['Desktop Chrome']), channel: process.env.PLAYWRIGHT_CHANNEL }
  let context = await playwright.chromium.launchPersistentContext(profile, options)
  let page = await context.newPage()
  const account = await register(context)
  await enable(page)
  let state = await saved(page)
  const pack = JSON.parse(state.packs[0].content) as PackContent
  const concept = pack.topics.find(x => x.concept.key === 'value-reference-fixture')!.concept.id
  const material = pack.topics.find(x => x.concept.id === concept)!.materialVersions[0]
  await context.close()
  context = await playwright.chromium.launchPersistentContext(profile, options)
  await context.setOffline(true)
  page = await context.newPage()
  await page.goto(origin + '/learn/offline')
  await expect(page.getByRole('heading', { name: 'Your learning priorities' })).toBeVisible()
  const preference = page.locator('.offline-preference').filter({ has: page.getByRole('link', { name: 'Value and reference semantics', exact: true }) })
  await preference.getByRole('checkbox', { name: 'Interested' }).check()
  await preference.getByRole('combobox').selectOption('Unfamiliar')
  await page.goto(origin + `/learn/topics/${concept}?section=material`)
  await expect(page.getByText('Assigning a struct copies its value.', { exact: false })).toBeVisible()
  expect(material).toBeTruthy()
  await start(page, 'Prediction', concept)
  const sessionPath = new URL(page.url()).pathname
  await page.getByRole('button', { name: 'Hint', exact: true }).click()
  await page.getByRole('button', { name: 'Close assistance', exact: true }).click()
  await page.locator('fieldset input').first().check()
  await page.getByRole('textbox').fill('Reasoning saved without a network or backend.')
  await expect(page.getByText('Saved on this device · waiting for server confirmation', { exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Submit answer', exact: true }).click()
  await expect(page.getByRole('region', { name: 'Saved feedback' })).toContainText('Reasoning saved without a network or backend.')
  while (await page.getByRole('button', { name: 'Continue', exact: true }).isVisible()) {
    await page.getByRole('button', { name: 'Continue', exact: true }).click()
    if (await page.getByRole('button', { name: 'Skip', exact: true }).isVisible()) await page.getByRole('button', { name: 'Skip', exact: true }).click()
  }
  await start(page, 'Flashcard', concept)
  await page.getByRole('button', { name: 'Reveal answer', exact: true }).click()
  await page.getByRole('button', { name: 'Recalled', exact: true }).click()
  await expect(page.getByRole('region', { name: 'Saved feedback' })).toContainText('Self-review saved')
  await page.goto(origin + '/learn')
  await page.getByLabel('What would you like to work on?').fill('Keep offline learning')
  await page.getByLabel('Goal target').selectOption(`topic:${concept}`)
  await page.getByRole('button', { name: 'Add goal', exact: true }).click()
  await expect(page.getByText('Keep offline learning', { exact: true })).toBeVisible()
  const roadmap = pack.roadmaps[0]
  await page.goto(origin + `/learn/roadmaps/${roadmap.roadmap.id}`)
  await page.getByRole('button', { name: 'Follow this roadmap', exact: true }).click()
  await page.getByRole('button', { name: 'Mark visited', exact: true }).first().click()
  await page.screenshot({ path: info.outputPath('offline-roadmap.png'), fullPage: true })
  const pendingBeforeRestart = (await saved(page)).operations.length
  expect(pendingBeforeRestart).toBeGreaterThan(8)
  await context.close()
  context = await playwright.chromium.launchPersistentContext(profile, options)
  await context.setOffline(true); page = await context.newPage()
  await page.goto(origin + sessionPath)
  await page.locator('.summary-item summary').first().click()
  await expect(page.getByText('Reasoning saved without a network or backend.', { exact: false }).first()).toBeVisible()
  state = await saved(page); expect(state.operations.length).toBe(pendingBeforeRestart)
  await context.setOffline(false)
  await page.goto(origin + '/learn/offline')
  await page.getByRole('button', { name: 'Sign in to sync', exact: true }).click()
  await page.getByLabel('Email', { exact: true }).fill(account.email)
  await page.getByLabel('Password', { exact: true }).fill('Offline-Test-Password1!')
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Your learning priorities' })).toBeVisible()
  await page.getByRole('button', { name: 'Sync now', exact: true }).click()
  await expect.poll(async () => (await saved(page)).operations.length).toBe(0)
  await page.getByRole('button', { name: 'Sync now', exact: true }).click()
  await expect(page.getByText('Confirmed by server', { exact: false })).toBeVisible()
  const canonical = (await saved(page)).server
  expect(canonical.sessions.flatMap(s => s.items.flatMap(i => i.feedback))).toHaveLength(2)
  expect(canonical.sessions.flatMap(s => s.items.flatMap(i => i.feedback)).find(x => x.note.startsWith('Reasoning'))?.assisted).toBe(true)
  expect(canonical.preferences.find(x => x.conceptId === concept)?.selfAssessment).toBe('Unfamiliar')
  expect(canonical.goals.some(x => x.intention === 'Keep offline learning')).toBe(true)
  expect(canonical.roadmaps.find(x => x.roadmap.id === roadmap.roadmap.id)?.stages[0].traversal).toBe('Visited')
  await page.screenshot({ path: info.outputPath('synchronized-library.png'), fullPage: true })
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await context.close()
})

test('interrupted update and failed IndexedDB transaction retain the previous pack and pending input', async ({ page, context }) => {
  await register(context); await enable(page)
  await context.setOffline(true)
  await page.locator('.offline-preference input[type=checkbox]').first().check()
  const before = await saved(page)
  await context.setOffline(false)
  await page.route('**/api/v1/learning/offline-packs/personal-library', route => route.abort())
  await page.getByRole('button', { name: 'Update downloaded library', exact: true }).click()
  await expect(page.getByRole('alert').first()).toBeVisible()
  expect((await saved(page)).activePack).toBe(before.activePack)
  await context.setOffline(true)
  await page.evaluate(() => {
    const original = IDBObjectStore.prototype.put
    IDBObjectStore.prototype.put = function (...args: Parameters<typeof original>) { if (this.name === 'workspaces') throw new DOMException('Device full', 'QuotaExceededError'); return original.apply(this, args) }
  })
  await page.locator('.offline-preference select').first().selectOption('Confident')
  await expect(page.getByRole('alert').first()).toBeVisible()
  const after = await saved(page)
  expect(after.operations.map(x => x.operationId)).toEqual(before.operations.map(x => x.operationId))
  await page.reload()
  await expect(page.getByText('Ready for offline use', { exact: true })).toBeVisible()
})

test('downloaded learning opens and saves while the browser is online and every API response stalls', async ({ page, context }, info) => {
  await register(context); await enable(page)
  const initial = await saved(page)
  const pack = JSON.parse(initial.packs[0].content) as PackContent
  const concept = pack.topics.find(x => x.concept.key === 'value-reference-fixture')!.concept.id
  let release!: () => void
  const stalled = new Promise<void>(resolve => { release = resolve })
  const intercepted: string[] = []
  await context.route(url => url.pathname.startsWith('/api/') || url.pathname === '/health', async route => {
    intercepted.push(new URL(route.request().url()).pathname)
    await stalled
    await route.abort().catch(() => undefined)
  })
  try {
    // No offline event is sent: the app cannot wait for a failed network response.
    await page.reload({ waitUntil: 'domcontentloaded' })
    expect(await page.evaluate(() => navigator.onLine)).toBe(true)
    await expect(page.getByRole('heading', { name: 'Your learning priorities' })).toBeVisible()
    await expect.poll(() => intercepted.includes('/api/v1/auth/me')).toBe(true)
    await page.locator('.offline-preference input[type=checkbox]').first().check()
    await start(page, 'Prediction', concept)
    const path = new URL(page.url()).pathname
    await page.getByRole('textbox').fill('Saved while the server never responds.')
    await expect(page.getByText('Saved on this device · waiting for server confirmation', { exact: true })).toBeVisible()
    await expect.poll(async () => (await saved(page)).operations.length).toBeGreaterThanOrEqual(3)
    const beforeReload = await saved(page)
    await page.reload({ waitUntil: 'domcontentloaded' })
    await expect(page).toHaveURL(origin + path)
    await expect(page.getByRole('textbox')).toHaveValue('Saved while the server never responds.')
    expect((await saved(page)).operations.map(x => x.operationId)).toEqual(beforeReload.operations.map(x => x.operationId))
    await page.screenshot({ path: info.outputPath('server-stalled-draft.png'), fullPage: true })
  } finally { release() }
})

test('lost push response replays once and cursor reset keeps unsynchronized input', async ({ page, context }) => {
  await register(context); await enable(page)
  await context.setOffline(true)
  await page.locator('.offline-preference select').first().selectOption('Confident')
  await expect.poll(async () => (await saved(page)).operations.length).toBe(1)
  const before = await saved(page), operationId = before.operations[0].operationId
  await page.evaluate(() => new Promise<void>((resolve, reject) => {
    const request = indexedDB.open('sensei-offline')
    request.onsuccess = () => { const db = request.result, tx = db.transaction('workspaces', 'readwrite'), store = tx.objectStore('workspaces'), get = store.get(localStorage.getItem('sensei-offline-owner')); get.onsuccess = () => { const value = get.result; value.cursor = 'expired'; store.put(value) }; tx.oncomplete = () => { db.close(); resolve() }; tx.onerror = () => reject(tx.error) }
  }))
  await page.route('**/api/v1/sync/push', async route => { await route.fetch(); await route.abort() })
  await context.setOffline(false)
  await page.getByRole('button', { name: 'Sync now', exact: true }).click()
  await expect(page.getByRole('alert').first()).toBeVisible()
  expect((await saved(page)).operations[0].operationId).toBe(operationId)
  await page.unroute('**/api/v1/sync/push')
  await page.getByRole('button', { name: 'Sync now', exact: true }).click()
  await expect.poll(async () => (await saved(page)).operations.length).toBe(0)
  const preference = (await saved(page)).server.preferences.find(x => x.conceptId === before.operations[0].targetId)
  expect(preference?.assessmentVersion).toBe(1)
  expect(preference?.selfAssessment).toBe('Confident')
})

test('expired login preserves local work and switching accounts never submits it as another owner', async ({ page, context }) => {
  const first = await register(context); await enable(page)
  await context.setOffline(true)
  await page.locator('.offline-preference select').first().selectOption('Unfamiliar')
  await expect.poll(async () => (await saved(page)).operations.length).toBe(1)
  await context.clearCookies(); await context.setOffline(false)
  await page.reload()
  await expect(page.getByRole('heading', { name: 'Your learning priorities' })).toBeVisible()
  await page.getByRole('button', { name: 'Sync now', exact: true }).click()
  await expect(page.getByRole('alert').last()).toContainText('Sign in again to sync')
  expect((await saved(page)).operations.length).toBe(1)
  const second = await register(context)
  expect(second.id).not.toBe(first.id)
  await page.reload()
  await expect(page.getByRole('button', { name: 'Enable and download', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Your learning priorities' })).toHaveCount(0)
  const retained = await page.evaluate(owner => new Promise<number>((resolve, reject) => {
    const request = indexedDB.open('sensei-offline')
    request.onsuccess = () => { const db = request.result, get = db.transaction('workspaces').objectStore('workspaces').get(owner); get.onsuccess = () => { resolve(get.result.operations.length); db.close() }; get.onerror = () => reject(get.error) }
  }), first.id)
  expect(retained).toBe(1)
  expect(await page.evaluate(() => localStorage.getItem('sensei-offline-owner'))).toBeNull()
})

test('an IndexedDB upgrade preserves a legacy pending operation and its owner', async ({ page, context }) => {
  await register(context); await enable(page)
  await context.setOffline(true)
  await page.locator('.offline-preference select').first().selectOption('Unfamiliar')
  await expect.poll(async () => (await saved(page)).operations.length).toBe(1)
  const before = await saved(page)
  await page.close()
  page = await context.newPage()
  await page.goto(origin + '/manifest.webmanifest')
  await page.evaluate(value => new Promise<void>((resolve, reject) => {
    const remove = indexedDB.deleteDatabase('sensei-offline')
    remove.onerror = () => reject(remove.error)
    remove.onblocked = () => reject(new Error('Legacy fixture database is still in use'))
    remove.onsuccess = () => {
      const request = indexedDB.open('sensei-offline', 1)
      request.onupgradeneeded = () => request.result.createObjectStore('workspaces', { keyPath: 'owner' })
      request.onsuccess = () => { const db = request.result, tx = db.transaction('workspaces', 'readwrite'); delete value.acknowledgedOperations; tx.objectStore('workspaces').put(value); tx.oncomplete = () => { db.close(); resolve() }; tx.onerror = () => reject(tx.error) }
    }
  }), before)
  await page.goto(origin + '/learn/offline')
  await expect(page.getByRole('heading', { name: 'Your learning priorities' })).toBeVisible()
  const after = await saved(page)
  expect(after.owner).toBe(before.owner)
  expect(after.operations.map(x => x.operationId)).toEqual(before.operations.map(x => x.operationId))
  expect(after.acknowledgedOperations).toEqual([])
})

test('conflicting edits require an explicit choice and archived goals cannot be resurrected', async ({ page, context }) => {
  await register(context)
  const topics = (await (await context.request.get(origin + '/api/v1/learning/topics?limit=100')).json()).items
  const csrf = (await (await context.request.get(origin + '/api/v1/auth/csrf')).json()).token
  const response = await context.request.post(origin + '/api/v1/learning/goals', { headers: { 'X-CSRF-Token': csrf }, data: { intention: 'Original goal', conceptIds: [topics[0].concept.id], roadmapVersionId: null } })
  expect(response.ok()).toBeTruthy()
  const goal = await response.json()
  await enable(page); await context.setOffline(true)
  await page.goto('/learn')
  await page.locator('.learning-row').filter({ hasText: 'Original goal' }).getByRole('button', { name: 'Edit', exact: true }).click()
  await page.getByLabel('What would you like to work on?').fill('My offline revision')
  await page.getByRole('button', { name: 'Save goal', exact: true }).click()
  await expect(page.getByText('My offline revision', { exact: true })).toBeVisible()
  const changed = await context.request.put(origin + '/api/v1/learning/goals/' + goal.id, { headers: { 'X-CSRF-Token': csrf, 'If-Match': '"' + goal.versionToken + '"' }, data: { intention: 'Other device revision', conceptIds: [topics[0].concept.id], roadmapVersionId: null } })
  expect(changed.ok()).toBeTruthy()
  await context.setOffline(false); await page.goto('/learn/offline')
  await page.getByRole('button', { name: 'Sync now', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Review synchronization conflicts' })).toBeVisible()
  await page.getByText('Inspect server version', { exact: true }).click()
  await expect(page.getByText('"Other device revision"', { exact: false })).toBeVisible()
  await page.getByRole('button', { name: 'Apply my edit to the current version', exact: true }).click()
  await page.getByRole('button', { name: 'Sync now', exact: true }).click()
  await expect.poll(async () => (await saved(page)).operations.length).toBe(0)
  let state = await saved(page)
  expect(state.server.goals.find(x => x.id === goal.id)?.intention).toBe('My offline revision')
  expect(state.resolvedOperations?.length).toBe(1)
  await context.setOffline(true); await page.goto('/learn')
  await page.locator('.learning-row').filter({ hasText: 'My offline revision' }).getByRole('button', { name: 'Edit', exact: true }).click()
  await page.getByLabel('What would you like to work on?').fill('Stale edit after deletion')
  await page.getByRole('button', { name: 'Save goal', exact: true }).click()
  await expect(page.getByText('Stale edit after deletion', { exact: true })).toBeVisible()
  const current = state.server.goals.find(x => x.id === goal.id)!
  const archived = await context.request.delete(origin + '/api/v1/learning/goals/' + goal.id, { headers: { 'X-CSRF-Token': csrf, 'If-Match': '"' + current.versionToken + '"' } })
  expect(archived.ok()).toBeTruthy()
  await context.setOffline(false); await page.goto('/learn/offline')
  await page.getByRole('button', { name: 'Sync now', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Review synchronization conflicts' })).toBeVisible()
  await page.getByRole('button', { name: 'Apply my edit to the current version', exact: true }).click()
  await expect(page.getByRole('alert').last()).toContainText('archived')
  await page.getByRole('button', { name: 'Use server version for this edit and its dependents', exact: true }).click()
  state = await saved(page)
  expect(state.server.goals.find(x => x.id === goal.id)?.archived).toBe(true)
  expect(state.operations).toEqual([])
  expect(state.resolvedOperations?.length).toBe(2)
})
