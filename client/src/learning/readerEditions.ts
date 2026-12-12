import { materialIdentity } from './materialGroups'
import { readingUrl, type ReadingCard } from './materials'
import { courseUrl, type Course } from './readingCourses'

// The reader is pinned by exact ID; only explicit navigation can change editions.
// Always resolve targets from the owner's catalogue, never a guessed URL.
export function readerEditions(material: ReadingCard, cards: ReadingCard[], query: URLSearchParams) {
  const editionsOf = (article: ReadingCard) => cards.filter(item => materialIdentity(item) === materialIdentity(article))
  const siblings = editionsOf(material)
  const other = material.locale === 'en' ? 'ru' : material.locale === 'ru' ? 'en' : null
  const alternate = siblings.find(item => item.locale === other && item.id !== material.id)
  const params = new URLSearchParams(query)
  params.delete('readIn')

  // readIn only bridges a missing edition between two translated lessons.
  // An explicit version always wins if both editions are available.
  const carry = query.get('readIn')
  const language = (carry === 'en' || carry === 'ru') && !siblings.some(item => item.locale === carry)
    ? carry : material.locale
  const neighbour = (dot: ReadingCard, subject: string, chapter: string) => {
    const target = dot.locale === language ? dot : editionsOf(dot).find(item => item.locale === language) ?? dot
    const params = new URLSearchParams({ course: subject, chapter })
    if (target.locale !== language) params.set('readIn', language)
    return { title: target.title, locale: target.locale, href: readingUrl(target, params) }
  }

  return {
    alternative: alternate && { locale: alternate.locale, href: readingUrl(alternate, params) },
    position(course: Course) {
      const subject = course.topic.concept.key
      const entries = course.chapters.flatMap(group => group.lessons.map(dot => ({ dot, chapter: group.topic.concept })))
      const i = entries.findIndex(({ dot }) => dot.id === material.id || materialIdentity(dot) === materialIdentity(material))
      if (i < 0) return
      const { dot, chapter } = entries[i]
      const adjacent = (entry: typeof entries[number] | undefined) =>
        entry && neighbour(entry.dot, subject, entry.chapter.key)
      return {
        back: courseUrl(subject, chapter.key, dot.id), chapter,
        number: i + 1, total: entries.length,
        previous: adjacent(entries[i - 1]), next: adjacent(entries[i + 1]),
      }
    },
  }
}
