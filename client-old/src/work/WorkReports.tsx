import { useCallback, useEffect, useRef, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { ApiError, getOwnerId, request } from '../api'
import { useLoad } from '../learning/useLoad'
import type { ReactNode } from 'react'
import type { PageEnvelope } from '../types'
import { date, number, t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { CompanySection } from './CompanyControls'
import { useLiveProject } from './useLiveProject'

type Summary = { id: string; title: string; summary: string; mode?: string; contextAccess?: string }
type Detail = Summary & { contextWarningAccepted?: boolean; externalContext?: { approvedAt: string; sources: { url: string; title: string; author: string; revision: string; fetchedAt: string; text: string; limitations: string[] }[] } | null; organizationId?: string; projectId?: string; repositoryId?: string; checkRevision?: number; fingerprint?: string; authorName?: string; authorActive?: boolean; submittedAt?: string; completedAt?: string | null; sendingConfirmedAt?: string | null; detailsExpireAt?: string; detailsExpired?: boolean; model?: string; assisted?: boolean; answerAware?: boolean; review?: { revision?: number; rulesRevision?: number; limitations: string[]; findings: { id: string; path: string; sourceLine: number; severity: string; confidence: string; message: string; reason: string; suggestedAction: string; resolution: string; explanation: string; limitations: string[] }[] } | null; questions?: { id: string; prompt: string; answer: string; score: number | null; feedback: string; criterion: string }[] | null }

const accessDenied = (error: unknown) => error instanceof ApiError && [401, 403, 404, 409].includes(error.status)

function ReportList({ root, selected, select, children }: { root: string; selected: string; select: (id: string) => void; children: (selectedInList: boolean) => ReactNode }) {
  const page = (cursor?: string, signal?: AbortSignal) => request<PageEnvelope<Summary>>(
    `/api/v1/${root}?limit=25${cursor ? '&cursor=' + encodeURIComponent(cursor) : ''}`, { signal }, true)
  const first = useLoad(() => page().catch((error: unknown) => {
    if (accessDenied(error)) return null
    throw error
  }), root)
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
      if (!controller.signal.aborted) setExtra(prior => ({ items: [...(prior?.items ?? []), ...next.items], nextCursor: next.nextCursor }))
    } catch (e) {
      if (!controller.signal.aborted) setError(e instanceof ApiError && e.status === 400 && e.code === 'invalid_cursor' ? 'reload'
        : accessDenied(e) ? 'denied' : 'retry')
    } finally {
      pending.current = null
      if (!controller.signal.aborted) setLoading(false)
    }
  }
  const denied = first.data === null || error === 'denied'
  if (first.error || denied) return <><p role="alert">{t('Could not load check reports. Refresh and try again.')}</p>{!denied && children(false)}</>
  if (!first.data) return <p role="status">{t('Loading reports:')}</p>
  const rows = [...first.data.items, ...(extra?.items ?? [])]
  return <>
    {!rows.length ? <p>{t('No check reports in this project.')}</p> : <ul className="report-list">
      {rows.map(row => <li key={row.id}><h3><button className="company-project-link" aria-expanded={selected === row.id} onClick={() => select(selected === row.id ? '' : row.id)}>{row.contextAccess ? t('GitLab context unavailable') : row.title}</button></h3>{selected !== row.id && <>{row.mode === 'HOTFIX' && <strong>{t('HOTFIX / unchecked')}</strong>}<p>{row.summary}</p></>}</li>)}
    </ul>}
    {error === 'reload' && <p role="alert">{t('Refresh reports to continue loading the list.')}</p>}
    {error === 'retry' && <p role="alert">{t('Could not load more reports. Try again.')}</p>}
    {cursor && error !== 'reload' && <Button variant="ghost" disabled={loading} onClick={more}>{t('Load more reports')}</Button>}
    {children(rows.some(row => row.id === selected))}
  </>
}

export function RecentWorkReports({ company, project, toReport }: { company: string; project: string; toReport: (id: string) => string }) {
  useLocale()
  const path = `/api/v1/organizations/${company}/projects/${project}/reports?limit=3`
  const load = useCallback(() => request<PageEnvelope<Summary>>(path, undefined, true), [path])
  const recent = useLiveProject(load, JSON.stringify([getOwnerId(), path]))
  return <section aria-label={t('Recent reviews')}>
    <h3>{t('Recent reviews')}</h3>
    {recent.checking ? <p role="status">{t('Loading reports:')}</p> : recent.error ? <p>{t('Could not load check reports. Refresh and try again.')}</p>
      : !recent.data?.items?.length ? <p>{t('No check reports in this project.')}</p>
        : <ul className="company-rows work-recent-reviews">{recent.data.items.slice(0, 3).map(report => <li key={report.id}>
          <Link to={toReport(report.id)}>{report.contextAccess ? t('GitLab context unavailable') : report.title}</Link>
          {report.mode === 'HOTFIX' && <span className="work-status-tag">{t('HOTFIX / unchecked')}</span>}
        </li>)}</ul>}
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
  return <CompanySection title="Check reports">
    <Button variant="ghost" onClick={reload}>{t('Refresh reports')}</Button>
    <ReportList key={JSON.stringify([getOwnerId(), root, revision])} root={root} selected={selected} select={setSelected}>{selectedInList => selected && (detail.error ? <p role="alert">{t('This report is unavailable. Refresh reports to check access.')}</p> : !report ? <p role="status">{t('Loading reports…')}</p> : <article className="report-detail" aria-label={report.contextAccess ? t('GitLab context unavailable') : report.title}>
      {report.contextAccess && <p role="status">{t(report.contextAccess === 'Unavailable' ? 'Could not verify GitLab source access. Try refreshing reports again.' : 'This report uses restricted GitLab context. Connect GitLab and check source access, then refresh reports.')}</p>}
      {!selectedInList && <h3>{report.title}</h3>}<p className="report-prose">{report.summary}</p>
      {report.mode === 'HOTFIX' && <p><strong>{t('HOTFIX / unchecked')}</strong> · {t('Code review and questionnaire were bypassed for this HOTFIX.')}</p>}
      {report.submittedAt && <>
        <p>{report.authorName}{report.authorActive === false && <> · {t('Former Work account')}</>}</p>
        <dl className="report-metadata"><dt>{t('Developer-reported completion')}</dt><dd>{report.completedAt ? date(report.completedAt) : t('Not recorded')}</dd><dt>{t('Developer-reported sending confirmation')}</dt><dd>{report.sendingConfirmedAt ? date(report.sendingConfirmedAt) : t('Not recorded')}</dd><dt>{t('Received by server')}</dt><dd>{date(report.submittedAt)}</dd></dl>{report.mode === 'Reviewed' && <p>{t('Code review and completed questionnaire')}</p>}
        {report.fingerprint && <details><summary>{t('Submission attributes')}</summary><dl className="report-metadata">
          <dt>{t('Company ID')}</dt><dd>{report.organizationId}</dd><dt>{t('Project ID')}</dt><dd>{report.projectId}</dd><dt>{t('Repository ID')}</dt><dd>{report.repositoryId}</dd>
          <dt>{t('Check revision')}</dt><dd>{report.checkRevision}</dd><dt>{t('Staged fingerprint')}</dt><dd><code>{report.fingerprint}</code></dd>
          {report.review && <><dt>{t('Review revision')}</dt><dd>{report.review.revision}</dd><dt>{t('Project rules revision')}</dt><dd>{report.review.rulesRevision}</dd></>}
        </dl></details>}
        {report.mode !== 'HOTFIX' && <><p>{t('AI assessment reported by the agent. Limited to the questions in this check.')} {report.model}</p>
        <p>{t(report.assisted ? 'Assistance used' : 'No assistance reported')}{report.answerAware && <> · {t('Answer previously reviewed')}</>}</p></>}
        {report.externalContext && <section className="report-context"><h4>{t('Approved task context')}</h4><p>{t('The report preserves the approved source text. GitLab may now contain a newer version.')}</p>
          {report.contextWarningAccepted && <p>{t('Sending was confirmed for this historical snapshot.')}</p>}
          {report.externalContext.sources.map((source, i) => <details key={i}><summary>{source.title}</summary><a href={source.url} target="_blank" rel="noreferrer">{t('Open source in GitLab')}</a><p>{source.author || t('Author unavailable')} · {t('Source version')}: {source.revision}</p><p>{t('Fetched at')}: {date(source.fetchedAt)}</p><pre className="report-context-text">{source.text}</pre>{!!source.limitations.length && <p>{t('Source coverage is limited. Only selected text is included.')}</p>}</details>)}
        </section>}
        {report.review && <section><h4>{t('Unresolved review findings')}</h4><p>{t('Review reported by the agent. Findings are model suggestions.')}</p>
            {!report.review.findings.length && <p>{t('No unresolved findings were submitted.')}</p>}
            {!!report.review.limitations.length && <details open><summary>{t('Review limitations')}</summary><ul>{report.review.limitations.map((x, i) => <li key={i}>{x}</li>)}</ul></details>}
            {report.review.findings.map(f => <section className="report-question" key={f.id}><h5>{f.message}</h5><p>{t(f.severity === 'High' ? 'High severity' : f.severity === 'Medium' ? 'Medium severity' : f.severity === 'Low' ? 'Low severity' : 'Information')} · {t(f.confidence === 'High' ? 'High confidence' : f.confidence === 'Medium' ? 'Medium confidence' : 'Low confidence')}</p><code>{f.path} · {t('Preview line')} {f.sourceLine}</code><p className="report-prose">{f.reason}</p><h5>{t('Suggested action')}</h5><p className="report-prose">{f.suggestedAction}</p>{!!f.limitations.length && <ul>{f.limitations.map((x, i) => <li key={i}>{x}</li>)}</ul>}<strong>{t(f.resolution === 'Disputed' ? 'Disputed' : 'Left unchanged')}</strong><h5>{t('Developer explanation')}</h5><p className="report-prose">{f.explanation}</p></section>)}
        </section>}
        {report.mode !== 'HOTFIX' && (report.detailsExpired ? <p>{t(report.mode === 'Reviewed' ? 'The report details have expired. The summary remains available.' : 'The retention period for questions and answers has ended. The summary remains available.')}</p> : <>
          {report.detailsExpireAt && <p>{t('Questions and answers available until {time}', { time: date(report.detailsExpireAt) })}</p>}
          {report.questions?.map(q => <section className="report-question" key={q.id}>
            <h4>{q.prompt}</h4><strong>{q.score === null ? t('Unassessed') : number(q.score, { style: 'percent', maximumFractionDigits: 0 })}</strong>
            <h5>{t('Final answer')}</h5><p className="report-prose">{q.answer}</p>
            <h5>{t('AI feedback')}</h5><p className="report-prose">{q.feedback}</p>
            <details><summary>{t('Assessment criterion')}</summary><p className="report-prose">{q.criterion}</p></details>
          </section>)}
        </>)}
      </>}
    </article>)}</ReportList>
  </CompanySection>
}
