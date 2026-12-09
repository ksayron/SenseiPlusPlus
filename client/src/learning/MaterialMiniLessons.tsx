import { useId } from 'react'
import lessons from './materialMiniLessons.json'
import conceptLabels from './readingLabels.json'
import type { MaterialConceptInfo } from './materials'

type Locale = 'en' | 'ru'
type Copy = { summary: string; example: string; takeaway: string }
type Lesson = { conceptKey: string } & Record<Locale, Copy>
const byKey = new Map((lessons as Lesson[]).map(lesson => [lesson.conceptKey, lesson]))
const names: Record<string, Record<Locale, { name: string }>> = conceptLabels
const labels = {
  en: { heading: 'Mini-lessons for this material', example: 'Worked example', takeaway: 'Takeaway' },
  ru: { heading: 'Мини-уроки по материалу', example: 'Разбор примера', takeaway: 'Что запомнить' },
}

export function MaterialMiniLessons({ concepts, locale }: { concepts: MaterialConceptInfo[]; locale: string }) {
  const group = useId()
  if (locale !== 'en' && locale !== 'ru') return null
  const topics = [...new Map(concepts.map(concept => [concept.key, concept])).values()].flatMap(concept => {
    const copy = byKey.get(concept.key)?.[locale]
    return copy ? [{ key: concept.key, title: names[concept.key]?.[locale]?.name ?? concept.name, copy }] : []
  })
  if (!topics.length) return null
  const text = labels[locale]
  return <section className="material-mini-lessons" lang={locale} aria-labelledby={group}>
    <h2 id={group}>{text.heading}</h2>
    {topics.map(({ key, title, copy }) => <details key={key} name={group}>
      <summary>{title}</summary>
      <p>{copy.summary}</p>
      <h3>{text.example}</h3><p>{copy.example}</p>
      <h3>{text.takeaway}</h3><p>{copy.takeaway}</p>
    </details>)}
  </section>
}
