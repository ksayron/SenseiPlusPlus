import { ApiError, getOwnerId } from '../api'
import { read } from './api'
import type { Topic } from './contracts'
import type { ReadingCard } from './materials'

export type ReadingCatalogue = { topics: Topic[]; materials: ReadingCard[] }

/** One in-memory request shared by navigation, folders and breadcrumbs. */
export function ownerCatalogueCache<T>(owner: () => string, load: () => Promise<T>, now = Date.now) {
  let entry: { owner: string; online: boolean; expires: number; promise: Promise<T> } | undefined
  let accountGeneration = 0
  const invalidate = () => { entry = undefined }
  const changeAccount = () => { accountGeneration++; invalidate() }
  const get = () => {
    const expectedOwner = owner()
    const online = typeof navigator === 'undefined' || navigator.onLine
    if (entry?.owner === expectedOwner && entry.online === online && entry.expires > now()) return entry.promise
    const generation = accountGeneration
    const current: NonNullable<typeof entry> = { owner: expectedOwner, online, expires: now() + 60_000, promise: Promise.resolve(undefined as T) }
    current.promise = load().then(value => {
      if (owner() !== expectedOwner || accountGeneration !== generation) throw new ApiError('Account changed. Reload this page.', 409)
      return value
    }).catch(error => {
      if (entry === current) invalidate()
      throw error
    })
    entry = current
    return current.promise
  }
  return { get, invalidate, changeAccount }
}

const cache = ownerCatalogueCache(getOwnerId, () => read<ReadingCatalogue>('learning/reading-catalogue'))
export const readingCatalogue = cache.get
export const catalogueTopics = () => readingCatalogue().then(value => value.topics)
export const catalogueMaterials = () => readingCatalogue().then(value => value.materials)

if (typeof window !== 'undefined') {
  window.addEventListener('sensei-owner-change', cache.changeAccount)
  window.addEventListener('storage', cache.changeAccount)
  for (const event of ['sensei-reading-changed', 'sensei-offline-change', 'online', 'offline', 'focus'])
    window.addEventListener(event, cache.invalidate)
}
