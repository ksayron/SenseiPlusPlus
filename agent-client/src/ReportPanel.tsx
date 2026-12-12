import { ContextHelp } from './ContextHelp'
import { useEffect, useRef, useState } from 'react'
import { Copy, FileText, Send } from 'lucide-react'
import * as api from './api'
import type { Quiz, Profile } from './api'
import { ExternalContextView } from './ExternalContextPicker'
import type { ExternalContextSnapshot } from './api'
import en from './i18n/en.json'
import { WorkReportAttributes } from './WorkReportAttributes'

type Presentation = { title: string; summary: string }
type Update = { evidence?: { kind: string; result: string; freshCase: boolean; assistance: string; answerAware: boolean }[]; conceptId: string; previousValue: number | null; newValue: number | null; feedback: string; state: string; assistance: string; answerAware: boolean }
type Knowledge = { activities?: { kind: string; result: string }[]; id: string; presentation?: Presentation; concepts: Update[]; model: string }
type Reports = { delivery?: { state: string; confirmedAt: string | null; error: string | null } | null; draft: null | { version: number; work: Presentation; personal: Presentation; workAttempted: boolean; personalAttempted: boolean; workReceipt: { path: string } | null; conceptNames?: Record<string, string> }; personalImport: unknown; personalUpdates: Update[] | null; authorized: boolean; authorizationUrl: string | null; authorizationExpiresAt: string | null; privateReport: Knowledge | null; privateDigest: string | null; privateReceipt: { id: string; state: string } | null }
type Preview = { contextFreshness?: { changed: boolean } | null; digest: string; payload: { externalContext?: ExternalContextSnapshot | null; presentation: Presentation; model: string; completedAt: string; assisted: boolean; answerAware?: boolean; mode?: string; organizationId?: string; projectId?: string; repositoryId?: string; fingerprint?: string; checkRevision?: number; review?: { revision?: number; rulesRevision?: number; limitations: string[]; findings: { id: string; path: string; sourceLine: number; severity: string; confidence: string; limitations: string[]; message: string; reason: string; suggestedAction: string; resolution: string; explanation: string }[] }; questions: { id: string; prompt: string; answer: string; score: number | null; feedback: string; criterion?: string; rubric?: string; codeReference?: string }[]; experienceUpdates?: Update[] } }
type T = (key: keyof typeof en) => string

export function ReportPanel({ session, profile, qualify, t, changed, activity, dirty, recovery }: { recovery: string; session: Quiz; profile: Profile; qualify: (method: string) => string; t: T; changed: () => Promise<unknown>; activity: (busy: boolean) => void; dirty: (value: boolean) => void }) {
  const [state, setState] = useState<Reports | null>(null), [busy, setBusy] = useState(false), [error, setError] = useState(''), [notice, setNotice] = useState('')
  const [work, setWork] = useState<Presentation>({ title: '', summary: '' }), [personal, setPersonal] = useState<Presentation>({ title: '', summary: '' })
  const [preview, setPreview] = useState<Preview | null>(null), [destination, setDestination] = useState<'Work' | 'Personal'>('Personal')
  const isWork = !!session.work
  const edited = useRef(false)
  function accept(value: Reports) { setState(value); if (value.draft) { setWork(value.draft.work); setPersonal(value.draft.personal) } }
  useEffect(() => {
    let alive = true
    api.query<Reports>(qualify('report.get'), { id: session.id }).then(value => {
      if (!alive) return
      setError(''); setPreview(null)
      // A status check must not replace text edited while the original reply was lost.
      if (edited.current) setState(value)
      else accept(value)
    }).catch(e => { if (alive) setError(e.code ?? 'request_failed') })
    return () => { alive = false }
  }, [session.id, qualify, recovery])
  useEffect(() => {
    if (state?.delivery?.state !== 'Waiting') return
    const timer = setInterval(() => { void api.query<Reports>(qualify('report.get'), { id: session.id }).then(setState).catch(() => {}) }, 15000)
    return () => clearInterval(timer)
  }, [state?.delivery?.state, qualify, session.id])
  const modified = !!state?.draft && (work.title !== state.draft.work.title || work.summary !== state.draft.work.summary || personal.title !== state.draft.personal.title || personal.summary !== state.draft.personal.summary)
  useEffect(() => { edited.current = modified; dirty(modified); return () => dirty(false) }, [modified, dirty])
  async function saveDraft() {
    if (!state?.draft) return
    setBusy(true); activity(true); setError('')
    try { accept(await api.run<Reports>(qualify('report.update'), { id: session.id, version: state.draft.version, work, personal })); setPreview(null); setNotice(t('Report drafts saved on this device.')) }
    catch (e) { if (!api.pendingOperation()) setError(e instanceof api.AgentError ? e.code : 'request_failed') }
    finally { setBusy(false); activity(false) }
  }
  async function action(method: string, args: object = {}, showPreview?: 'Work' | 'Personal') {
    setBusy(true); activity(true); setError(''); setNotice('')
    try {
      if (modified) { const updated = await api.run<Reports>(qualify('report.update'), { id: session.id, version: state!.draft!.version, work, personal }); accept(updated); setPreview(null) }
      const value = await api.run<Reports | Preview>(qualify(method), { id: session.id, ...args })
      if (showPreview) { setPreview(value as Preview); setDestination(showPreview) }
      else { accept(value as Reports); setPreview(null) }
      await changed()
    } catch (e) { if (!api.pendingOperation()) setError(e instanceof api.AgentError ? e.code : 'request_failed') }
    finally { setBusy(false); activity(false) }
  }
  async function copy() {
    try { await navigator.clipboard.writeText(personal.summary); setNotice(t('Bullet copied.')); setError('') }
    catch { setError('report_copy_failed') }
  }
  const messages: Record<string, keyof typeof en> = {
    report_preview_changed: 'The report preview changed. Reload the check and preview again.', report_not_editable: 'This report was submitted or its result is unknown. Retry the original operation.',
    report_original_preview_required: 'The original code preview is missing. Start a new check.', stage_changed_preview_again: 'Staged code changed. Start a new check before sending a report.',
    work_report_contains_prohibited_content: 'The final questions, answers or feedback contain source code or a secret. Sending is blocked. Keep the local result or start a new assessment.',
    invalid_report_presentation: 'Check the report title and summary. Remove code, links and confidential details.', private_feedback_contains_work_context: 'The Personal report contains internal names. Edit the generic summary and try again.',
    work_report_sign_in_again_required: 'Sign out and reconnect Work to allow report submission.', work_report_send_failed: 'Could not send the Work report. Retry to recover the original receipt.',
    work_knowledge_authorization_pending: 'Authorize this check in Personal, then check authorization again.', work_knowledge_authorization_unavailable: 'Personal authorization is unavailable. Start a new authorization.',
    knowledge_snapshot_stale: 'Experience estimates changed. Refresh the baseline and prepare a new Personal preview.', knowledge_authorization_expired: 'Personal authorization expired. Start a new authorization.',
    report_copy_failed: 'Could not copy the bullet. Select and copy the text above.', operation_unresolved: 'Recover the pending operation before continuing.',
    report_final_attempt_required: 'A newer completed questionnaire exists. Open it to prepare the final report.'
  }
  const factLabel = (kind: string) => t(({ TechnologyObserved: 'Technology observed', ExplanationReceived: 'Explanation received', CorrectionReported: 'Correction reported', FindingRejected: 'Finding disputed', ModelAssistance: 'Model or hint assistance', UnderstandingAssessed: 'Understanding assessed', IndependentApplication: 'Independent application reported' } as Record<string, keyof typeof en>)[kind] ?? 'Evidence')
  const percent = (v: number | null) => v === null ? t('Unassessed') : `${Math.round(v * 100)}%`
  function updates(rows: Update[] | null | undefined) { return rows && <ul className="report-updates">{rows.map(x => <li key={x.conceptId}><h5>{state?.draft?.conceptNames?.[x.conceptId] ?? t('Concept')}</h5><strong>{percent(x.previousValue)} → {percent(x.newValue)}</strong><p>{x.feedback}</p>{x.evidence && <ul>{x.evidence.map((fact, i) => <li key={i}>{factLabel(fact.kind)} · {t(({ Correct: 'Correct answer', Partial: 'Partially correct answer', Incorrect: 'Incorrect answer', Unassessed: 'Unassessed', Observed: 'Observation recorded', Unknown: 'Outcome unknown' } as Record<string, keyof typeof en>)[fact.result] ?? 'Outcome unknown')}{fact.freshCase && <> · {t('Fresh case')}</>}{fact.kind === 'UnderstandingAssessed' && <> · {t(fact.assistance === 'None' ? 'No assistance reported' : 'Assistance used')}{fact.answerAware && <> · {t('Answer previously reviewed')}</>}</>}</li>)}</ul>}<span>{t(x.assistance === 'None' ? 'No assistance reported' : 'Assistance used')}{x.answerAware && <> · {t('Answer previously reviewed')}</>}</span></li>)}</ul> }
  function fields(kind: 'work' | 'personal', value: Presentation, set: (p: Presentation) => void, locked: boolean) {
    return <fieldset disabled={busy || locked} className="report-fields"><label htmlFor={`${kind}-report-title`}>{t('Report title')}</label><input id={`${kind}-report-title`} maxLength={240} value={value.title} onChange={e => { set({ ...value, title: e.target.value }); setPreview(null) }} />
      <label htmlFor={`${kind}-report-summary`}>{t(kind === 'personal' ? 'Technical bullet' : 'Implementation summary')}</label><textarea id={`${kind}-report-summary`} rows={4} maxLength={2000} value={value.summary} onChange={e => { set({ ...value, summary: e.target.value }); setPreview(null) }} /></fieldset>
  }
  const applied = !!state?.personalImport
  return <section className="report-panel" aria-labelledby="check-report-heading"><div className="section-toolbar"><h2 id="check-report-heading"><FileText size={21} />{t('Check reports')}</h2>{busy && <span role="status">{t('Preparing report…')}</span>}</div>
    {error && <p role="alert" className="error-banner">{messages[error] ? t(messages[error]) : `${t('Could not complete the report action. Retry after checking access and model availability.')} (${error})`}</p>}{notice && <p role="status">{notice}</p>}
    {modified && <div className="actions"><span>{t('Report draft changes are not saved.')}</span><button disabled={busy} onClick={() => void saveDraft()}>{t('Save report drafts')}</button></div>}
    {!state ? <p role="status">{t('Loading reports…')}</p> : !state.draft ? <><p>{t('Reports are prepared from this saved check. Review each destination before sending.')}</p>{!applied && <div className="actions"><button disabled={busy} onClick={() => void action('report.generate')}>{t('Prepare reports')}</button></div>}</> : <>
      <div className="report-destinations">
      {isWork && <section className="report-destination"><h3>{t('Work report')}</h3><p>{session.work!.repository.projectName} / {session.work!.repository.name}</p>
        {fields('work', work, setWork, state.draft.workAttempted)}
        <p>{t('Leads receive the summary, final questions, answers and AI feedback. Observers receive only the title and summary.')}</p>
        {state.delivery && state.delivery.state !== 'Sent' && <p role="status">{t(state.delivery.state === 'Blocked' ? 'Report retained locally. Delivery stopped after permanent access revocation.' : 'Report saved on this device. Delivery retries while the agent is running.')} {t('Sending confirmed on this device')}: {state.delivery.confirmedAt ? new Date(state.delivery.confirmedAt).toLocaleString() : t('Not recorded')}</p>}{session.reviewRunId && <p>{t('Leads also receive unresolved findings, explanations and review limitations.')}</p>}
        {state.draft.workReceipt ? <><p role="status">{t('Work report saved on the server.')}</p><div className="actions"><a className="button-link" href={new URL(state.draft.workReceipt.path, profile.issuer).href} target="_blank" rel="noreferrer">{t('Open Work report')}</a></div></> : <div className="actions"><button disabled={busy} onClick={() => void action('report.preview', { destination: 'Work' }, 'Work')}>{t('Preview Work report')}</button></div>}
      </section>}
      <section className="report-destination"><h3>{t('Personal report')}</h3><p>{t('Use a generic technical description without company, repository or internal names.')}</p>
        {fields('personal', personal, setPersonal, state.draft.personalAttempted || applied)}
        <div className="actions">
          <button disabled={busy || !personal.summary} onClick={() => void copy()}><Copy size={16} />{t('Copy bullet')}</button>
          {!isWork && !applied && <button disabled={busy} onClick={() => void action('report.preview', { destination: 'Personal' }, 'Personal')}>{t('Preview Personal report')}</button>}
        </div>
        {isWork ? <>
          <p>{t('Personal saving requires the company transfer policy, a linked Personal account and separate consent. Work sending is independent.')}</p>
          {!['Applied', 'HistoryOnly'].includes(state.privateReceipt?.state ?? '') && <div className="actions"><button disabled={busy} onClick={() => void action('report.knowledge.connect')}>{t('Request Personal authorization')}</button>
            {state.authorizationUrl && <><a className="button-link" href={state.authorizationUrl} target="_blank" rel="noreferrer">{t('Authorize in Personal')}</a><button disabled={busy} onClick={() => void action('report.knowledge.poll')}>{t('Check authorization')}</button></>}
            {state.authorized && <button disabled={busy} onClick={() => void action('report.knowledge.assess', { refresh: !!state.privateReport })}>{t('Prepare Personal assessment')}</button>}
          </div>}
          {state.privateReport && <div className="report-private-preview"><h4>{t('Personal preview')}</h4>{state.privateReport.presentation && <p>{state.privateReport.presentation.summary}</p>}<p>{state.privateReport.model}</p>{state.privateReport.activities && <ul aria-label={t('Reported Work activities')}>{state.privateReport.activities.map((fact, i) => <li key={i}>{factLabel(fact.kind)} · {t('Outcome unknown')}</li>)}</ul>}{updates(state.privateReport.concepts)}<p>{t('All listed results, including decreases, are sent to Personal for separate confirmation. Questions, answers and source code are excluded.')}</p>
            {!state.privateReceipt && <button className="primary" disabled={busy || modified || !state.privateReport.presentation} onClick={() => void action('report.knowledge.submit', { destination: 'Personal', digest: state.privateDigest })}>{t('Send to Personal for confirmation')}</button>}
          </div>}
          {state.privateReceipt && <><p role="status">{t('Report sent to Personal. Confirm saving in the Personal profile.')}</p><div className="actions"><a className="button-link" target="_blank" rel="noreferrer" href={new URL(`/profile?knowledgeReport=${state.privateReceipt.id}`, profile.issuer).href}>{t('Open Personal report')}</a></div></>}
        </> : applied && <p role="status">{t('Personal report saved on the server.')}</p>}
      </section>
      </div>
      {preview && <section className="report-exact-preview"><h3>{t(destination === 'Work' ? 'Work preview' : 'Personal preview')}</h3>{destination === 'Personal' && <p>{t('Server')}: {profile.issuer}</p>}<h4>{preview.payload.presentation.title}</h4><p className="report-prose">{preview.payload.presentation.summary}</p><p>{preview.payload.model} · {new Date(preview.payload.completedAt).toLocaleString()}</p>{destination === 'Personal' && <p>{t(preview.payload.assisted ? 'Assistance used' : 'No assistance reported')}</p>}
        {destination === 'Work' && <ContextHelp label={t('About the confirmation timestamp')}>{t('Sending confirmation time is recorded on this device when sending is confirmed.')}</ContextHelp>}{destination === 'Work' && <WorkReportAttributes payload={preview.payload} server={profile.issuer} repository={session.work?.repository} t={t} />}
        {preview.payload.externalContext && <><ExternalContextView snapshot={preview.payload.externalContext} t={t} /><p role="status">{t(preview.contextFreshness?.changed ? 'GitLab requirements changed after this review. Sending uses the approved older snapshot.' : 'This report uses the approved snapshot even if GitLab content changes before delivery.')}</p></>}{preview.payload.review && <section><h4>{t('Unresolved review findings')}</h4><ul>{preview.payload.review.limitations.map((x, i) => <li key={i}>{x}</li>)}</ul>{preview.payload.review.findings.map(f => <article key={f.id}><h5>{f.message}</h5><p>{t(f.severity === 'High' ? 'High severity' : f.severity === 'Medium' ? 'Medium severity' : f.severity === 'Low' ? 'Low severity' : 'Information')} · {t(f.confidence === 'High' ? 'High confidence' : f.confidence === 'Medium' ? 'Medium confidence' : 'Low confidence')}</p><code>{f.path} · {t('Preview line')} {f.sourceLine}</code><p className="report-prose">{f.reason}</p><p className="report-prose">{f.suggestedAction}</p>{!!f.limitations.length && <ul>{f.limitations.map((x, i) => <li key={i}>{x}</li>)}</ul>}<strong>{t(f.resolution === 'Disputed' ? 'Disputed' : 'Left unchanged')}</strong><p className="report-prose">{f.explanation}</p></article>)}</section>}
        {preview.payload.questions.map(q => <details key={q.id}><summary>{q.prompt}</summary><p className="report-prose">{q.answer}</p><strong>{percent(q.score)}</strong><p>{q.feedback}</p><p>{q.criterion ?? q.rubric}</p>{q.codeReference && <pre>{q.codeReference}</pre>}</details>)}
        {destination === 'Personal' && updates(preview.payload.experienceUpdates ?? state.personalUpdates)}
        <p>{t(destination === 'Work' ? preview.payload.review ? 'Review details, questions and answers are retained for one calendar month. The summary and report mode remain available.' : 'Questions and answers are retained for one calendar month. The Work summary remains available.' : 'Sync sends questions, answers, linked code lines and results to the signed-in Sensei++ server.')}</p>
        <div className="actions"><button className="primary" disabled={busy || modified} onClick={() => void action('report.send', { destination, digest: preview.digest })}><Send size={16} />{t(destination === 'Work' ? preview.payload.externalContext ? 'Confirm sending with this snapshot' : 'Confirm Work sending' : 'Confirm Personal saving')}</button><button disabled={busy} onClick={() => setPreview(null)}>{t('Cancel')}</button></div>
      </section>}
    </>}
  </section>
}
