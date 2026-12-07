import { useEffect, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { useAccount } from '../auth/AccountContext'
import { request } from '../api'
import { Button } from '../components/ui/button'
import { date, number, t, useLocale } from '../i18n'
import { useLoad } from '../learning/useLoad'
import { all } from '../learning/api'
import { useConfirmedAction } from './useConfirmedAction'
import { ReportBullet } from './ReportBullet'

type Authorization = { id: string; reviewId: string; modelRecipient: string; state: string; expiresAt: string; concepts: { id: string; name: string }[] }
type Grant = { id: string; modelRecipient: string; expiresAt: string }
type Entry = { conceptId: string; previousValue: number | null; newValue: number | null; state: string; feedback: string; assistance: string; answerAware: boolean }
type Report = { id: string; state: string; digest: string; createdAt: string; appliedAt: string | null; report: { model: string; assessmentPolicy: string; concepts: Entry[]; presentation?: { title: string; summary: string } } | null }
type Value = { conceptId: string; name: string; value: number | null; version: number; reportId: string | null }
const root = '/api/v1/work-knowledge'
const percent = (value: number | null) => value === null ? t('No estimate yet') : number(value, { style: 'percent', maximumFractionDigits: 0 })

export function KnowledgeAuthorizationPanel() {
  useLocale()
  const account = useAccount(), action = useConfirmedAction(), [search, setSearch] = useSearchParams()
  const id = search.get('knowledgeRequest')
  const consent = useLoad(() => id ? request<Authorization>(`${root}/requests/${encodeURIComponent(id)}`, undefined, true) : Promise.resolve(null), `${account.id}:${id}`)
  const grants = useLoad(() => request<{ items: Grant[] }>(`${root}/authorizations`, undefined, true), account.id)
  const [notice, setNotice] = useState('')
  return <section className="work-knowledge-panel" aria-labelledby="knowledge-access-title">
    <h2 id="knowledge-access-title">{t('Review agent access')}</h2>
    {id && (consent.error ? <><p role="alert">{t('This review authorization is unavailable. Start a new request from the agent.')}</p><Button variant="secondary" onClick={consent.reload}>{t('Try again')}</Button></> : !consent.data ? <p role="status">{t('Loading review authorization…')}</p> : <div className="link-request">
      <h3>{t('Authorize current concept values')}</h3><p>{t('Signed in as {email}', { email: account.email })}</p>
      <p>{t('The review agent requests current Work-derived values for these concepts only. Personal history, Practice estimates, answers, and interviews are excluded.')}</p>
      <ul>{consent.data.concepts.map(x => <li key={x.id}>{x.name}</li>)}</ul>
      <p><strong>{t('Model recipient reported by the agent:')}</strong> {consent.data.modelRecipient}</p>
      <p>{t('Current values will be processed by this recipient. Verify it matches the review app you started. This does not send the recipient any Personal history.')}</p>
      <p>{t('Saving a knowledge report requires a separate preview and confirmation. Access expires after 30 minutes or when revoked or unlinked.')}</p>
      {consent.data.state === 'Pending' ? <div className="link-actions">{[true, false].map(approve => <Button key={String(approve)} variant={approve ? 'default' : 'secondary'} disabled={action.busy} onClick={() => void action.run(async () => {
        await request(`${root}/requests/${id}`, { method: 'POST', body: JSON.stringify({ approve }) }, true)
        search.delete('knowledgeRequest'); setSearch(search, { replace: true }); grants.reload(); setNotice(approve ? 'Review access authorized. Return to the agent.' : 'Review access declined.')
      })}>{t(approve ? 'Authorize concept values' : 'Decline')}</Button>)}</div> : <p>{t('This authorization request has already been decided.')}</p>}
    </div>)}
    {grants.error ? <><p role="alert">{t('Could not load review access.')}</p><Button variant="secondary" onClick={grants.reload}>{t('Try again')}</Button></> : grants.data && <>
      {!(grants.data.items ?? []).length && !id && <p>{t('No active review access. Start a knowledge connection from the review agent.')}</p>}
      <ul className="knowledge-result-list">{(grants.data.items ?? []).map(x => <li key={x.id}><strong>{x.modelRecipient}</strong><p>{t('Expires {time}', { time: date(x.expiresAt, { hour: '2-digit', minute: '2-digit' }) })}</p>
        <Button variant="secondary" disabled={action.busy} onClick={() => void action.run(async () => { await request(`${root}/authorizations/${x.id}`, { method: 'DELETE' }, true); grants.reload() })}>{t('Revoke review access')}</Button></li>)}</ul>
    </>}
    {notice && <p role="status">{t(notice)}</p>}{action.error && <p role="alert">{action.error}</p>}{action.confirmation}
  </section>
}

export function WorkKnowledgePanel({ concepts }: { concepts: { id: string; name: string }[] }) {
  useLocale()
  const account = useAccount(), action = useConfirmedAction()
  const [search] = useSearchParams()
  const [deletion, setDeletion] = useState<{ id: string; count: number; digest: string } | null>(null)
  const [notice, setNotice] = useState('')
  const state = useLoad(async () => {
    const [values, reports] = await Promise.all([request<{ items: Value[] }>(`${root}/values`, undefined, true), all<Report>('work-knowledge/reports')])
    return { values: values.items ?? [], reports }
  }, `${account.id}:${search.get('knowledgeReport') ?? ''}`)
  useEffect(() => {
    const report = search.get('knowledgeReport')
    if (report && state.data) document.getElementById(`private-report-${report}`)?.scrollIntoView({ block: 'start' })
  }, [search, state.data])
  const names = new Map(concepts.map(x => [x.id, x.name]))
  function updated() { state.reload(); window.dispatchEvent(new Event('sensei-profile-updated')) }
  const suggestions = (state.data?.values ?? []).filter(x => x.value !== null).sort((a, b) => a.value! - b.value!).slice(0, 3)
  async function previewDeletion(id: string) {
    try { const p = await request<{ count: number; digest: string }>(`${root}/reports/${id}/deletion`, undefined, true); setDeletion({ id, ...p }) }
    catch { action.setError(t('Could not preview deletion. Reload and try again.')) }
  }
  return <section id="retained-work-knowledge" className="work-knowledge-panel" aria-labelledby="work-knowledge-title">
    <h2 id="work-knowledge-title">{t('Work-derived estimates')}</h2>
    <p>{t('Reported by the review agent and saved with confirmation. These values are separate from Practice estimates and are not shown in the lead report.')}</p>
    <Button variant="ghost" onClick={state.reload}>{t('Refresh Work results')}</Button>
    {state.error ? <><p role="alert">{t('Could not load Work-derived knowledge.')}</p><Button variant="secondary" onClick={state.reload}>{t('Try again')}</Button></> : !state.data ? <p role="status">{t('Loading Work-derived knowledge…')}</p> : <>
      {!state.data.values.length && <p>{t('No Work-derived estimates saved.')}</p>}
      <ul className="knowledge-result-list">{state.data.values.map(x => <li key={x.conceptId}><div className="knowledge-result-heading">{x.reportId ? <a href={`#private-report-${x.reportId}`}>{x.name}</a> : <span>{x.name}</span>}<strong className="knowledge-values">{percent(x.value)}</strong></div></li>)}</ul>
      {suggestions.length > 0 && <div><h3>{t('Practice from Work results')}</h3><ul>{suggestions.map(x => <li key={x.conceptId}><Link to={`/practice/session-setup?conceptId=${x.conceptId}`}>{x.name}</Link></li>)}</ul><p>{t('Suggested from the lowest available Work-derived estimates. Practice results stay separate.')}</p></div>}
      <h3>{t('Private knowledge reports')}</h3>
      {!state.data.reports.length && <p>{t('No private knowledge reports received.')}</p>}
      {state.data.reports.map(row => <article className="knowledge-report" id={`private-report-${row.id}`} key={row.id}>
        <header><h4>{date(row.createdAt, { year: 'numeric', month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit' })}</h4><span>{t({ Pending: 'Awaiting confirmation', Applied: 'Saved to Personal', Superseded: 'Replaced assessment', Invalidated: 'Invalidated assessment' }[row.state] ?? row.state)}</span></header>
        {row.report && <>{row.report.presentation && <ReportBullet presentation={row.report.presentation} ownProject={row.report.assessmentPolicy === 'own-project-experience-v2'} />}<p className="knowledge-metadata">{t('Agent-reported assessment')} · {row.report.model} · {row.report.assessmentPolicy}</p>
          <ul className="knowledge-result-list">{row.report.concepts.map(x => <li key={x.conceptId}><div className="knowledge-result-heading"><strong>{names.get(x.conceptId) ?? t('Concept')}</strong><span className="knowledge-values">{percent(x.previousValue)} → {percent(x.newValue)}</span></div>
            <p>{x.feedback}</p><p className="knowledge-metadata">{t({ None: 'No assistance reported', HintUsed: 'Hint used', AnswerReviewed: 'Answer reviewed', ModelAssisted: 'Model assistance used', AssistanceUsed: 'Assistance used', Unspecified: 'Assistance not specified' }[x.assistance])}{x.answerAware && <> · {t('Answer was available')}</>}</p></li>)}</ul>
          {row.state === 'Pending' && <p>{t('This saves all listed permitted results, including decreases. The lead report stays unchanged.')}</p>}
          <div className="link-actions">{row.state === 'Pending' && <Button disabled={action.busy} onClick={() => void action.run(async () => {
            await request(`${root}/reports/${row.id}/apply`, { method: 'POST', body: JSON.stringify({ digest: row.digest }) }, true); updated(); setNotice('Knowledge values saved to Personal.')
          })}>{t('Confirm and save to Personal')}</Button>}
            <Button variant="secondary" disabled={action.busy} onClick={() => void previewDeletion(row.id)}>{t(row.state === 'Pending' ? 'Decline this report' : 'Delete this assessment')}</Button></div>
        </>}
      </article>)}
    </>}
    {deletion && <div className="link-confirmation"><h3>{t('Delete knowledge assessment?')}</h3><p>{t('This deletes the selected assessment and invalidates dependent Work assessments. Affected reports: {count}. Work values return to the last valid state. Practice and the lead report stay unchanged.', { count: number(deletion.count) })}</p><div className="link-actions">
      <Button disabled={action.busy} onClick={() => void action.run(async () => { await request(`${root}/reports/${deletion.id}/withdraw`, { method: 'POST', body: JSON.stringify({ digest: deletion.digest }) }, true); setDeletion(null); updated(); setNotice('Knowledge assessment deleted.') })}>{t('Delete assessment')}</Button>
      <Button variant="ghost" disabled={action.busy} onClick={() => setDeletion(null)}>{t('Cancel')}</Button></div></div>}
    {notice && <p role="status">{t(notice)}</p>}{action.error && <p role="alert">{action.error}</p>}{action.confirmation}
  </section>
}
