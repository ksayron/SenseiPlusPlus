import { expect, it } from 'vitest'
import type { Topic } from './contracts'
import type { ReadingCard } from './materials'
import { materialHierarchy, materialLibraryUrl } from './materialHierarchy'
import { uniqueMaterialCards } from './materialGroups'

function topic(id: string, parent?: string, materialVersions: string[] = []): Topic {
  return { concept: { id, key: id, name: id, description: '', locale: 'en', difficulty: 'Beginner', isActive: true, createdAt: '', versionToken: '' }, materialVersions, availableFamilies: 0,
    relations: parent ? [{ sourceId: id, targetId: parent, kind: 'PartOf' }] : [] }
}
function article(id: string, conceptId: string, materialId = id): ReadingCard {
  return { id, materialId, title: id, summary: '', locale: 'en', concepts: [{ id: conceptId, key: conceptId, name: conceptId, description: '' }], reading: { lastOpenedAt: null, isRead: false, isBookmarked: false, blockIndex: 0, version: 0 } }
}

it('keeps a language, topic, subtopic and article distinct and returns only their branch', () => {
  const topics = [topic('csharp'), topic('async', 'csharp'), topic('cancellation', 'async', ['en', 'ru']), topic('loops', 'csharp', ['loop'])]
  const materials = [article('en', 'cancellation', 'translated'), article('ru', 'cancellation', 'translated'), article('loop', 'loops')]
  const tree = materialHierarchy(topics, materials)
  expect(tree.children(null).map(x => x.concept.id)).toEqual(['csharp'])
  expect(tree.children('csharp').map(x => x.concept.id)).toEqual(['async', 'loops'])
  expect(tree.path('cancellation').map(x => x.concept.id)).toEqual(['csharp', 'async', 'cancellation'])
  expect(tree.forTopic('async')).toEqual([])
  expect(tree.forTopic('async', true).map(x => x.id)).toEqual(['en', 'ru'])
  expect(tree.forTopic('cancellation').map(x => x.id)).toEqual(['en', 'ru'])
  expect(uniqueMaterialCards(tree.forTopic('csharp', true), 'en')).toHaveLength(2)
  expect(tree.forTopic(null)).toEqual([])
})

it('retains standalone articles and uses common concept associations when imported IDs are absent', () => {
  const known = article('known', 'topic'), standalone = article('standalone', 'other')
  const tree = materialHierarchy([topic('topic')], [known, standalone])
  expect(tree.forTopic(null)).toEqual([standalone])
  expect(tree.forTopic('topic')).toEqual([known])
  expect(tree.forTopic(null, true)).toEqual([known, standalone])
  expect(materialHierarchy([], [standalone]).forTopic(null)).toEqual([standalone])
})

it('ignores unrelated prerequisites, absent parents and terminates malformed paths', () => {
  const child = topic('child', 'missing')
  child.relations.push({ sourceId: 'child', targetId: 'other', kind: 'Prerequisite' })
  expect(materialHierarchy([child, topic('other')]).children(null)).toHaveLength(2)
  expect(materialHierarchy([topic('a', 'b'), topic('b', 'a')]).path('a')).toHaveLength(2)
})

it('preserves library filters in deep links and removes only the current section at the root', () => {
  const query = new URLSearchParams('language=ru&status=saved&topic=child&search=async')
  expect(materialLibraryUrl(query, 'parent')).toBe('/learn/materials?language=ru&status=saved&topic=parent&search=async')
  expect(materialLibraryUrl(query, null)).toBe('/learn/materials?language=ru&status=saved&search=async')
  expect(query.get('topic')).toBe('child')
})

it('indexes branch search across shared associations and version-only links without leaking siblings', () => {
  const shared = article('shared', 'first')
  shared.concepts.push({ id: 'second', key: 'second', name: 'Second concept', description: '' })
  const tree = materialHierarchy([topic('root'), topic('first', 'root'), topic('second', 'root'), topic('version-only', 'root', ['old']), topic('unrelated')],
    [shared, article('old', 'missing'), article('other', 'unrelated')])
  expect(tree.matchingMaterialIds(new Set(['root', 'first']))).toEqual(new Set(['shared', 'old']))
  expect(tree.matchingMaterialIds(new Set(['second']))).toEqual(new Set(['shared']))
  expect(tree.matchingMaterialIds(new Set(['absent']))).toEqual(new Set())
  expect(tree.forTopic('root', true).map(material => material.id)).toEqual(['shared', 'old'])
})
