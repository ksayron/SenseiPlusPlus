import { expect, it } from 'vitest'
import type { Topic } from './contracts'
import type { ReadingCard } from './materials'
import { readingCourses, readingPercent } from './readingCourses'

const make = (id: string, parent?: string, materialVersions: string[] = []): Topic => ({
  concept: { id, key: id, name: id, description: '', locale: 'en', difficulty: 'Beginner', isActive: true, createdAt: '', versionToken: '' },
  materialVersions, availableFamilies: 0, relations: parent ? [{ sourceId: id, targetId: parent, kind: 'PartOf' }] : [],
})
const material: ReadingCard = {
  id: 'one', materialId: 'shared', locale: 'en', title: 'Demo', summary: '', concepts: [],
  reading: { blockIndex: 2, lastOpenedAt: null, isRead: false, version: 0, isBookmarked: false },
}

it('one translated, multi-linked material yields one accessible dot and no empty chapters', () => {
  const folders = [make('root'), make('a','root'), make('b','root'), make('x','a',['one','ru']), make('y','b',['one','ru']), make('empty')]
  const courses = readingCourses(folders, [material, { ...material, id:'ru', locale:'ru', reading: { ...material.reading, isRead:true } }], 'ru')
  expect(courses).toHaveLength(1)
  expect(courses[0].chapters).toHaveLength(1)
  expect(courses[0].chapters[0].lessons.map(m => m.id)).toEqual(['ru'])
  expect(courses[0].read).toBe(1)
})

it('uses real saved positions only and reserves 100% for explicitly marked versions', () => {
  expect(readingPercent(material)).toBeNull()
  expect(readingPercent({ ...material, blockCount: 2 })).toBeNull()
  expect(readingPercent({ ...material, blockCount: 8 })).toBe(25)
  expect(readingPercent({ ...material, reading: { ...material.reading, blockIndex: 0 } })).toBe(0)
  expect(readingPercent({ ...material, reading: { ...material.reading, isRead: true } })).toBe(100)
})
