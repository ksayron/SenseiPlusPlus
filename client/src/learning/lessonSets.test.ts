/// <reference types="node" />
import { createHash } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { expect, it } from 'vitest'
import { exercisesFor, lessonSets, matches } from './lessonSets'

// Mirror LearningPackDefinition.VersionId("lesson"): new Guid(hash[..16]) uses little-endian fields.
function versionId({ key, revision }: { key: string; revision: number }) {
  const bytes = createHash('sha256').update(`sensei-curated-v1:${key}:${revision}:lesson`).digest()
  return [bytes.subarray(0, 4).reverse(), bytes.subarray(4, 6).reverse(), bytes.subarray(6, 8).reverse(),
    bytes.subarray(8, 10), bytes.subarray(10, 16)].map(value => value.toString('hex')).join('-')
}

it('pins authored questions to exact published versions, never by topic, name or guessed locale', () => {
  const path = new URL('../../../backend/src/Modules/Learning/Sensei.Modules.Learning.Application/Content/Reading/packs.json', import.meta.url)
  const packs: { key: string; revision: number; conceptKey: string; lesson: { kind: string }[] }[] = JSON.parse(readFileSync(path, 'utf8'))
  const ids = new Set<string>()
  for (const set of lessonSets) {
    expect(set.count).toBe(set.questions.length)
    expect(set.revision).toBeGreaterThan(0)
    expect(set.questions.length).toBe(5)
    for (const lang of ['en', 'ru'] as const) {
      expect(new Set(set.questions.map(q => q.prompt[lang].trim())).size).toBe(5)
    }
    const sourceTopics = new Set<string>()
    for (const source of set.sources) {
      const pack = packs.find(p => p.key === source.key)!
      expect(pack, source.key).toBeDefined()
      for (const q of set.questions) if (q.block !== undefined) expect(pack.lesson[q.block], source.key).toBeDefined()
      expect(pack.revision, source.key).toBe(source.revision)
      expect(versionId(pack), source.key).toBe(source.id)
      expect(exercisesFor(source.id.toUpperCase())).toBe(set)
      expect(exercisesFor(pack.conceptKey)).toBeUndefined()
      expect(exercisesFor(versionId({ ...pack, revision: pack.revision + 1 }))).toBeUndefined()
      expect(ids.has(source.id)).toBe(false)
      ids.add(source.id)
      sourceTopics.add(pack.conceptKey)
    }
    expect(sourceTopics.size).toBe(1)
  }
  expect(ids).toEqual(new Set(packs.map(versionId)))
  expect(lessonSets.length).toBe(new Set(packs.map(pack => pack.conceptKey)).size)
  expect(exercisesFor('unrelated')).toBeUndefined()
})

it('every question has one checkable answer and feedback in both interface languages', () => {
  for (const { questions } of lessonSets) {
    for (const question of questions) {
      for (const locale of ['en', 'ru'] as const) {
        expect(question.prompt[locale].trim()).toBeTruthy()
        expect(question.why[locale].trim()).toBeTruthy()
        expect(matches(question, '')).toBe(false)
        if ('options' in question) {
          const labels = question.options.map(option => option[locale].trim())
          expect(new Set(labels).size).toBe(labels.length)
          expect(labels).not.toContain('')
          expect(labels.filter((_, i) => matches(question, String(i)))).toHaveLength(1)
        } else {
          expect(matches(question, '  ' + question.answer + ' ')).toBe(true)
          expect(matches(question, 'wrong')).toBe(false)
        }
      }
    }
  }
})
