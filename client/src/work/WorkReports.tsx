import { LoadingState, Spinner } from '../components/ui/loading'
import { RefreshCw, ListChecks, FileText, ShieldAlert, Zap, ChevronRight } from 'lucide-react'
import './project-v2.css'
import { useCallback, useEffect, useRef, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { ApiError, getOwnerId, request } from '../api'
import { useLoad } from '../learning/useLoad'
import type { ReactNode } from 'react'
import type { PageEnvelope } from '../types'
import { t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { Card, CardHeader, CardContent } from '../components/ui/card'
import { Badge } from '../components/ui/badge'
import { useLiveProject } from './useLiveProject'

import { ReportReader, type Summary, type Detail, type ReadingState } from './ReportReader'
import './report-reader.css'



const accessDenied = (error: unknown) => error instanceof ApiError && [401, 403, 404, 409].includes(error.status)

function ReviewCard({row, href, selected=false, toggle}: {row:Summary; href?:string; selected?:boolean; toggle?:()=>void}) {
  const restricted = !!row.contextAccess, hotfix = row.mode === 'HOTFIX'
  const title = restricted ? t('GitLab context unavailable') : row.title
  const Icon = restricted ? ShieldAlert : hotfix ? Zap : FileText
  const label = <><Icon aria-hidden="true" size={17}/><span>{title}</span><ChevronRight aria-hidden="true" size={16}/></>
  return <Card className="review-tile" data-selected={selected} data-mode={restricted?"restricted":hotfix?"hotfix":"reviewed"}>
    <CardHeader>
      {href ? <Link className="review-tile-open" to={href}>{label}</Link> :
        <button type="button" className="review-tile-open" aria-expanded={selected}
          aria-controls={selected ? 'project-v2-report-detail' : undefined} onClick={toggle}>{label}</button>}
    </CardHeader>
    {!restricted && row.summary && <CardContent><p>{row.summary}</p></CardContent>}
    {!restricted && row.mode==='Reviewed' && <Badge variant="outline">{t('Technical review')}</Badge>}
    {hotfix && !restricted && <Badge variant="outline">{t('HOTFIX / unchecked')}</Badge>}
  </Card>
}

function ReportList({ root, selected, select, children, depth }: { depth:{current:number}; root: string; selected: string; select: (id: string) => void; children: ReactNode }) {
  const page = (cursor?: string, signal?: AbortSignal) => request<PageEnvelope<Summary>>(
    `/api/v1/${root}?limit=25${cursor ? '&cursor=' + encodeURIComponent(cursor) : ''}`, { signal }, true)
  // Restore depth, never old authorized rows or old cursors. Follow the fresh server chain.
  const first = useLoad(async () => {
    try {
      let result=await page()
      const seen=new Set<string>()
      for(let n=1;n<depth.current && result.nextCursor && !seen.has(result.nextCursor);n++){
        seen.add(result.nextCursor)
        const next=await page(result.nextCursor)
        result={items:[...result.items,...next.items],nextCursor:next.nextCursor}
      }
      return result
    } catch(error) { if(accessDenied(error))return null;throw error }
  },root)
  const [extra, setExtra] = useState<PageEnvelope<Summary> | null>(null)
  const [error, setError] = useState<'' | 'retry' | 'reload' | 'denied'>('')
  const [loading, setLoading] = useState(false)
  const pending = useRef<AbortController | null>(null)
  useEffect(() => () => pending.current?.abort(), [])
  const cursor = extra ? extra.nextCursor : first.data?.nextCursor
  const more = async () => {
    if (!cursor || pending.current) return
    const controller = new AbortController()
    pending.current = controller; setLoading(true); setError('')
    try {
      const next = await page(cursor, controller.signal)
      if (!controller.signal.aborted) {depth.current++; setExtra(prior => ({ items: [...(prior?.items ?? []), ...next.items], nextCursor: next.nextCursor }))}
    } catch (e) {
      if (!controller.signal.aborted) setError(e instanceof ApiError && e.status === 400 && e.code === 'invalid_cursor' ? 'reload'
        : accessDenied(e) ? 'denied' : 'retry')
    } finally {
      pending.current = null
      if (!controller.signal.aborted) setLoading(false)
    }
  }
  const denied = first.data === null || error === 'denied'
  if (first.error || denied) return <><p role="alert">{t('Could not load check reports. Refresh and try again.')}</p></>
  if (!first.data) return <LoadingState label={t('Loading reports:')} layout="cards" />
  const rows = [...first.data.items, ...(extra?.items ?? [])]
  return <div className={'project-v2-review-layout' + (selected ? ' project-v2-review-layout--selected' : '')}>
    <div className="project-v2-review-index">
    {!rows.length ? <p>{t('No check reports in this project.')}</p> : <ul className="review-tile-grid">
      {rows.map(row => <li key={row.id}><ReviewCard row={row} selected={selected===row.id} toggle={()=>select(selected===row.id?'':row.id)}/></li>)}
    </ul>}
    {error === 'reload' && <p role="alert">{t('Refresh reports to continue loading the list.')}</p>}
    {error === 'retry' && <p role="alert">{t('Could not load more reports. Try again.')}</p>}
    {cursor && error !== 'reload' && <Button variant="ghost" disabled={loading} aria-busy={loading} onClick={more}>{loading && <Spinner data-icon="inline-start" />}{t('Load more reports')}</Button>}
    </div>
    {selected && <div id="project-v2-report-detail" className="project-v2-review-current">{children}</div>}
  </div>
}

export function RecentWorkReports({ company, project, toReport }: { company: string; project: string; toReport: (id: string) => string }) {
  useLocale()
  const path = `/api/v1/organizations/${company}/projects/${project}/reports?limit=3`
  const load = useCallback(() => request<PageEnvelope<Summary>>(path, undefined, true), [path])
  const recent = useLiveProject(load, JSON.stringify([getOwnerId(), path]))
  return <section className="project-v2-recent" aria-label={t('Recent reviews')}>
    <h3 className="project-v2-subheading"><ListChecks size={18} aria-hidden="true" />{t('Recent reviews')}</h3>
    {recent.checking ? <LoadingState className={recent.data ? 'spp-quiet' : undefined} label={t('Loading reports:')} layout="cards" /> : recent.error ? <p>{t('Could not load check reports. Refresh and try again.')}</p>
      : !recent.data?.items?.length ? <p>{t('No check reports in this project.')}</p>
        : <ul className="review-tile-grid">{recent.data.items.slice(0, 3).map(row => <li key={row.id}><ReviewCard row={row} href={toReport(row.id)}/></li>)}</ul>}
  </section>
}

export function WorkReports({ company, project }: { company: string; project: string }) {
  useLocale()
  const root = `organizations/${company}/projects/${project}/reports`
  const [search, setSearch] = useSearchParams()
  const selected = search.get('report') ?? ''
  function setSelected(id: string) {
    const next = new URLSearchParams(search)
    next.set('project', project)
    next.set('section', 'reviews')
    if (id) next.set('report', id)
    else next.delete('report')
    setSearch(next)
  }
  const depth=useRef(1)
  const [reader, setReader] = useState<{key:string; view:ReadingState}>({key:'',view:{}})
  const readerKey = JSON.stringify([getOwnerId(),root,selected])
  const view = reader.key === readerKey ? reader.view : {}
  function change(next:ReadingState) {
    setReader(previous => ({key:readerKey,view:{...(previous.key===readerKey ? previous.view : {}),...next}}))
  }
  const [revision, setRevision] = useState(0)
  const reload = useCallback(() => setRevision(value => value + 1), [])
  const detail = useLoad(() => selected ? request<Detail>(`/api/v1/${root}/${selected}`, undefined, true) : Promise.resolve(null), JSON.stringify([getOwnerId(), root, selected, revision]))
  useEffect(() => {
    const refresh = () => { if (document.visibilityState === 'visible') reload() }
    window.addEventListener('focus', refresh); document.addEventListener('visibilitychange', refresh)
    const timer = setInterval(refresh, 60_000)
    return () => { window.removeEventListener('focus', refresh); document.removeEventListener('visibilitychange', refresh); clearInterval(timer) }
  }, [reload])
  const report = !detail.error ? detail.data : null
  useEffect(() => {
    if (!report?.detailsExpireAt || report.detailsExpired) return
    const remaining = new Date(report.detailsExpireAt).getTime() - Date.now()
    if (remaining <= 0 || remaining > 2_147_000_000) return
    const timer = setTimeout(reload, remaining + 10)
    return () => clearTimeout(timer)
  }, [report, reload])
  return <section className={revision ? "project-v2-reports spp-quiet" : "project-v2-reports"} aria-labelledby="project-v2-reports-title">
    <header className="project-v2-toolbar spp-enter"><h2 id="project-v2-reports-title">{t('Check reports')}</h2>
      <Button variant="ghost" onClick={()=>{depth.current=1;reload()}}><RefreshCw size={16} aria-hidden="true" />{t('Refresh reports')}</Button>
    </header>
    <ReportList depth={depth} key={JSON.stringify([getOwnerId(), root, revision])} root={root} selected={selected} select={setSelected}>
      {selected && (detail.error ? <p role="alert">{t('This report is unavailable. Refresh reports to check access.')}</p>
        : !report ? <LoadingState label={t('Loading reports:')} layout="detail" />
        : <ReportReader report={report} view={view} change={change}/>)}
    </ReportList>
  </section>
}
