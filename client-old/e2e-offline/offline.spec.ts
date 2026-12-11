import { test, expect, devices, type BrowserContext, type Page } from '@playwright/test'
import type { Workspace, PackContent } from '../src/offline/types'
const origin = 'http://127.0.0.1:4173'

async function register(context: BrowserContext) {
  await context.addInitScript(() => localStorage.setItem('sensei:locale:v1', 'en'))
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
  await page.goto('/settings')
  await page.getByRole('button', { name: 'Enable and download', exact: true }).click()
  await expect(page.getByText('Ready for offline use', { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Update downloaded library', exact: true })).toBeEnabled()
}
function article(workspace: Workspace) {
  const pack = JSON.parse(workspace.packs.find(p => p.manifest.sha256 === workspace.activePack)!.content) as PackContent
  for (const material of pack.materials) {
    const blocks = JSON.parse(material.blocksJson) as {kind: string; text?: string}[]
    const title = blocks.find(b => b.kind === 'heading')?.text
    if (title) return { title, path: '/learn/materials/' + material.id }
  }
  throw new Error('Downloaded pack must contain a readable published material')
}

test('downloaded reading survives a hard restart with no network', async ({ playwright }, info) => {
  const profile = info.outputPath('persistent-profile')
  const options = { ...(info.project.name === 'narrow' ? devices['Pixel 7'] : devices['Desktop Chrome']), baseURL: origin, channel: process.env.PLAYWRIGHT_CHANNEL }
  let context = await playwright.chromium.launchPersistentContext(profile, options)
  try {
    const first = await context.newPage()
    await register(context); await enable(first)
    const material = article(await saved(first))
    await context.close()
    context = await playwright.chromium.launchPersistentContext(profile, options)
    await context.setOffline(true)
    const page = await context.newPage()
    await page.goto(material.path)
    await expect(page.getByRole('heading', {level: 1, name: material.title, exact: true})).toBeVisible()
    await expect(page.getByText('Downloaded material. Reading marks, bookmarks and saved positions require a connection.')).toBeVisible()
    await expect(page.getByRole('button', {name: 'Add bookmark'})).toBeDisabled()
    await page.screenshot({path: info.outputPath('downloaded-article.png'), fullPage: true})
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  } finally { await context.close() }
})

test('interrupted update and failed IndexedDB transaction retain the previous pack and pending input', async ({ page, context }) => {
  await register(context); await enable(page)
  await context.setOffline(true)
  await page.locator('.offline-preference input[type=checkbox]').first().check()
  await expect.poll(async () => (await saved(page)).operations.length).toBe(1)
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

test('saved preferences survive a reload while the API stalls without an offline event', async ({ page, context }) => {
  await register(context); await enable(page)
  let release!: () => void
  const stalled = new Promise<void>(resolve => { release = resolve })
  const intercepted: string[] = []
  await context.route(url => url.pathname.startsWith('/api/') || url.pathname === '/health', async route => {
    intercepted.push(new URL(route.request().url()).pathname)
    await stalled
    await route.abort().catch(() => undefined)
  })
  try {
    await page.reload({ waitUntil: 'domcontentloaded' })
    expect(await page.evaluate(() => navigator.onLine)).toBe(true)
    await expect(page.getByRole('heading', {name: 'Your learning priorities'})).toBeVisible()
    await expect.poll(() => intercepted.includes('/api/v1/auth/me')).toBe(true)
    await page.locator('.offline-preference select').first().selectOption('Confident')
    await expect.poll(async () => (await saved(page)).operations.length).toBe(1)
    const pending = (await saved(page)).operations
    await page.reload({waitUntil: 'domcontentloaded'})
    await expect(page.locator('.offline-preference select').first()).toHaveValue('Confident')
    expect((await saved(page)).operations).toEqual(pending)
  } finally { release() }
})

test('reconnect pulls current state and retired sync writes preserve exportable input', async ({ page, context }) => {
  await register(context); await enable(page)
  const pull = page.waitForResponse(r => new URL(r.url()).pathname === '/api/v1/sync/pull' && r.ok())
  await page.getByRole('button', {name: 'Sync now', exact: true}).click()
  await pull
  await context.setOffline(true)
  await page.locator('.offline-preference select').first().selectOption('Confident')
  await expect.poll(async () => (await saved(page)).operations.length).toBe(1)
  const before = await saved(page)
  const rejected = page.waitForResponse(r => new URL(r.url()).pathname === '/api/v1/sync/push' && r.status() === 410)
  await context.setOffline(false)
  await page.getByRole('button', {name: 'Sync now', exact: true}).click()
  await rejected
  expect((await saved(page)).operations.map(op => op.operationId)).toEqual(before.operations.map(op => op.operationId))
  const downloading = page.waitForEvent('download')
  await page.getByRole('button', {name: 'Export device data'}).click()
  const stream = await (await downloading).createReadStream()
  const chunks: Buffer[] = []
  for await (const chunk of stream!) chunks.push(chunk as Buffer)
  const exported = JSON.parse(Buffer.concat(chunks).toString('utf8')) as Workspace
  expect(exported.owner).toBe(before.owner)
  expect(exported.operations).toEqual(before.operations)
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
  await page.goto(origin + '/settings')
  await expect(page.getByRole('heading', { name: 'Your learning priorities' })).toBeVisible()
  const after = await saved(page)
  expect(after.owner).toBe(before.owner)
  expect(after.operations.map(x => x.operationId)).toEqual(before.operations.map(x => x.operationId))
  expect(after.acknowledgedOperations).toEqual([])
})
