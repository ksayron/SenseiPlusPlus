import { useAccount } from '../auth/AccountContext'
import { useEffect, useRef, useState } from 'react'
import { Bookmark, Check, MapPin } from 'lucide-react'
import { Link, useLocation, useParams } from 'react-router-dom'
import { ApiError, getOwnerId, request } from '../api'
import { t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { MaterialBlocks } from './Content'
import { MaterialBreadcrumbs } from './MaterialNavigation'
import { MaterialMiniLessonLink, MaterialMiniLessons, miniLessonsAnchor } from './MaterialMiniLessons'
import { useLoad } from './useLoad'
import { read, send } from './api'
import { conceptName } from './readingLabels'
import { readingStatus, type ReadingChange, type ReadingDetail, type ReadingState } from './materials'

export function MaterialPage() {
  useLocale()
  const { id } = useParams()
  const state = useLoad(() => read<ReadingDetail>(`learning/reading-materials/${id}`), id!)
  if (!state.data) return <section>{state.error ? <><h2>{t('Could not load this material')}</h2><p role="alert">{t(state.error)}</p><Button onClick={state.reload}>{t('Try again')}</Button></> : <p role="status">{t('Loading materials…')}</p>}<Link to="/learn/materials">{t('Material library')}</Link></section>
  return <MaterialReaderPage key={id} detail={state.data} />
}

function MaterialReaderPage({ detail }: { detail: ReadingDetail }) {
  const isWork = useAccount().accountType === 'Work'
  const material = detail.material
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
    const anchor = (location.hash === '#' + miniLessonsAnchor || /^#reading-block-\d+$/.test(location.hash)) ? location.hash.slice(1) : null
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
  return <article className="material-reader" ref={reader}>
    <MaterialBreadcrumbs material={material} />
    <header><h1>{material.title}</h1><p>{t(readingStatus(progress, deviceOnly))} · {t(material.locale === 'ru' ? 'Russian' : material.locale === 'en' ? 'English' : material.locale)}</p></header>
    {deviceOnly && <p>{t("Downloaded material. Reading marks, bookmarks and saved positions require a connection.")}</p>}
    <div className="material-reader-actions">
      <MaterialMiniLessonLink concepts={material.concepts} locale={material.locale} />
      <Button variant="secondary" disabled={saving || error || deviceOnly} aria-pressed={progress.isRead} onClick={() => save({ action: 'read', value: !progress.isRead })}><Check size={17} />{t(progress.isRead ? 'Mark as unread' : 'Mark as read')}</Button>
      <Button variant="secondary" disabled={saving || error || deviceOnly} aria-pressed={progress.isBookmarked} onClick={() => save({ action: 'bookmark', value: !progress.isBookmarked })}><Bookmark size={17} />{t(progress.isBookmarked ? 'Remove bookmark' : 'Add bookmark')}</Button>
      {progress.blockIndex > 0 && <Button variant="ghost" onClick={() => document.getElementById(`reading-block-${progress.blockIndex}`)?.scrollIntoView()}><MapPin size={17} />{t('Continue from saved place')}</Button>}
    </div>
    {error && <p role="alert">{t('Could not save reading state. Changes are not confirmed on the server.')} <Button variant="ghost" onClick={() => retry.current ? save(retry.current) : window.location.reload()}>{t('Try again')}</Button></p>}
    <section className="material-concepts" aria-label={t('Concepts in this material')}><h2>{t('Concepts in this material')}</h2><ul>{material.concepts.map(concept => <li key={concept.id}>{isWork ? conceptName(concept) : <Link to={`/profile/concepts/${concept.id}`}>{conceptName(concept)}</Link>}</li>)}</ul></section>
    <div className="material-reading-content">{detail.blocks.map((block, index) => <section key={index} id={`reading-block-${index}`} data-reading-block={index} className="material-reading-block">
      {index === 0 && block.kind === 'heading' && block.text === material.title ? null : <MaterialBlocks blocks={[block]} headingLevel={2} />}
    </section>)}</div>
    <MaterialMiniLessons concepts={material.concepts} locale={material.locale} />
    {!isWork && material.concepts.some(concept => concept.key === 'messaging-mechanisms-acknowledgements') && <section className="material-practice-link"><h2>{t('Mini-lesson')}</h2><Link to="/practice/scenarios/message-ack">{t('Acknowledgements and redelivery: article and practice')}</Link><p>{t('Draft content · preview')}</p></section>}
  </article>
}
