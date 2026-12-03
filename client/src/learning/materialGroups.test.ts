import { expect, it } from 'vitest'
import type { ReadingCard } from './materials'
import { readingHomeSections, uniqueMaterialCards } from './materialGroups'

function article(id: string, locale: string, group = 'article'): ReadingCard {
  return { id, locale, translationGroup: group, title: id, summary: '', concepts: [{ id: 'same-concept', key: 'same-concept', name: 'Concept', description: '' }], reading: { lastOpenedAt: '2026-12-03T09:00:00Z', isRead: false, isBookmarked: false, blockIndex: locale === 'ru' ? 4 : 9, version: 1 } }
}

it('shows translations once and preserves the selected version and its saved block', () => {
  const en = article('english', 'en'), ru = article('russian', 'ru')
  const sections = readingHomeSections([en, ru], 'ru')
  expect(sections.started).toEqual([ru])
  expect(sections.started[0].reading.blockIndex).toBe(4)
  expect(sections.previous).toEqual([])
  expect(readingHomeSections([en, ru], 'en').started).toEqual([en])
})

it('does not collapse distinct articles about the same concept', () => {
  const first = article('first', 'ru'), alternative = article('alternative', 'ru', 'another-article')
  expect(readingHomeSections([first, alternative], 'ru').started).toEqual([first, alternative])
  expect(uniqueMaterialCards([first, alternative], 'ru')).toHaveLength(2)
})

it('continues a visited translation rather than fabricating progress in an unopened one', () => {
  const en = article('english', 'en'), ru = article('russian', 'ru')
  ru.reading.lastOpenedAt = null
  expect(readingHomeSections([en, ru], 'ru').started).toEqual([en])
  expect(ru.reading.lastOpenedAt).toBeNull()
  expect(ru.reading.blockIndex).toBe(4)
})

it('orders reading groups by visits independently of bookmarks', () => {
  const en = article('english', 'en'), ru = article('russian', 'ru'), other = article('other', 'en', 'other')
  en.reading.lastOpenedAt = '2026-12-03T12:00:00Z'; ru.reading.isBookmarked = true
  other.reading.lastOpenedAt = '2026-12-03T10:00:00Z'
  const sections = readingHomeSections([other, ru, en], 'ru')
  ru.reading.isBookmarked = false; other.reading.isBookmarked = true
  expect(readingHomeSections([other, ru, en], 'ru')).toEqual(sections)
  expect(sections.started.map(material => material.id)).toEqual(['russian', 'other'])
  expect(sections.previous).toHaveLength(0)
})

it('uses database material identity before legacy translation metadata', () => {
  const en = { ...article('english', 'en', 'old-en'), materialId: 'shared-parent' }
  const ru = { ...article('russian', 'ru', 'old-ru'), materialId: 'shared-parent' }
  expect(uniqueMaterialCards([en, ru], 'ru')).toEqual([ru])
  const unopened = article('unopened', 'ru', 'other'); unopened.reading.lastOpenedAt = null; unopened.reading.isBookmarked = true
  expect(readingHomeSections([en, ru, unopened], 'ru').started).toEqual([ru])
})

it('falls back safely for untranslated content and old cards without group metadata', () => {
  const first = article('first', 'en'), second = article('second', 'en')
  delete first.translationGroup; delete second.translationGroup
  expect(uniqueMaterialCards([first, second], 'ru')).toEqual([first, second])
  const translated = [article('en', 'en'), article('ru', 'ru')]
  expect(uniqueMaterialCards(translated, 'ru').map(material => material.id)).toEqual(['ru'])
})
