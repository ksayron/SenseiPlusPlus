import { it, expect } from 'vitest'
import type { Topic } from './contracts'
import type { ReadingCard } from './materials'
import { readerEditions } from './readerEditions'

const card = (id: string, materialId: string, locale: string, blockIndex = 0): ReadingCard => ({
  id, materialId, locale, title: 'A shared title', summary: '', concepts: [],
  reading: { lastOpenedAt: null, isRead: false, isBookmarked: false, blockIndex, version: 0 },
})
const en = card('en', 'joins', 'en', 70)
const ru = card('ru', 'joins', 'ru', 10)
const only = card('only', 'one', 'en')
const two = card('two', 'two', 'en')
const twoRu = card('twoRu', 'two', 'ru')
const cards = [en, ru, only, two, twoRu]
const topic = { concept: { key: 'sql' } } as Topic
const course = { topic, chapters: [{ topic, lessons: [en, only, two] }], read: 0, total: 3 }

it('switches to the actual sibling and its offset, keeping the original library filters', () => {
  const query = new URLSearchParams('language=en&search=joins')
  expect(readerEditions(en, cards, query).alternative?.href).toBe('/learn/materials/ru?language=en&search=joins#reading-block-10')
  expect(readerEditions(ru, cards, query).alternative?.href).toBe('/learn/materials/en?language=en&search=joins#reading-block-70')
  expect(readerEditions(en, [en, twoRu], query).alternative).toBeUndefined()
  expect(readerEditions(only, cards, query).alternative).toBeUndefined()
  expect(readerEditions(en, [], query).alternative).toBeUndefined()
})

it('preserves a reading language across an untranslated stop on the interface roadmap', () => {
  const first = readerEditions(ru, cards, new URLSearchParams()).position(course)!
  expect(first.back).toBe('/learn/courses/sql?chapter=sql&lesson=en')
  expect(first.previous).toBeUndefined()
  const link = new URL(first.next!.href, 'https://example.test')
  expect(link.pathname).toBe('/learn/materials/only')
  const middle = readerEditions(only, cards, link.searchParams).position(course)!
  expect(middle.previous?.href).toBe('/learn/materials/ru?course=sql&chapter=sql#reading-block-10')
  expect(middle.next?.href).toBe('/learn/materials/twoRu?course=sql&chapter=sql')
  expect(readerEditions(two, cards, new URLSearchParams()).position(course)?.next).toBeUndefined()
})

it('uses canonical identity for stale bookmarks, without substituting versions by title or topic', () => {
  const old = card('old-en', 'joins', 'en', 38)
  const reader = readerEditions(old, cards, new URLSearchParams('readIn=ru'))
  expect(reader.position(course)?.back).toBe('/learn/courses/sql?chapter=sql&lesson=en')
  expect(reader.alternative?.href).toBe('/learn/materials/ru#reading-block-10')
  expect(old.reading.blockIndex).toBe(38)
  expect(readerEditions(card('other', 'other', 'en'), cards, new URLSearchParams()).position(course)).toBeUndefined()
})
