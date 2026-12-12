import { it, expect } from 'vitest'
import { bestIn, percentOf, putBest } from './lessonScore'
import { bindings, bindingFor } from './lessonIndex'

function fakeStorage() {
  const values = new Map<string, string>()
  return {
    getItem: (key: string) => values.get(key) ?? null,
    setItem: (key: string, value: string) => { values.set(key, value) },
  }
}

it('distinguishes no checks, 0 correct, partial and gold without pooling retries', () => {
  const store = fakeStorage()
  const bank = bindings.secrets
  expect(bestIn(store, 'a', bank)).toBeNull()
  for (const n of [0, 1, 2]) {
    expect(putBest(store, 'a', bank, n)).toBe(true)
    expect(bestIn(store, 'a', bank)).toBe(n)
  }
  putBest(store, 'a', bank, 1)
  expect(bestIn(store, 'a', bank)).toBe(2)
  putBest(store, 'a', bank, 3)
  putBest(store, 'a', bank, 0)
  expect(bestIn(store, 'a', bank)).toBe(3)
  expect([0, 1, 2, 3].map(n => percentOf(n, 3))).toEqual([0, 33, 67, 100])
  expect(percentOf(199, 200)).toBe(99)
})

it('shares reviewed translations, isolates owners, exercises and revisions, refuses anonymous scores', () => {
  const store = fakeStorage()
  const bank = bindings.joins
  expect(putBest(store, '', bank, 3)).toBe(false)
  expect(putBest(store, 'a', bank, bank.count + 1)).toBe(false)
  putBest(store, 'a', bank, 3)
  expect(bestIn(store, 'a', bindingFor(bank.sources[1].id)!)).toBe(3)
  expect(bestIn(store, 'b', bank)).toBeNull()
  expect(bestIn(store, 'a', bindings.secrets)).toBeNull()
  expect(bestIn(store, 'a', { ...bank, revision: bank.revision + 1 })).toBeNull()
  expect(bestIn(store, 'a', { ...bank, sources: [{ ...bank.sources[0], id: 'new-version' }] })).toBeNull()
})

it('retired SQL 3/3 does not count toward the five-question revision', () => {
  const store = fakeStorage()
  const bank = bindings.joins
  expect(bank.count).toBe(5)
  expect(putBest(store, 'reader', { ...bank, revision: 2, count: 3 }, 3)).toBe(true)
  expect(bestIn(store, 'reader', bank)).toBeNull()
  for (let n = 1; n <= 5; n++) {
    expect(putBest(store, 'reader', bank, n)).toBe(true)
    expect(percentOf(bestIn(store, 'reader', bank)!, bank.count)).toBe(20 * n)
  }
  putBest(store, 'reader', bank, 2)
  expect(bestIn(store, 'reader', bank)).toBe(5)
})
