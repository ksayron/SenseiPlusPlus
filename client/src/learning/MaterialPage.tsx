import { LoadingState } from '../components/ui/loading'
import { useAccount } from '../auth/AccountContext'
import { useEffect, useRef, useState } from 'react'
import { Bookmark, Check, MapPin, ExternalLink } from 'lucide-react'
import { Link, useLocation, useParams } from 'react-router-dom'
import { ApiError, getOwnerId, request } from '../api'
import { t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { readingPercent } from './readingCourses'
import { CourseFooter, ReaderLanguage, ReaderOutline, sourceHandoff, useReaderNavigation } from './ReaderNavigation'
import './reader.css'
import { MaterialBlocks } from './Content'
import { MaterialBreadcrumbs } from './MaterialNavigation'
import { exerciseAnchor, exerciseTitle, LessonExercises } from './LessonExercises'
import { exercisesFor } from './lessonSets'
import { usePracticeIndex } from './usePracticeIndex'
import { scenarioHref } from './practiceBridge'
import { useLoad } from './useLoad'
import { read, send } from './api'
import { conceptName } from './readingLabels'
import { readingStatus, type ReadingChange, type ReadingDetail, type ReadingState } from './materials'

// Imported manuals encode callouts as separate paragraphs. Style the pair
// without folding, translating or renumbering the original blocks.
function calloutLabel({ blocks }: ReadingDetail, index: number) {
  const block = blocks[index]
  if (block.kind !== 'paragraph' || blocks[index + 1]?.kind !== 'paragraph') return
  switch (block.text.trim()) {
    case 'Warning': case 'Caution': case 'Important': case 'Внимание': case 'Важно': return 'warning'
    case 'Note': case 'Tip': case 'Примечание.': case 'Примечание': case 'Совет': case 'Подсказка': return 'note'
  }
}

export function MaterialPage() {
  useLocale()
  const { id } = useParams()
  const state = useLoad(() => read<ReadingDetail>(`learning/reading-materials/${id}`), id!)
  if (!state.data) return <section>{state.error ? <><h2>{t('Could not load this material')}</h2><p role="alert">{t(state.error)}</p><Button onClick={state.reload}>{t('Try again')}</Button></> : <LoadingState label={t('Loading materials…')} layout="detail" />}<Link to="/learn/materials">{t('Material library')}</Link></section>
  return <MaterialReaderPage key={id} detail={state.data} />
}

function MaterialReaderPage({ detail }: { detail: ReadingDetail }) {
  const locale = useLocale()
  const isWork = useAccount().accountType === 'Work'
  const material = detail.material
  const set = exercisesFor(material.id)
  const location = useLocation()
  const [progress, setProgress] = useState(material.reading)
  const [deviceOnly, setDeviceOnly] = useState(!!material.deviceOnly)
  const device = useRef(!!material.deviceOnly)
  const current = useRef(progress)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState(false)
  const alive = useRef(true)
  const owner = useRef(getOwnerId())
  const latestBlock = useRef(progress.blockIndex)
  const scheduledBlock = useRef<number | null>(null)
  const reader = useRef<HTMLElement>(null)
  function requireOwner() { if (getOwnerId() !== owner.current) throw new ApiError('Account changed. Reload this page.', 409) }
  const queue = useRef(Promise.resolve())
  const retry = useRef<ReadingChange | null>(null)
  const opening = useRef(crypto.randomUUID())
  const openedSuccessfully = useRef(false)
  function accept(state: ReadingState) { current.current = state; if (alive.current) setProgress(state) }
  function acceptDetail(snapshot: ReadingDetail) {
    requireOwner(); device.current = !!snapshot.material.deviceOnly
    if (alive.current) setDeviceOnly(device.current)
    accept(snapshot.material.reading)
  }
  function save(change: ReadingChange) {
    queue.current = queue.current.then(async () => {
      if (getOwnerId() !== owner.current) return
      if (change.action === 'position' && retry.current && retry.current.action !== 'position') { scheduledBlock.current = null; return }
      if (alive.current) { setSaving(true); setError(false) }
      try {
        const write = () => { requireOwner(); return request<ReadingState>(`/api/v1/learning/reading-materials/${material.id}/state`, { method: 'PUT', body: JSON.stringify({ ...change, version: current.current.version }), keepalive: true }, true) }
        let updated: ReadingState
        try { updated = await write() } catch (failure) {
          if (!(failure instanceof ApiError) || failure.status !== 412) throw failure
          requireOwner()
          acceptDetail(await read<ReadingDetail>(`learning/reading-materials/${material.id}`))
          updated = await write()
        }
        requireOwner()
        accept(updated); retry.current = null
        if (change.action === 'position') scheduledBlock.current = null
        window.dispatchEvent(new Event('sensei-reading-changed'))
      } catch { retry.current = change; if (alive.current) setError(true) }
      finally { if (alive.current) setSaving(false) }
    })
  }
  function blockAtViewport() {
    const elements = [...reader.current?.querySelectorAll<HTMLElement>('[data-reading-block]') ?? []]
    return Number(elements.filter(element => element.getBoundingClientRect().top <= 160).at(-1)?.dataset.readingBlock ?? 0)
  }
  useEffect(() => {
    alive.current = true
    queue.current = queue.current.then(async () => {
      if (getOwnerId() !== owner.current) return
      try {
        requireOwner()
        await send('learning/material-views', { operationId: opening.current, materialVersionId: material.id })
        requireOwner()
        acceptDetail(await read<ReadingDetail>(`learning/reading-materials/${material.id}`))
        requireOwner(); openedSuccessfully.current = !device.current
      } catch { if (alive.current) setError(true) }
    })
    const anchor = set && ['#' + exerciseAnchor, '#material-mini-lessons'].includes(location.hash)
      ? exerciseAnchor : /^#reading-block-\d+$/.test(location.hash) ? location.hash.slice(1) : null
    if (anchor) requestAnimationFrame(() => document.getElementById(anchor)?.scrollIntoView())
    else window.scrollTo(0, 0)
    let timer: ReturnType<typeof setTimeout> | undefined
    const flush = () => {
      clearTimeout(timer)
      if (getOwnerId() === owner.current && openedSuccessfully.current && !retry.current && latestBlock.current !== current.current.blockIndex && scheduledBlock.current !== latestBlock.current) {
        scheduledBlock.current = latestBlock.current
        save({ action: 'position', blockIndex: latestBlock.current })
      }
    }
    const scroll = () => { latestBlock.current = blockAtViewport(); clearTimeout(timer); timer = setTimeout(flush, 1000) }
    const hidden = () => { if (document.hidden) flush() }
    const reconnect = () => {
      queue.current = queue.current.then(async () => {
        if (!alive.current || getOwnerId() !== owner.current) return
        try { acceptDetail(await read<ReadingDetail>(`learning/reading-materials/${material.id}`)); openedSuccessfully.current = !device.current } catch { if (alive.current) setError(true) }
      })
    }
    window.addEventListener('online', reconnect)
    window.addEventListener('scroll', scroll, { passive: true })
    window.addEventListener('pagehide', flush)
    document.addEventListener('visibilitychange', hidden)
    return () => { flush(); alive.current = false; window.removeEventListener('online', reconnect); window.removeEventListener('scroll', scroll); window.removeEventListener('pagehide', flush); document.removeEventListener('visibilitychange', hidden) }
    // One reader instance owns one material and serializes its writes.
  }, [])
  const index = usePracticeIndex()
  const exercises = isWork ? [] : [...new Map(material.concepts.flatMap(concept => {
    return index.forConcept(concept.key).map(exercise => [exercise.key, exercise] as const)
  })).values()]
  const { course, alternative } = useReaderNavigation(material)
  const source = sourceHandoff(detail)
  const position = readingPercent({ ...material, reading: progress, blockCount: detail.blocks.length })
  const headings = detail.blocks.flatMap((block, index) =>
    block.kind === 'heading' && (index > 0 || block.text !== material.title) ? [{ index, title: block.text }] : [])
  const hasOutline = !source && headings.length > 1
  const bookmark = t(progress.isBookmarked ? 'Remove bookmark' : 'Add bookmark')
  const disabled = saving || error || deviceOnly
  return <article className="material-reader" ref={reader} data-outline={hasOutline}>
    <header className="reader-header spp-enter">
      <div className="reader-trail">
        <MaterialBreadcrumbs material={material} back={course?.back} subject={course?.title} chapterName={course?.chapter} />
        <Button variant="ghost" size="icon" disabled={disabled} title={bookmark} aria-label={bookmark}
          aria-pressed={progress.isBookmarked} onClick={() => save({ action: 'bookmark', value: !progress.isBookmarked })}>
          <Bookmark size={17} fill={progress.isBookmarked ? 'currentColor' : 'none'} />
        </Button>
      </div>
      <h1 lang={material.locale}>{material.title}</h1>
      <div className="reader-meta">
        {!!course?.number && <span>{t('Lesson {number} of {total}', { number: course.number, total: course.total })}</span>}
        <ReaderLanguage language={material.locale} alternative={alternative} />
        <span>{!deviceOnly && progress.lastOpenedAt && !progress.isRead && position
          ? t('Saved position: {percent}%', { percent: position }) : t(readingStatus(progress, deviceOnly))}</span>
      </div>
      {!source && <div className="material-reader-actions">
        {set && <a className="lesson-exercises-jump" href={'#' + exerciseAnchor}>{exerciseTitle[locale]}</a>}
        {material.reading.blockIndex > 0 && !location.hash && <Button variant="ghost" size="sm"
          onClick={() => document.getElementById(`reading-block-${material.reading.blockIndex}`)?.scrollIntoView()}>
          <MapPin size={17} />{t('Continue from saved place')}</Button>}
      </div>}
      {deviceOnly && <p>{t("Downloaded material. Reading marks, bookmarks and saved positions require a connection.")}</p>}
    </header>
    {error && <div className="reader-failure" role="alert">
      {t('Could not save reading state. Changes are not confirmed on the server.')}
      <Button variant="ghost" onClick={() => retry.current ? save(retry.current) : window.location.reload()}>{t('Try again')}</Button>
    </div>}
    {hasOutline && <ReaderOutline headings={headings} block={progress.blockIndex} />}
    <div className="reader-column">
      <div className="material-reading-content" data-source={!!source} lang={material.locale}>
        {detail.blocks.map((block, index) => <section key={index} id={`reading-block-${index}`} data-reading-block={index}
          tabIndex={block.kind === 'heading' ? -1 : undefined} className="material-reading-block" data-callout={calloutLabel(detail, index)}>
          {index === 0 && block.kind === 'heading' && block.text === material.title ? null
            : source && index === 3 ? <a className="reader-source" href={source.href} target="_blank" rel="noreferrer" lang={locale}>
              {t('Read on {host}', { host: source.host })}<ExternalLink size={15} aria-hidden="true" /></a>
            : <MaterialBlocks blocks={[block]} headingLevel={2} />}
        </section>)}
      </div>
      {set && <LessonExercises key={getOwnerId() + ':' + material.id + ':' + set.revision} set={set} locale={locale} />}
      {exercises.length > 0 && <section className="material-practice-link" aria-labelledby="material-practice">
        <h2 id="material-practice">{t('Practice')}</h2>
        <ul>{exercises.map(exercise => <li key={exercise.key}>
          <Link to={scenarioHref(exercise, location.pathname + location.search + location.hash)}>{exercise.title}</Link>
        </li>)}</ul>
      </section>}
      {!!material.concepts.length && <details className="material-concepts"><summary>{t('Concepts in this material')} ({material.concepts.length})</summary>
        <ul>{material.concepts.map(concept => <li key={concept.id}>{isWork ? conceptName(concept) : <Link to={`/profile/concepts/${concept.id}`}>{conceptName(concept)}</Link>}</li>)}</ul>
      </details>}
      <footer className="reader-footer">
        <Button variant={progress.isRead ? 'secondary' : 'default'} className={progress.isRead ? undefined : 'primary-button'}
          disabled={disabled} aria-pressed={progress.isRead} onClick={() => save({ action: 'read', value: !progress.isRead })}>
          <Check size={17} />{t(progress.isRead ? 'Mark as unread' : 'Mark as read')}
        </Button>
        <CourseFooter course={course} />
      </footer>
    </div>
  </article>
}
