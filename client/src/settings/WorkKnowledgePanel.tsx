import { Badge } from '../components/ui/badge'
import { Card } from '../components/ui/card'
import { ContextHelp } from '../components/ContextHelp'
import { AlertDialog, AlertDialogContent, AlertDialogTitle, AlertDialogDescription, AlertDialogFooter } from '../components/ui/alert-dialog'
import { LoadingState } from '../components/ui/loading'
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
type Entry = { conceptId: string; previousValue: number | null; newValue: number | null; state: string; feedback: string; assistance: string; answerAware: boolean; evidence?: { kind: string; result: string; assistance: string; answerAware: boolean; freshCase: boolean }[] }
type Report = { application?: { estimatesWillApply: boolean; digest: string } | null; id: string; state: string; digest: string; createdAt: string; appliedAt: string | null; report: { activities?: { kind: string; result: string }[]; assessedAt?: string; model: string; assessmentPolicy: string; concepts: Entry[]; presentation?: { title: string; summary: string } } | null }
type Value = { observed?: boolean; observationReportIds?: string[]; conceptId: string; name: string; value: number | null; version: number; reportId: string | null }
const factLabel = (kind: string) => t(({ TechnologyObserved: 'Technology observed', ExplanationReceived: 'Explanation received', CorrectionReported: 'Correction reported', FindingRejected: 'Finding disputed', ModelAssistance: 'Model or hint assistance', UnderstandingAssessed: 'Understanding assessed', IndependentApplication: 'Independent application reported' } as Record<string, string>)[kind] ?? 'Evidence')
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
    {id && (consent.error ? <><p role="alert">{t('This review authorization is unavailable. Start a new request from the agent.')}</p><Button variant="secondary" onClick={consent.reload}>{t('Try again')}</Button></> : !consent.data ? <LoadingState label={t('Loading review authorization…')} layout="form" /> : <div className="link-request">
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
  const suggestions = (state.data?.values ?? []).filter(x => x.value !== null || x.observed).sort((a, b) => (a.value ?? -1) - (b.value ?? -1)).slice(0, 3)
  async function previewDeletion(id: string) {
    try { const p = await request<{ count: number; digest: string }>(`${root}/reports/${id}/deletion`, undefined, true); setDeletion({ id, ...p }) }
    catch { action.setError(t('Could not preview deletion. Reload and try again.')) }
  }
  return <section id="retained-work-knowledge" className="work-knowledge-panel" aria-labelledby="work-knowledge-title">
    <header className="personal-result-header"><div className="context-help-heading"><h2 id="work-knowledge-title">{t('Work-derived estimates')}</h2><ContextHelp subject={t('Work-derived estimates')}>{t('Reported by the review agent and saved with confirmation. These values are separate from Practice estimates and are not shown in the lead report.')}</ContextHelp></div><Button variant="ghost" onClick={state.reload}>{t('Refresh Work results')}</Button></header>
    {state.error ? <><p role="alert">{t('Could not load Work-derived knowledge.')}</p><Button variant="secondary" onClick={state.reload}>{t('Try again')}</Button></> : !state.data ? <LoadingState label={t('Loading Work-derived knowledge…')} layout="form" /> : <>
      {!state.data.values.length && <p>{t('No Work-derived estimates saved.')}</p>}
      <ul className="knowledge-result-list">{state.data.values.map(x => <li key={x.conceptId}><div className="knowledge-result-heading">{x.reportId ? <a href={`#private-report-${x.reportId}`}>{x.name}</a> : <span>{x.name}</span>}<strong className="knowledge-values">{x.observed && x.value === null ? t('Observed in Work; not assessed') : percent(x.value)}</strong></div></li>)}</ul>
      {suggestions.length > 0 && <div><h3>{t('Practice from Work results')}</h3><ul>{suggestions.map(x => <li key={x.conceptId}><Link to={`/practice/session-setup?conceptId=${x.conceptId}`}>{x.name}</Link></li>)}</ul></div>}
      <div className="context-help-heading"><h3>{t('Private knowledge reports')}</h3><ContextHelp subject={t('Private knowledge reports')}>{t('Reports already received here can be confirmed after Work access ends.')}</ContextHelp></div>
      {!state.data.reports.length && <p>{t('No private knowledge reports received.')}</p>}
      {state.data.reports.map(row => <Card role="article" className="knowledge-report" id={`private-report-${row.id}`} key={row.id}>
        <header><h4>{t('Received in Personal')} · {date(row.createdAt, { year: 'numeric', month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit' })}</h4><Badge variant={row.state === 'Pending' ? 'default' : 'secondary'}>{t({ Pending: 'Awaiting confirmation', Applied: 'Saved to Personal', HistoryOnly: 'Saved as history; estimates unchanged', Superseded: 'Replaced assessment', Invalidated: 'Invalidated assessment' }[row.state] ?? row.state)}</Badge></header>
        {row.report && <><p className="knowledge-metadata">{row.report.assessedAt && <>{t('Assessed on Work device')}: {date(row.report.assessedAt)} </>}{row.appliedAt && <>{t('Confirmed in Personal')}: {date(row.appliedAt)}</>}</p>{row.report.activities && <ul className="knowledge-metadata" aria-label={t('Reported Work activities')}>{row.report.activities.map((fact, i) => <li key={i}>{factLabel(fact.kind)} · {t('Outcome unknown')}</li>)}</ul>}{row.report.presentation && <ReportBullet presentation={row.report.presentation} ownProject={row.report.assessmentPolicy === 'own-project-experience-v2'} />}<p className="knowledge-metadata">{t('Agent-reported assessment')} · {row.report.model} · {row.report.assessmentPolicy}</p>
          {row.state === 'HistoryOnly' && <p>{t('Proposed values were not applied. Current estimates are unchanged.')}</p>}<ul className="knowledge-result-list">{row.report.concepts.map(x => <li key={x.conceptId}><div className="knowledge-result-heading"><strong>{names.get(x.conceptId) ?? t('Concept')}</strong><span className="knowledge-values">{percent(x.previousValue)} → {percent(x.newValue)}</span></div>
            <p>{x.feedback}</p>{x.evidence && <ul className="knowledge-metadata" aria-label={t('Evidence')} >{x.evidence.map((fact, i) => <li key={i}>{factLabel(fact.kind)} · {t({ Correct: 'Correct answer', Partial: 'Partially correct answer', Incorrect: 'Incorrect answer', Unassessed: 'Unassessed', Observed: 'Observation recorded', Unknown: 'Outcome unknown' }[fact.result] ?? 'Outcome unknown')}{fact.freshCase && <> · {t('Fresh case')}</>}{fact.kind === 'UnderstandingAssessed' && <> · {t(fact.assistance === 'None' ? 'No assistance reported' : 'Assistance used')}{fact.answerAware && <> · {t('Answer was available')}</>}</>}</li>)}</ul>}<p className="knowledge-metadata">{t({ None: 'No assistance reported', HintUsed: 'Hint used', AnswerReviewed: 'Answer reviewed', ModelAssisted: 'Model assistance used', AssistanceUsed: 'Assistance used', Unspecified: 'Assistance not specified' }[x.assistance])}{x.answerAware && <> · {t('Answer was available')}</>}</p></li>)}</ul>
          {row.state === 'Pending' && <p>{t(row.application?.estimatesWillApply === false ? 'Current estimates have changed. This saves the report to history without changing current estimates.' : 'This saves all listed permitted results, including decreases. The lead report stays unchanged.')}</p>}
          <div className="link-actions">{row.state === 'Pending' && <Button disabled={action.busy} onClick={() => void action.run(async () => {
            try { await request(`${root}/reports/${row.id}/apply`, { method: 'POST', body: JSON.stringify({ digest: row.digest, applicationDigest: row.application?.digest }) }, true); updated(); setNotice(row.application?.estimatesWillApply === false ? 'Report saved to history. Current estimates are unchanged.' : 'Knowledge values saved to Personal.') } catch (error) { updated(); throw error }
          })}>{t('Confirm and save to Personal')}</Button>}
            <Button variant="destructive" disabled={action.busy} onClick={() => void previewDeletion(row.id)}>{t(row.state === 'Pending' ? 'Decline this report' : 'Delete this assessment')}</Button></div>
        </>}
      </Card>)}
    </>}
    {deletion && <AlertDialog open onOpenChange={open => { if (!open && !action.busy && !action.confirmation) setDeletion(null) }}><AlertDialogContent className="link-confirmation personal-delete"><AlertDialogTitle>{t('Delete knowledge assessment?')}</AlertDialogTitle><AlertDialogDescription>{t('This deletes the selected assessment and invalidates dependent Work assessments. Affected reports: {count}. Work values return to the last valid state. Practice and the lead report stay unchanged.', { count: number(deletion.count) })}</AlertDialogDescription>
      {action.error && <p role="alert">{action.error}</p>}
      {action.confirmation ?? <AlertDialogFooter>
      <Button variant="destructive" disabled={action.busy} onClick={() => void action.run(async () => { await request(`${root}/reports/${deletion.id}/withdraw`, { method: 'POST', body: JSON.stringify({ digest: deletion.digest }) }, true); setDeletion(null); updated(); setNotice('Knowledge assessment deleted.') })}>{t('Delete assessment')}</Button>
      <Button variant="ghost" disabled={action.busy} onClick={() => setDeletion(null)}>{t('Cancel')}</Button></AlertDialogFooter>}
    </AlertDialogContent></AlertDialog>}
    {notice && <p role="status">{t(notice)}</p>}{!deletion && action.error && <p role="alert">{action.error}</p>}{!deletion && action.confirmation}
  </section>
}
