/// <reference types="node" />
import { readFileSync } from 'node:fs'
import { expect, it } from 'vitest'
import ledger from './chapterPractice.json'
import type { Topic } from './contracts'
import type { ReadingCard } from './materials'
import { readingCourses } from './readingCourses'
import { practiceForConcept } from './practiceBridge'

const reading = new URL('../../../backend/src/Modules/Learning/Sensei.Modules.Learning.Application/Content/Reading/', import.meta.url)
function manifest<T>(file: string): T {
  return JSON.parse(readFileSync(new URL(file, reading), 'utf8'))
}

it.each(['en', 'ru'])('maps distinct practice entries to actual chapter owners (%s)', locale => {
  const catalog = manifest<{ key: string; parent: string | null }[]>('catalog.json')
  const topics = catalog.map(({key, parent}) => ({
    concept: { id: key, key }, materialVersions: [],
    relations: parent ? [{ sourceId: key, targetId: parent, kind: 'PartOf' }] : [],
  })) as unknown as Topic[]
  const links = manifest<{ packKey: string; conceptKeys: string[] }[]>('associations.json')
  const associations = new Map(links.map(link => [link.packKey, link.conceptKeys]))
  const packs = manifest<{ key: string; conceptKey: string; locale: string }[]>('packs.json')
  const cards = packs.map(({key, conceptKey, locale}) => ({
    id: key, locale, reading: {isRead: false}, translationGroup: key.replace(/-(en|ru)$/, ''),
    concepts: (associations.get(key) ?? [conceptKey]).map(id => ({id, key: id})),
  })) as unknown as ReadingCard[]
  const courses = readingCourses(topics, cards, locale)
  const chapters = courses.flatMap(course => course.chapters)
  const expected = courses.flatMap(course => course.chapters.flatMap(({topic}) => catalog
    .filter(c => c.parent === topic.concept.key && !catalog.some(d => d.parent === c.key))
    .map(c => ({courseKey:course.topic.concept.key,chapterKey:topic.concept.key,conceptKey:c.key}))))
  const byConcept = (a:{conceptKey:string}, b:{conceptKey:string}) => a.conceptKey.localeCompare(b.conceptKey)
  const map = manifest<{ courseKey:string; chapterKey:string; conceptKey:string }[]>('../../../../../Sensei.Host/Administration/PracticeChapters.json')
  expect(map.sort(byConcept)).toEqual(expected.sort(byConcept))
  expect(ledger.map(row=>row.chapterKey).sort()).toEqual(chapters.map(c=>c.topic.concept.key).sort())
  for(const entry of ledger) {
    const linked = map.filter(row => row.courseKey === entry.courseKey && row.chapterKey === entry.chapterKey && practiceForConcept(row.conceptKey))
    expect(linked.map(row => row.conceptKey)).toEqual(entry.practiceConcept ? [entry.practiceConcept] : [])
  }
  const used = new Set<string>()
  const gaps: string[] = []
  for (const {topic} of chapters) {
    const keys = catalog.filter(c => c.parent === topic.concept.key && !catalog.some(d => d.parent === c.key)).map(c => c.key)
    const scenarios = [...keys].flatMap(k => {
      const match = practiceForConcept(k)
      return match ? [match.key] : []
    })
    if (!scenarios.length) gaps.push(topic.concept.key)
    for (const scenario of new Set(scenarios)) {
      expect(used.has(scenario), scenario).toBe(false)
      used.add(scenario)
    }
  }
  if (process.env.PRACTICE_AUDIT) console.info({ courses: courses.length, chapters: chapters.length, scenarios: used.size, gaps })
  const linked = catalog.flatMap(c => practiceForConcept(c.key)?.key ?? [])
  expect([...used].sort()).toEqual([...new Set(linked)].sort())
  expect(courses).toHaveLength(18)
  expect(chapters).toHaveLength(53)
  expect(gaps).toEqual([])
  expect(used.size).toBe(53)
})
