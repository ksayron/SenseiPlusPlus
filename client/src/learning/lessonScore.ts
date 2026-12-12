import { createContext, useSyncExternalStore, type RefObject } from 'react'
import { getOwnerId } from '../api'
import type { LessonBinding } from './lessonIndex'

// A one-way handoff within this Learn view only. Never persist celebration
// state in browser history or storage, and never replay another tab's win.
export type LessonAward = { owner: string; course: string; bank: LessonBinding }
export const PendingLessonAward = createContext<RefObject<LessonAward | null> | null>(null)

// One non-sensitive marker per achieved count. Parallel tabs can only add markers:
// a lower result cannot overwrite a better one, and retries never merge answers.
// Both vetted localizations share the bank; a new source or bank revision starts fresh.
function key(owner: string, bank: LessonBinding) {
  const ids = bank.sources.map(item => item.id).sort().join('.')
  return 'sensei:lesson-best:v1:' + encodeURIComponent(owner) + ':' + ids + ':' + bank.revision + ':' + bank.count + ':'
}

export function bestIn(storage: Pick<Storage, 'getItem'>, owner: string, bank: LessonBinding) {
  if (!owner) return null
  const prefix = key(owner, bank)
  for (let n = bank.count; n >= 0; n--) {
    if (storage.getItem(prefix + n) === '1') return n
  }
  return null
}

export function putBest(storage: Pick<Storage, 'getItem' | 'setItem'>, owner: string, bank: LessonBinding, correct: number) {
  if (!owner || !Number.isInteger(correct) || correct < 0 || correct > bank.count) return false
  if ((bestIn(storage, owner, bank) ?? -1) < correct) storage.setItem(key(owner, bank) + correct, '1')
  return true
}

export function percentOf(correct: number, count: number) {
  return correct === count ? 100 : Math.min(99, Math.round(correct * 100 / count))
}

const changed = 'sensei-lesson-score'
const subscribe = (notify: () => void) => {
  const events = [changed, 'storage', 'sensei-owner-change']
  events.forEach(event => window.addEventListener(event, notify))
  return () => events.forEach(event => window.removeEventListener(event, notify))
}
const skip = () => () => {}

export function useLessonScore(bank?: LessonBinding) {
  const owner = getOwnerId()
  return useSyncExternalStore(bank ? subscribe : skip, () => {
    if (!bank || !owner || owner !== getOwnerId()) return null
    try { return bestIn(window.localStorage, owner, bank) } catch { return null }
  }, () => null)
}

export function saveLessonScore(owner: string, bank: LessonBinding, correct: number) {
  if (!owner || getOwnerId() !== owner) return false
  try {
    const first = correct === bank.count && window.localStorage.getItem(key(owner, bank) + correct) !== '1'
    if (!putBest(window.localStorage, owner, bank, correct)) return false
    window.dispatchEvent(new Event(changed))
    return first ? 'earned' : 'saved'
  } catch { return false }
}
