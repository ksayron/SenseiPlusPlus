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

export const miniLessonsAnchor = 'material-mini-lessons'

export function MaterialMiniLessonLink({ concepts, locale }: { concepts: MaterialConceptInfo[]; locale: string }) {
  if ((locale !== 'en' && locale !== 'ru') || !concepts.some(concept => byKey.has(concept.key))) return null
  return <a className="material-mini-lessons-jump" href={'#' + miniLessonsAnchor} lang={locale}>{labels[locale].heading}</a>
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
  return <section className="material-mini-lessons" lang={locale} aria-labelledby={miniLessonsAnchor}>
    <h2 id={miniLessonsAnchor} tabIndex={-1}>{text.heading}</h2>
    {topics.map(({ key, title, copy }, index) => <details key={key} name={group} open={index === 0}>
      <summary>{title}</summary>
      <p>{copy.summary}</p>
      <div className="worked-example"><h3>{text.example}</h3><p>{copy.example}</p></div>
      <h3>{text.takeaway}</h3><p>{copy.takeaway}</p>
    </details>)}
  </section>
}
