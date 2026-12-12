import type { Topic } from './contracts'
import { uniqueMaterialCards } from './materialGroups'
import { materialHierarchy } from './materialHierarchy'
import type { ReadingCard } from './materials'

export type Chapter = { topic: Topic; lessons: ReadingCard[] }
export type Course = { topic: Topic; chapters: Chapter[]; read: number; total: number }

// Follow PartOf only. A version can be indexed by several concepts; the first
// matching chapter in curriculum order owns the dot, not every search result.
export function readingCourses(topics: Topic[], materials: ReadingCard[], locale: string): Course[] {
  const tree = materialHierarchy(topics, materials)
  const index = new Map<string, ReadingCard[]>()
  const indexVersion = (id: string, material: ReadingCard) => {
    if (!index.has(id)) index.set(id, [])
    index.get(id)!.push(material)
  }
  const selected = uniqueMaterialCards(materials, locale)
  const byVersion = new Map(selected.map(m => [m.id, m]))
  for (const topic of topics) for (const id of topic.materialVersions) {
    const material = byVersion.get(id)
    if (material) indexVersion(topic.concept.id, material)
  }
  for (const material of selected) for (const concept of material.concepts) indexVersion(concept.id, material)

  return tree.children(null).flatMap(topic => {
    const chapters: Chapter[] = [], seen = new Set<string>()
    function visit(folder: Topic) {
      const lessons: ReadingCard[] = []
      const append = (node: Topic) => {
        for (const material of index.get(node.concept.id) ?? []) {
          if (seen.has(material.id)) continue
          seen.add(material.id)
          lessons.push(material)
        }
      }
      const children = tree.children(folder.concept.id)
      append(folder)
      for (const child of children) if (!tree.children(child.concept.id).length) append(child)
      if (lessons.length) chapters.push({ topic: folder, lessons })
      for (const child of children) if (tree.children(child.concept.id).length) visit(child)
    }
    visit(topic)
    if (!chapters.length) return []
    const read = chapters.reduce((sum, chapter) => sum + chapter.lessons.filter(m => m.reading.isRead).length, 0)
    return [{ topic, chapters, read, total: seen.size }]
  })
}

// A zero-based bookmark is the number of blocks *before* the current one.
// Only a confirmed mark-as-read counts as completion. Older servers and
// offline snapshots may not know the denominator; don't invent a percentage.
export function readingPercent({ reading, blockCount }: ReadingCard) {
  if (reading.isRead) return 100
  if (!reading.blockIndex) return 0
  if (!blockCount || reading.blockIndex >= blockCount) return null
  return Math.min(99, Math.max(0, Math.floor(100 * reading.blockIndex / blockCount)))
}

export function courseUrl(course: string, chapter?: string, lesson?: string) {
  const query = new URLSearchParams()
  if (chapter) query.set('chapter', chapter)
  if (lesson) query.set('lesson', lesson)
  return '/learn/courses/' + encodeURIComponent(course) + (query.size ? '?' + query : '')
}
