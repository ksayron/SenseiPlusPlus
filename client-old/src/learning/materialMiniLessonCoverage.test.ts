/// <reference types="node" />
import { readFileSync } from 'node:fs'
import { expect, it } from 'vitest'
import lessons from './materialMiniLessons.json'

const reading = new URL('../../../backend/src/Modules/Learning/Sensei.Modules.Learning.Application/Content/Reading/', import.meta.url)
function manifest<T>(file: string): T {
  return JSON.parse(readFileSync(new URL(file, reading), 'utf8'))
}

it('covers every concept linked by the published reading catalogue, including secondary associations', () => {
  const packs = manifest<{ key: string; conceptKey: string }[]>('packs.json')
  const links = manifest<{ packKey: string; conceptKeys: string[] }[]>('associations.json')
  const associations = new Map(links.map(link => [link.packKey, link.conceptKeys]))
  const expected = new Set(packs.flatMap(pack => associations.get(pack.key) ?? [pack.conceptKey]))
  expect(expected.size).toBeGreaterThan(0)
  expect(lessons.map(row => row.conceptKey).sort()).toEqual([...expected].sort())
  for (const lesson of lessons) {
    for (const lang of ['en', 'ru'] as const) {
      for (const field of ['summary', 'example', 'takeaway'] as const) {
        expect(lesson[lang]?.[field]?.trim(), lesson.conceptKey + '/' + lang + '/' + field).toBeTruthy()
      }
    }
  }
})
