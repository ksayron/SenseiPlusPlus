import { ApiError, getOwnerId, getAccountType, request } from '../api'
import type { Account } from '../auth/AccountContext'
import { changed, LAST_OWNER, newWorkspace, update, workspace } from './store'
import type { Pack, PackContent, Receipt, Snapshot, Workspace } from './types'
import { retireWorkspace } from './retirement'

type Page = { cursor: string; resetRequired: boolean; snapshot: Snapshot | null; serverTime: string; hasMore: boolean }
const running = new Map<string, Promise<void>>()
export async function sha256(data: BufferSource): Promise<string> {
  const digest = await crypto.subtle.digest('SHA-256', data)
  return [...new Uint8Array(digest)].map(x => x.toString(16).padStart(2, '0')).join('')
}
export async function verifyPack(pack: Pack) {
  const bytes = new TextEncoder().encode(pack.content)
  const manifest = pack.manifest
  if (manifest.schemaVersion !== 1 || manifest.minimumClientVersion !== '0.1.0' || manifest.policyVersion !== 'selection-v1-variants' || !manifest.reviewIntervals.length || manifest.reviewIntervals.some((n, i, all) => !Number.isInteger(n) || n < 1 || n > 3650 || i > 0 && n <= all[i - 1])) throw new Error('This pack needs a supported application version. Your previous pack is retained.')
  if (bytes.byteLength !== manifest.size || await sha256(bytes) !== manifest.sha256 || manifest.version !== manifest.sha256) throw new Error('Pack verification failed. Your previous pack is retained; retry the download.')
  const content = JSON.parse(pack.content) as PackContent
  if (content.exercises.some(x => x.schemaVersion !== 1 || x.evaluatorVersion !== 'binary-v1') || manifest.exerciseVersions.some(id => !content.exercises.some(x => x.id === id)) || manifest.materialVersions.some(id => !content.materials.some(x => x.id === id))) throw new Error('The pack is incomplete or uses an unsupported evaluator.')
  if (content.exercises.some(x => x.materialVersionId && !content.materials.some(m => m.id === x.materialVersionId))) throw new Error('A required reference material is missing from this pack.')
  return content
}
async function verifyOwner(owner: string) {
  if (getAccountType() === 'Work') throw new ApiError('Work accounts require a connection.', 403)
  if (getOwnerId() !== owner) throw new Error('Account changed. This account’s work was not sent.')
  const account = await request<Account>('/api/v1/auth/me')
  if (getOwnerId() !== owner || account.id !== owner || account.accountType === 'Work' || account.organizationId) throw new ApiError('Sign in to the original account before synchronizing its work.', 401)
}
export async function download(account: Account) {
  const owner = account.id
  await verifyOwner(owner)
  const [pack, page] = await Promise.all([
    request<Pack>('/api/v1/learning/offline-packs/personal-library', undefined, true),
    request<Page>('/api/v1/sync/snapshot', undefined, true),
  ])
  const content = await verifyPack(pack)
  const assets: Workspace['assets'] = {}
  const blocks = [...content.materials.flatMap(m => JSON.parse(m.blocksJson) as { kind: string; url?: string }[]), ...content.exercises.flatMap(e => JSON.parse(e.promptJson) as { kind: string; url?: string }[])]
  // Verify every required asset against the manifest-protected bytes, without contacting third parties.
  for (const url of new Set(blocks.filter(x => x.kind === 'image').map(x => x.url).filter((x): x is string => !!x))) {
    const asset = content.assets?.find(x => x.url === url)
    if (!asset) throw new Error('A required illustration is missing. Your previous pack is retained.')
    const bytes = Uint8Array.from(atob(asset.base64), x => x.charCodeAt(0))
    if (await sha256(bytes) !== asset.sha256) throw new Error('Illustration verification failed. Your previous pack is retained.')
    assets[url] = { blob: new Blob([bytes], { type: asset.contentType }), sha256: asset.sha256 }
  }
  const persistent = await navigator.storage?.persist?.().catch(() => false) ?? false
  if (getOwnerId() !== owner) throw new Error('Account changed. Pack was not activated.')
  await update(owner, value => {
    if (getOwnerId() !== owner) throw new Error('Account changed. Pack was not activated.')
    value.account = account; value.enabled = true
    if (!value.packs.some(x => x.manifest.sha256 === pack.manifest.sha256)) value.packs.push({ ...pack, downloadedAt: new Date().toISOString() })
    value.activePack = pack.manifest.sha256
    value.assets = { ...value.assets, ...assets }; value.persistent = persistent
    // Never replace a snapshot beneath unacknowledged local edits during a pack update.
    if (!value.operations.length && page.snapshot) { value.server = page.snapshot; value.cursor = page.cursor; value.lastSync = page.serverTime; value.serverTime = page.serverTime; value.localTimeAtSync = Date.now() }
    value.error = ''
  }, newWorkspace(account))
  if (getOwnerId() !== owner) return
  localStorage.setItem(LAST_OWNER, owner)
  await synchronize(owner)
}
export function synchronize(owner = getOwnerId()): Promise<void> {
  if (getAccountType() === 'Work') return Promise.resolve()
  if (running.has(owner)) return running.get(owner)!
  const promise = run(owner).finally(() => { running.delete(owner); changed() })
  running.set(owner, promise); changed()
  return promise
}
export function isSynchronizing(owner = getOwnerId()) { return running.has(owner) }
async function run(owner: string) {
  if (!owner) return
  const saved = await workspace(owner)
  if (saved) {
    try {
      const retirement = await request<{ conceptIds: string[] }>('/api/v1/learning/retired-concepts', undefined, true)
      if (getOwnerId() !== owner) return
      if (retirement.conceptIds.length) await update(owner, value => retireWorkspace(value, retirement.conceptIds))
    } catch { /* Disconnected devices keep their data until retirement can be verified. */ }
  }
  const initial = await workspace(owner)
  if (!initial?.enabled || !initial.activePack) return
  try {
    await verifyOwner(owner)
    await request('/api/v1/sync/devices', { method: 'POST', body: JSON.stringify({ deviceId: initial.deviceId }) }, true)
    const value = await workspace(owner)
    if (!value?.enabled || !value.activePack) return
    // Bound by both count and the existing 256 KiB API request limit.
    const pending = value.operations.filter(x => !x.receipt || x.receipt.status === 'deferred')
    for (let index = 0; index < pending.length;) {
      const batch: typeof pending = []
      while (index < pending.length && batch.length < 50) {
        const candidate = { ...pending[index], receipt: undefined }
        const bytes = new TextEncoder().encode(JSON.stringify({ deviceId: value.deviceId, operations: [...batch, candidate] })).byteLength
        if (bytes > 240 * 1024) { if (!batch.length) throw new Error('A pending operation is too large to sync. Export it before editing or removing it.'); break }
        batch.push(candidate); index++
      }
      if (getOwnerId() !== owner) return
      const result = await request<{ receipts: Receipt[] }>('/api/v1/sync/push', { method: 'POST', body: JSON.stringify({ deviceId: value.deviceId, operations: batch }) }, true)
      if (getOwnerId() !== owner) return
      await update(owner, current => {
        if (!current.enabled || getOwnerId() !== owner) return
        for (const receipt of result.receipts) { const operation = current.operations.find(x => x.operationId === receipt.operationId); if (operation) operation.receipt = receipt }
      })
    }
    if (getOwnerId() !== owner) return
    let page = await request<Page>(`/api/v1/sync/pull${value.cursor ? `?cursor=${encodeURIComponent(value.cursor)}` : ''}`, undefined, true)
    if (page.resetRequired) page = await request<Page>('/api/v1/sync/snapshot', undefined, true)
    if (!page.snapshot && pending.length) page = await request<Page>('/api/v1/sync/snapshot', undefined, true)
    while (page.hasMore) {
      if (getOwnerId() !== owner) return
      page = await request<Page>(`/api/v1/sync/pull?cursor=${encodeURIComponent(page.cursor)}`, undefined, true)
      if (page.resetRequired) page = await request<Page>('/api/v1/sync/snapshot', undefined, true)
    }
    if (getOwnerId() !== owner) return
    await update(owner, current => {
      if (!current.enabled || getOwnerId() !== owner) return
      // Snapshot, acknowledgment and cursor advance are one IndexedDB transaction.
      if (page.snapshot) {
        current.server = page.snapshot
        current.acknowledgedOperations = [...(current.acknowledgedOperations ?? []), ...current.operations.filter(x => x.receipt?.status === 'accepted')]
        current.operations = current.operations.filter(x => x.receipt?.status !== 'accepted')
      }
      current.cursor = page.cursor; current.lastSync = page.serverTime; current.serverTime = page.serverTime; current.localTimeAtSync = Date.now(); current.error = ''
    })
  } catch (error) {
    if (getOwnerId() === owner) await update(owner, value => { value.error = error instanceof ApiError && error.status === 401 ? 'Sign in again to sync. Downloaded learning and pending work are still on this device.' : error instanceof Error ? error.message : 'Sync failed. Your work is still saved on this device.' })
    throw error
  }
}
let started = false
export function startSync() {
  if (started) return
  started = true
  let timer: ReturnType<typeof setTimeout> | undefined
  const schedule = () => { clearTimeout(timer); timer = setTimeout(() => { void synchronize().catch(() => undefined) }, 1500) }
  window.addEventListener('online', schedule)
  window.addEventListener('focus', schedule)
  window.addEventListener('sensei-owner-change', schedule)
  window.addEventListener('sensei-sync-needed', schedule)
  document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible') schedule() })
  schedule()
}
