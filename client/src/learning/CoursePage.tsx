import ledger from './chapterPractice.json'
import { usePracticeIndex } from './usePracticeIndex'
import { scenarioHref } from './practiceBridge'
import { useContext, useEffect, useMemo, useRef, useState, type KeyboardEvent } from 'react'
import { ArrowLeft, ArrowRight, Trophy, BookOpen, ChevronLeft, ChevronRight } from 'lucide-react'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import { getOwnerId } from '../api'
import { Button } from '../components/ui/button'
import { LoadingState } from '../components/ui/loading'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '../components/ui/select'
import { t, useLocale } from '../i18n'
import { readingCatalogue } from './catalogue'
import { CourseIllustration, courseStyle, SubjectMark } from './CourseArt'
import { readingUrl, type ReadingCard } from './materials'
import { bindingFor } from './lessonIndex'
import { PendingLessonAward, useLessonScore, percentOf } from './lessonScore'
import { courseUrl, readingCourses, type Course } from './readingCourses'
import { conceptName } from './readingLabels'
import { useLoad } from './useLoad'
import './courses.css'

export function useCourses() {
  const locale = useLocale()
  const state = useLoad(readingCatalogue, getOwnerId())
  const courses = useMemo(() => state.data ? readingCourses(state.data.topics, state.data.materials, locale) : [], [state.data, locale])
  const reload = state.reload
  useEffect(() => {
    const refresh = () => reload()
    const events = ['sensei-reading-changed', 'sensei-offline-change', 'focus', 'online', 'offline']
    events.forEach(event => window.addEventListener(event, refresh))
    return () => events.forEach(event => window.removeEventListener(event, refresh))
  }, [])
  return { ...state, courses }
}

function Cover({ course, detail = false }: { course: Course; detail?: boolean }) {
  const { concept } = course.topic
  const title = conceptName(concept)
  const content = <>
    <CourseIllustration subject={concept.key} />
    <SubjectMark subject={concept.key} />
    <div className="course-summary">
      {detail ? <h2>{title}</h2> : <h3>{title}</h3>}
      <div className="course-meta">
        <span>{t('Chapters: {count}', { count: course.chapters.length })}</span>
        <span>{t('Read: {count} of {total}', { count: course.read, total: course.total })}</span>
      </div>
    </div>
    {!detail && <span className="course-arrow"><ArrowRight size={21} /></span>}
  </>
  const hue = courseStyle(concept.key).hue
  return detail ? <header data-hue={hue} className="course-cover spp-enter">{content}</header>
    : <Link data-hue={hue} className="course-cover" to={courseUrl(concept.key)}>{content}</Link>
}

export function CourseList({ courses }: { courses: Course[] }) {
  return <ul className="course-list" aria-label={t('Courses')}>{courses.map(course =>
    <li key={course.topic.concept.id}><Cover course={course} /><ContinueReading course={course}/></li>)}</ul>
}

export function CoursePage() {
  const { subject } = useParams()
  const { data, courses, error, reload } = useCourses()
  const course = courses.find(item => item.topic.concept.key === subject)
  useEffect(() => { window.scrollTo(0, 0) }, [subject])
  return <section className="course-detail">
    <Link className="course-back" to="/learn"><ArrowLeft size={16} />{t('All courses')}</Link>
    {error ? <p role="alert">{t('Could not load materials.')} <Button variant="outline" onClick={reload}>{t('Try again')}</Button></p>
      : !data ? <LoadingState layout="detail" label={t('Loading materials…')} />
      : !course ? <p role="status">{t('This material section is unavailable.')} <Link to="/learn/materials">{t('Material library')}</Link></p>
      : <><Cover course={course} detail /><ContinueReading course={course}/><Roadmap key={subject} course={course} /></>}
  </section>
}

function Lesson({ material, subject, chapter, index, last }: {
  material: ReadingCard; subject: string; chapter: string; index: number; last: boolean
}) {
  const bank = bindingFor(material.id)
  const best = useLessonScore(bank)
  const percent = bank && best !== null ? percentOf(best, bank.count) : null
  const gold = percent === 100
  const locale = useLocale()
  const query = new URLSearchParams({ course: subject, chapter })
  if (material.locale !== locale) query.set('readIn', locale)
  const reading = material.reading
  return <li className="lesson-node" data-low={index % 2 === 1}>
    {!last && <svg className="lesson-track" width="100%" height="52" viewBox="0 0 160 52" preserveAspectRatio="none" aria-hidden="true">
      <path d="M 0 2 C 80 2, 80 50, 160 50" fill="none" stroke="currentColor" strokeWidth="3" />
    </svg>}
    <Link className="lesson-link" to={readingUrl(material, query)} data-lesson={material.id} data-gold={gold}
      data-state={reading.isRead ? 'read' : reading.lastOpenedAt || reading.blockIndex ? 'started' : 'new'}>
      <span className="lesson-dot" aria-hidden="true">
        {gold ? <Trophy size={22} /> : reading.isRead ? <BookOpen size={21} /> : index + 1}
      </span>
      <span className="sr-only">{reading.isRead ? t('Marked as read') : reading.lastOpenedAt || reading.blockIndex ? t('Reading started') : t('Not opened')}</span>
      {percent !== null && <span className="lesson-progress" data-score={percent}>
        <span className="sr-only">{gold ? (locale === 'ru' ? 'Все задания выполнены верно' : 'All exercises correct') : (locale === 'ru' ? 'Лучший результат за задания' : 'Best exercise result')}: </span>
        {percent}%
      </span>}
      <span className="lesson-title">{material.title}</span>
      {material.locale !== locale && <span className="lesson-language">{material.locale.toUpperCase()}</span>}
    </Link>
  </li>
}

export function lastReading(course: Course) {
  return course.chapters.flatMap(chapter=>chapter.lessons.map(material=>({material, chapter:chapter.topic.concept.key})))
    .filter(({material:m})=>!m.reading.isRead && (m.reading.lastOpenedAt || m.reading.blockIndex))
    .sort((a,b)=>(b.material.reading.lastOpenedAt ?? '').localeCompare(a.material.reading.lastOpenedAt ?? ''))[0]
}

function ContinueReading({course}:{course:Course}) {
  const item = lastReading(course)
  const ru = useLocale()==='ru'
  if (!item) return null
  return <Link className="course-resume" to={readingUrl(item.material,new URLSearchParams({course:course.topic.concept.key,chapter:item.chapter}))}>
    <BookOpen size={16}/><span>{ru?'Продолжить чтение':'Continue reading'} · {item.material.title}</span><ArrowRight size={16}/>
  </Link>
}

function Roadmap({ course }: { course: Course }) {
  const locale = useLocale()
  const [query] = useSearchParams()
  const pending = useContext(PendingLessonAward)
  const index = usePracticeIndex()
  const resume = lastReading(course)
  const [list,setList] = useState(false)
  const subject = course.topic.concept.key
  function practice(chapter:string) {
    if (!index.enabled) return null
    const concept = ledger.find(row=>row.courseKey===subject && row.chapterKey===chapter)?.practiceConcept
    const tasks = index.cards.filter(c=>c.chapterKey===chapter && c.courseKey===subject)
    const exercises = tasks.length ? tasks : concept ? index.forConcept(concept) : []
    return exercises.map(task=><Link className="chapter-task" key={task.key}
      title={task.title} to={scenarioHref(task,courseUrl(subject,chapter))}>{t('Practice')} · {task.title}</Link>)
  }
  const target = query.get('lesson') ?? (!query.has('chapter') ? resume?.material.id : null)
  const chapter = query.get('chapter') ?? resume?.chapter ?? null
  const { chapters } = course
  const viewport = useRef<HTMLDivElement>(null)
  const [active, setActive] = useState(0)
  const [edges, setEdges] = useState({ start: true, end: true })
  const groups = useMemo(() => {
    let count = 0
    return chapters.map(item => {
      const start = count
      count += item.lessons.length
      return { ...item, start }
    })
  }, [chapters])
  const items = groups.map((item, i) => ({ value: item.topic.concept.key, label: (i + 1) + '. ' + conceptName(item.topic.concept) }))

  function jump(key: string, lesson?: string | null) {
    const root = viewport.current
    if (!root) return
    const group = [...root.querySelectorAll<HTMLElement>('[data-chapter]')].find(node => node.dataset.chapter === key)
    const node = lesson && [...root.querySelectorAll<HTMLElement>('[data-lesson]')].find(link => link.dataset.lesson === lesson)
    if (node) root.scrollLeft += node.getBoundingClientRect().left - root.getBoundingClientRect().left - (root.clientWidth - node.clientWidth) / 2
    else if (group) root.scrollLeft = group.offsetLeft
    return node
  }
  useEffect(() => {
    const award = pending?.current
    if (pending) pending.current = null
    let node = chapter && jump(chapter, target)
    if (!award || award.owner !== getOwnerId() || award.course !== course.topic.concept.key ||
      window.matchMedia('(prefers-reduced-motion: reduce)').matches) return
    // Browser Back can return to a plain course URL without the breadcrumb parameters.
    if (!target) {
      const entry = groups.find(group => group.lessons.some(lesson => bindingFor(lesson.id)?.sources === award.bank.sources))
      const id = entry?.lessons.find(lesson => bindingFor(lesson.id)?.sources === award.bank.sources)?.id
      if (entry && id) node = jump(entry.topic.concept.key, id)
    }
    if (!node || node.dataset.gold !== 'true' || bindingFor(node.dataset.lesson ?? '')?.sources !== award.bank.sources) return
    node.dataset.earned = ''
    const link = node
    link.addEventListener('animationend', () => { delete link.dataset.earned }, { once: true })
  }, [chapter, target, pending, course.topic.concept.key])
  useEffect(() => {
    const root = viewport.current!
    const nodes = [...root.querySelectorAll<HTMLElement>('[data-chapter]')]
    function measure() {
      const end = root.scrollLeft + root.clientWidth >= root.scrollWidth - 2
      setEdges(previous => {
        const start = root.scrollLeft <= 2
        return previous.start === start && previous.end === end ? previous : { start, end }
      })
      const position = root.scrollLeft + Math.min(root.clientWidth / 3, 125)
      setActive(end && root.scrollLeft > 2 ? nodes.length - 1 : Math.max(0, nodes.filter(node => node.offsetLeft <= position).length - 1))
    }
    const observer = new ResizeObserver(measure)
    observer.observe(root)
    root.addEventListener('scroll', measure)
    measure()
    return () => { observer.disconnect(); root.removeEventListener('scroll', measure) }
  }, [groups])
  function page(direction: number) {
    const root = viewport.current!
    root.scrollBy({ left: direction * Math.max(138, root.clientWidth - 146), behavior: matchMedia('(prefers-reduced-motion: reduce)').matches ? 'instant' : 'smooth' })
  }
  function navigate(event: KeyboardEvent) {
    if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return
    const nodes = [...viewport.current!.querySelectorAll<HTMLAnchorElement>('[data-lesson]')]
    const index = nodes.indexOf(event.target as HTMLAnchorElement)
    const offset = ({ ArrowLeft: index - 1, ArrowRight: index + 1, Home: 0, End: nodes.length - 1 } as Record<string, number>)[event.key]
    if (offset === undefined) return
    event.preventDefault()
    const next = nodes[Math.max(0, Math.min(offset, nodes.length - 1))]
    next.focus({ preventScroll: true })
    next.scrollIntoView({ block: 'nearest', inline: 'center' })
  }
  return <section className="course-map" aria-label={t('Reading progress')}>
    <div className="course-view">
      <Button variant="outline" size="sm" aria-pressed={list} onClick={()=>setList(!list)}>
        {list ? (locale==='ru'?'Карта глав':'Chapter map') : (locale==='ru'?'Список глав':'Chapter list')}
      </Button>
    </div>
    {list && <ol className="chapter-list">{groups.map(group=><li key={group.topic.concept.key}>
      <strong>{conceptName(group.topic.concept)}</strong>
      {practice(group.topic.concept.key)}
      {group.lessons.map(m=><Link key={m.id} to={readingUrl(m,new URLSearchParams({course:subject,chapter:group.topic.concept.key}))}>
        {m.title}{m.reading.isRead && <span> · {t('Marked as read')}</span>}
      </Link>)}
    </li>)}</ol>}
    <header className="course-controls" hidden={list}>
      <Select items={items} value={items[active]?.value ?? items[0].value} onValueChange={key => { if (key) jump(key) }}>
        <SelectTrigger aria-label={t('Jump to chapter')}><SelectValue /></SelectTrigger>
        <SelectContent align="start">{items.map(item => <SelectItem key={item.value} value={item.value}>{item.label}</SelectItem>)}</SelectContent>
      </Select>
      <div className="course-scroll-buttons">
        <Button variant="outline" size="icon" aria-label={t('Previous lessons')} onClick={() => page(-1)} disabled={edges.start}><ChevronLeft /></Button>
        <Button variant="outline" size="icon" aria-label={t('Next lessons')} onClick={() => page(1)} disabled={edges.end}><ChevronRight /></Button>
      </div>
    </header>
    <div className="course-viewport" hidden={list} ref={viewport} onKeyDown={navigate}>
      {groups.map(({ topic, lessons, start }, i) => <section key={topic.concept.id} className="course-chapter" data-chapter={topic.concept.key} style={{ width: 'calc(' + lessons.length + ' * var(--lesson-size))' }}>
        <h3><span>{t('Chapter {number}', { number: i + 1 })}</span>{conceptName(topic.concept)}{practice(topic.concept.key)}</h3>
        <ol>{lessons.map((lesson, j) => <Lesson key={lesson.id} material={lesson} subject={course.topic.concept.key}
          chapter={topic.concept.key} index={start + j} last={start + j === course.total - 1} />)}</ol>
      </section>)}
    </div>
    <footer className="course-legend" hidden={list}>
      <span><i />{t('Not opened')}</span>
      <span><i data-state="started" />{t('Reading started')}</span>
      <span><i data-state="read" />{t('Marked as read')}</span>
      <span><i data-gold="true" />{locale === 'ru' ? 'Все задания верны' : 'All exercises correct'}</span>
      <span>{locale === 'ru' ? '% · Лучший результат за задания в этом браузере' : '% · Best exercise result in this browser'}</span>
    </footer>
  </section>
}
