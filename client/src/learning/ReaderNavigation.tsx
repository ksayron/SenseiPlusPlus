import { ArrowLeft, ArrowRight, List } from 'lucide-react'
import { useMemo, useRef } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { getOwnerId } from '../api'
import { t, useLocale } from '../i18n'
import { safeExternalUrl } from '../lib/safeExternalUrl'
import { readingCatalogue } from './catalogue'
import { readerEditions } from './readerEditions'
import type { ReadingCard, ReadingDetail } from './materials'
import { courseUrl, readingCourses } from './readingCourses'
import { conceptName } from './readingLabels'
import { useLoad } from './useLoad'

// Recognize only the catalogue's single-source entry shape. Keep the original
// text and all numbered block targets even for a compact external reading.
export function sourceHandoff({ material, blocks }: ReadingDetail) {
  const [title, intro, sources, link] = blocks
  if (blocks.length !== 4 || title.kind !== 'heading' || title.text !== material.title
    || intro.kind !== 'paragraph' || sources.kind !== 'heading'
    || link.kind !== 'link' || link.text !== material.title) return
  const href = safeExternalUrl(link.url)
  if (!href) return
  const url = new URL(href)
  return { href, host: url.host.replace(/^www\./, '') }
}

// Resolve the dot in the interface language, but navigate articles in the
// reading language. The two may differ after a language change or deep link.
export function useReaderNavigation(material: ReadingCard): Navigation {
  const [query] = useSearchParams()
  const locale = useLocale()
  const catalog = useLoad(readingCatalogue, getOwnerId())
  return useMemo(() => {
    const data = catalog.data
    const { alternative, position } = readerEditions(material, data?.materials ?? [], query)
    const key = query.get('course'), chapter = query.get('chapter')
    if (!key || !chapter) return { alternative }
    const course = data?.topics?.length && data.materials?.length
      ? readingCourses(data.topics, data.materials, locale).find(item => item.topic.concept.key === key)
      : undefined
    const current = course && position(course)
    if (!course || !current) return { alternative, course: { back: courseUrl(key, chapter, material.id) } }
    return {
      alternative,
      course: {
        ...current, title: conceptName(course.topic.concept),
        chapter: current.chapter.key === key ? '' : conceptName(current.chapter),
      },
    }
  }, [material, query, locale, catalog.data])
}

type Adjacent = { title: string; locale: string; href: string }
type Navigation = {
  alternative?: { locale: string; href: string }
  course?: { back: string; chapter?: string; title?: string; number?: number; total?: number; previous?: Adjacent; next?: Adjacent }
}

export function ReaderLanguage({ language, alternative }: { language: string; alternative: Navigation['alternative'] }) {
  const label = (code: string) => t(code === 'ru' ? 'Russian' : code === 'en' ? 'English' : code)
  if (!alternative) return <span>{label(language)}</span>
  return <span className="reader-editions" role="group" aria-label={t('Content language')}>
    {['en', 'ru'].map(code => code === language
      ? <strong key={code} title={label(code)} aria-current="page">{code.toUpperCase()}</strong>
      : <Link key={code} to={alternative.href} hrefLang={code} title={label(code)} aria-label={label(code)}>
          {code.toUpperCase()}
        </Link>)}
  </span>
}

export function CourseFooter({ course }: { course: Navigation['course'] }) {
  if (!course) return null
  return <nav className="reader-neighbours" aria-label={t('Course navigation')}>
    <Link to={course.back}>{t('Back to course')}</Link>
    {course.previous && <Link className="reader-prev" to={course.previous.href} rel="prev">
      <span><ArrowLeft size={15} aria-hidden="true" /> {t('Previous lesson')}</span>
      <strong lang={course.previous.locale}>{course.previous.title}</strong>
    </Link>}
    {course.next && <Link className="reader-next" to={course.next.href} rel="next">
      <span>{t('Next lesson')} <ArrowRight size={15} aria-hidden="true" /></span>
      <strong lang={course.next.locale}>{course.next.title}</strong>
    </Link>}
  </nav>
}

export function ReaderOutline({ headings, block }: { headings: { index: number; title: string }[]; block: number }) {
  const disclosure = useRef<HTMLDetailsElement>(null)
  const current = headings.filter(item => item.index <= block).at(-1)?.index
  const links = <ol>{headings.map(({ index, title }) =>
    <li key={index}><a href={'#reading-block-' + index} aria-current={index === current ? 'location' : undefined}
      onClick={() => { if (disclosure.current) disclosure.current.open = false }}>{title}</a></li>)}</ol>
  return <nav className="reader-outline" aria-label={t('On this page')}>
    <div className="reader-rail"><h2>{t('On this page')}</h2>{links}</div>
    <details ref={disclosure}><summary><List size={17} aria-hidden="true" />{t('On this page')}</summary>{links}</details>
  </nav>
}
