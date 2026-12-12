import { getOwnerId } from '../api'
import type { Account } from '../auth/AccountContext'
import { emptySnapshot, type Workspace } from './types'

const DATABASE = 'sensei-offline'
const VERSION = 2
export const LAST_OWNER = 'sensei-offline-owner'
let database: Promise<IDBDatabase> | undefined
const channel = typeof window !== 'undefined' && typeof BroadcastChannel !== 'undefined' ? new BroadcastChannel('sensei-offline') : null
if (channel) channel.onmessage = () => window.dispatchEvent(new Event('sensei-offline-change'))
export const changed = () => { window.dispatchEvent(new Event('sensei-offline-change')); channel?.postMessage('changed') }

function open(): Promise<IDBDatabase> {
  database ??= new Promise((resolve, reject) => {
    const request = indexedDB.open(DATABASE, VERSION)
    request.onupgradeneeded = () => {
      // Additive migrations only: never delete a store containing pending operations.
      if (!request.result.objectStoreNames.contains('workspaces')) request.result.createObjectStore('workspaces', { keyPath: 'owner' })
      const cursor = request.transaction!.objectStore('workspaces').openCursor()
      cursor.onsuccess = () => {
        const row = cursor.result
        if (row) { row.update({ acknowledgedOperations: [], resolvedOperations: [], assets: {}, ...row.value }); row.continue() }
      }
    }
    request.onsuccess = () => { request.result.onversionchange = () => { request.result.close(); database = undefined }; resolve(request.result) }
    request.onerror = () => { database = undefined; reject(request.error) }
    request.onblocked = () => { database = undefined; reject(new Error('Close other Sensei++ tabs to update device storage. Your saved work is retained.')) }
  })
  return database
}
export async function workspace(owner: string): Promise<Workspace | undefined> {
  const db = await open()
  return new Promise((resolve, reject) => {
    const tx = db.transaction('workspaces', 'readonly')
    const request = tx.objectStore('workspaces').get(owner)
    request.onsuccess = () => resolve(request.result as Workspace | undefined)
    request.onerror = () => reject(request.error)
  })
}
export async function update<T>(owner: string, change: (value: Workspace) => T, initial?: Workspace): Promise<T> {
  const db = await open()
  return new Promise((resolve, reject) => {
    const tx = db.transaction('workspaces', 'readwrite')
    const store = tx.objectStore('workspaces')
    const request = store.get(owner)
    let result: T
    let failure: unknown
    request.onsuccess = () => {
      try {
        const value = (request.result ?? initial) as Workspace | undefined
        if (!value) throw new Error('Enable offline learning on this account first.')
        result = change(value)
        store.put(value)
      } catch (error) { failure = error; tx.abort() }
    }
    tx.oncomplete = () => { changed(); resolve(result) }
    tx.onabort = () => reject(failure instanceof DOMException && failure.name === 'QuotaExceededError' || tx.error?.name === 'QuotaExceededError'
      ? new Error('Device storage is full. This change was not saved. Export or sync your work before freeing space.')
      : failure ?? new Error('Could not save on this device. Your previous saved work is retained.'))
    tx.onerror = () => { /* abort reports the transaction error */ }
  })
}
export function newWorkspace(account: Account): Workspace {
  if (account.accountType === 'Work' || account.organizationId) throw new Error('Work accounts require a connection.')
  return { owner: account.id, account, deviceId: crypto.randomUUID(), sequence: 0, enabled: true, activePack: '', packs: [], server: emptySnapshot(), operations: [], acknowledgedOperations: [], cursor: null, lastSync: null, serverTime: null, localTimeAtSync: 0, error: '', persistent: false, assets: {} }
}
export async function offlineAccount(): Promise<Account | null> {
  const owner = localStorage.getItem(LAST_OWNER)
  if (!owner) return null
  try { const value = await workspace(owner); return value?.enabled && value.activePack && value.account.accountType !== 'Work' && !value.account.organizationId ? value.account : null } catch { return null }
}
export async function forget(owner: string, expected: Pick<Workspace, 'deviceId' | 'sequence' | 'activePack'>, exportedSequence: number | null) {
  await update(owner, value => {
    // A second tab can write between opening the dialog and IndexedDB acquiring the lock.
    if (getOwnerId() !== owner || value.owner !== owner || value.deviceId !== expected.deviceId ||
        value.sequence !== expected.sequence || value.activePack !== expected.activePack) {
      throw new Error('The offline data changed. Review the latest changes before removing it.')
    }
    if (value.sequence !== exportedSequence && value.operations.some(x => !x.receipt || x.receipt.status !== 'accepted')) throw new Error('Export or resolve pending work before removing device data.')
    value.enabled = false; value.packs = []; value.activePack = ''; value.assets = {}; value.server = emptySnapshot(); value.operations = []; value.resolvedOperations = []; value.acknowledgedOperations = []
  })
  if (localStorage.getItem(LAST_OWNER) === owner) localStorage.removeItem(LAST_OWNER)
}
export async function exportWorkspace(owner: string) {
  const value = await workspace(owner)
  if (!value) throw new Error('No offline data for this account.')
  const blob = new Blob([JSON.stringify({ schemaVersion: VERSION, exportedAt: new Date().toISOString(), ...value, assets: undefined }, null, 2)], { type: 'application/json' })
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a'); a.href = url; a.download = 'sensei-offline-export.json'; a.click()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
  return { owner, deviceId: value.deviceId, sequence: value.sequence }
}
