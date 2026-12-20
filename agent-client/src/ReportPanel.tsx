import { useNotify } from './useNotify'
import { Loading } from './Loading'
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
type Reports = { linkedPreview?: boolean; privateDigest?: string; delivery?: { state: string; confirmedAt: string | null; error: string | null } | null; draft: null | { fileChanges?: { path:string; added:number; removed:number; summary?:string|null }[] | null; version: number; work: Presentation; personal: Presentation; workAttempted: boolean; personalAttempted: boolean; workReceipt: { path: string } | null; conceptNames?: Record<string, string> }; personalImport: unknown; personalUpdates: Update[] | null; privateReport: Knowledge | null; privateReceipt: { id: string; state: string } | null }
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
  const notify = useNotify()
  const [generation, setGeneration] = useState(false)
  const [stalePreview, setStalePreview] = useState<Preview | null>(null)
  function workSent(value: Reports) {
    return !!value.draft?.workReceipt && (!value.delivery || value.delivery.state === 'Sent')
  }
  async function action(method: string, args: object = {}, showPreview?: 'Work' | 'Personal') {
    if (busy) return
    setBusy(true); activity(true); setError(''); setNotice('')
    setGeneration(method === 'report.generate' || method === 'report.knowledge.prepare')
    try {
      let current = state
      if (modified) {
        current = await api.run<Reports>(qualify('report.update'), { id: session.id, version: state!.draft!.version, work, personal })
        accept(current); setPreview(null); setStalePreview(null)
      }
      if (method === 'report.send') {
        const dest = isWork ? 'Work' : 'Personal'
        const expected = isWork ? work : personal
        // Obtain and validate a fresh digest, even when the optional details are closed.
        const fresh = await api.run<Preview>(qualify('report.preview'), { id: session.id, destination: dest })
        const displayed = fresh.payload.presentation
        if (!fresh.digest || displayed.title !== expected.title || displayed.summary !== expected.summary ||
          (isWork && fresh.payload.repositoryId !== session.work?.repository.repositoryId) ||
          (preview && destination === dest && preview.digest !== fresh.digest))
          throw new api.AgentError('report_preview_changed')
        if (dest === 'Work' && fresh.contextFreshness?.changed && stalePreview?.digest !== fresh.digest) {
          setStalePreview(fresh); setDestination(dest); setPreview(fresh)
          return
        }
        args = { destination: dest, digest: fresh.digest }
      }
      if (method === 'report.knowledge.prepare') args = { version: current?.draft?.version }
      if (method === 'report.knowledge.send') {
        if (!state?.privateDigest || state.privateDigest !== current?.privateDigest) throw new api.AgentError('report_preview_changed')
        args = { version: current?.draft?.version, digest: state.privateDigest }
      }
      const value = await api.run<Reports | Preview>(qualify(method), { id: session.id, ...args })
      if (showPreview) { setPreview(value as Preview); setDestination(showPreview) }
      else {
        const next = value as Reports
        accept(next); setPreview(null); setStalePreview(null)
        if (method === 'report.send') {
          if (isWork ? workSent(next) : !!next.personalImport) notify('success', t(isWork ? 'Work report saved on the server.' : 'Personal report saved on the server.'))
          else if (!next.delivery || next.delivery.state === 'Sent') setError('delivery_unconfirmed')
        }
        if (method === 'report.knowledge.send') {
          if (next.privateReceipt?.id) notify('success', t('Report sent to Personal. Confirm saving in the Personal profile.'))
          else setError('delivery_unconfirmed')
        }
      }
      await changed()
    } catch (e) {
      const code = e instanceof api.AgentError ? e.code : 'request_failed'
      if (!api.pendingOperation()) {
        if (code === 'cancelled') setNotice(t('Operation cancelled.'))
        else if (code === 'knowledge_not_portable' || (code === 'report_preview_changed' && method === 'report.knowledge.send')) {
          setError(code)
          try { setState(await api.query<Reports>(qualify('report.get'), { id: session.id })) }
          catch { /* The explicit rejection remains visible. */ }
        }
        else if (code === 'report_delivery_busy') {
          try { setState(await api.query<Reports>(qualify('report.get'), { id: session.id })) }
          catch { setError('delivery_unconfirmed') }
        } else setError(code)
      }
    } finally { setGeneration(false); setBusy(false); activity(false) }
  }
  async function copy() {
    try { await navigator.clipboard.writeText(personal.summary); setNotice(t('Bullet copied.')); setError('') }
    catch { setError('report_copy_failed') }
  }
  const messages: Record<string, keyof typeof en> = {
    delivery_unconfirmed: 'The report was not acknowledged. Check delivery status.',
    state_busy: 'The local agent is busy. Check the latest status before trying again.',
    report_preview_changed: 'Your selected destination has changed. Review the updated report before sending.', report_not_editable: 'This report was submitted or its result is unknown. Retry the original operation.',
    report_original_preview_required: 'The original code preview is missing. Start a new check.', stage_changed_preview_again: 'Staged code changed. Start a new check before sending a report.',
    work_report_contains_prohibited_content: 'The final questions, answers or feedback contain source code or a secret. Sending is blocked. Keep the local result or start a new assessment.',
    invalid_report_presentation: 'Check the report title and summary. Remove code, links and confidential details.', private_feedback_contains_work_context: 'The Personal report contains internal names. Edit the generic summary and try again.',
    work_sign_in_required: 'Sign out and reconnect Work to allow report submission.',
    work_knowledge_access_denied: 'Work report access denied. Ask your organization lead to verify permissions.',
    work_report_sign_in_again_required: 'Sign out and reconnect Work to allow report submission.', work_report_send_failed: 'Could not send the Work report. Retry to recover the original receipt.',
    account_link_required: 'Link a Personal account in Work settings first.',
    account_link_ended: 'The original Personal link is no longer active.',
    knowledge_context_mismatch: 'The linked account, project access or model settings changed.',
    knowledge_transfer_disabled: 'Your organization has disabled Personal transfers.',
    knowledge_not_portable: 'The server rejected the assessment. Check the server version before retrying.',
    linked_transfer_server_update_required: 'Update the Sensei server to send directly to Personal.',
    insufficient_scope: 'Sign out and reconnect Work to allow report submission.',
    knowledge_authorization_expired: 'Transfer access expired. Send to Personal again.',
    work_knowledge_snapshot_expired: 'Transfer access expired. Send to Personal again.',
    knowledge_snapshot_stale: 'Experience estimates changed. Refresh the baseline and prepare a new Personal preview.',
    report_copy_failed: 'Could not copy the bullet. Select and copy the text above.', operation_unresolved: 'Recover the pending operation before continuing.',
    report_final_attempt_required: 'A newer completed questionnaire exists. Open it to prepare the final report.'
  }
  const factLabel = (kind: string) => t(({ TechnologyObserved: 'Technology observed', ExplanationReceived: 'Explanation received', CorrectionReported: 'Correction reported', FindingRejected: 'Finding disputed', ModelAssistance: 'Model or hint assistance', UnderstandingAssessed: 'Understanding assessed', IndependentApplication: 'Independent application reported' } as Record<string, keyof typeof en>)[kind] ?? 'Evidence')
  const percent = (v: number | null) => v === null ? t('Unassessed') : `${Math.round(v * 100)}%`
  function updates(rows: Update[] | null | undefined, blind = false) { return rows && <ul className="report-updates">{rows.map(x => <li key={x.conceptId}><h5>{state?.draft?.conceptNames?.[x.conceptId] ?? t('Concept')}</h5><strong>{!blind && <>{percent(x.previousValue)} → </>}{percent(x.newValue)}</strong><p>{x.feedback}</p>{x.evidence && <ul>{x.evidence.map((fact, i) => <li key={i}>{factLabel(fact.kind)} · {t(({ Correct: 'Correct answer', Partial: 'Partially correct answer', Incorrect: 'Incorrect answer', Unassessed: 'Unassessed', Observed: 'Observation recorded', Unknown: 'Outcome unknown' } as Record<string, keyof typeof en>)[fact.result] ?? 'Outcome unknown')}{fact.freshCase && <> · {t('Fresh case')}</>}{fact.kind === 'UnderstandingAssessed' && <> · {t(fact.assistance === 'None' ? 'No assistance reported' : 'Assistance used')}{fact.answerAware && <> · {t('Answer previously reviewed')}</>}</>}</li>)}</ul>}<span>{t(x.assistance === 'None' ? 'No assistance reported' : 'Assistance used')}{x.answerAware && <> · {t('Answer previously reviewed')}</>}</span></li>)}</ul> }
  function fields(kind: 'work' | 'personal', value: Presentation, set: (p: Presentation) => void, locked: boolean) {
    return <fieldset disabled={busy || locked} className="report-fields"><label htmlFor={`${kind}-report-title`}>{t('Report title')}</label><input id={`${kind}-report-title`} maxLength={240} value={value.title} onChange={e => { set({ ...value, title: e.target.value }); setPreview(null); setStalePreview(null) }} />
      <label htmlFor={`${kind}-report-summary`}>{t(kind === 'personal' ? 'Technical bullet' : 'Implementation summary')}</label><textarea id={`${kind}-report-summary`} rows={4} maxLength={2000} value={value.summary} onChange={e => { set({ ...value, summary: e.target.value }); setPreview(null); setStalePreview(null) }} /></fieldset>
  }
  const linked = state?.linkedPreview && state.privateDigest ? state.privateReport : null
  const applied = !!state?.personalImport
  return <section className="report-panel" aria-labelledby="check-report-heading"><div className="section-toolbar"><h2 id="check-report-heading"><FileText size={21} />{t('Check reports')}</h2>{busy && <Loading label={t(generation ? 'Preparing report…' : 'Working…')} modal={generation}>{generation && <button onClick={() => void api.cancel().catch(() => {})}>{t('Cancel operation')}</button>}</Loading>}</div>
    {error && <p role="alert" className="error-banner">{messages[error] ? t(messages[error]) : `${t('Could not complete the report action. Retry after checking access and model availability.')} (${error})`}</p>}{notice && <p role="status">{notice}</p>}
    {modified && <div className="actions"><span>{t('Report draft changes are not saved.')}</span><button disabled={busy} onClick={() => void saveDraft()}>{t('Save report drafts')}</button></div>}
    {!state ? <Loading label={t('Loading reports…')} /> : !state.draft ? <>{!applied && <div className="actions"><button disabled={busy} onClick={() => void action('report.generate')}>{t('Prepare reports')}</button></div>}</> : <>
      <div className="report-destinations">
        {isWork && <section className="report-destination">
          <div className="task-heading"><h3>{t('Work report')}</h3>
            <ContextHelp label={t('About the Work report')}>{t('Leads receive the summary, final questions, answers and AI feedback. Observers receive only the title and summary.')} {session.reviewRunId && t('Leads also receive unresolved findings, explanations and review limitations.')}</ContextHelp>
          </div>
          <p>{session.work!.repository.projectName} / {session.work!.repository.name}</p>
          {fields('work', work, setWork, state.draft.workAttempted)}
          {!!state.draft.fileChanges?.length && <details>
            <summary>{t('Changed files')} ({state.draft.fileChanges.length})</summary>
            {state.draft.fileChanges.map(file => <p className="report-prose" key={file.path}><code>{file.path}</code> (+{file.added} / -{file.removed}) {file.summary}</p>)}
          </details>}
          {workSent(state) ? <><p role="status">{t('Work report saved on the server.')}</p>
            <a className="button-link" href={new URL(state.draft.workReceipt!.path, profile.issuer).href} target="_blank" rel="noreferrer">{t('Open Work report')}</a>
          </> : state.delivery && state.delivery.state !== 'Sent' ? <p role="status">{t(state.delivery.error === 'work_report_reauthorization_required' ? 'Sign back in with the same Work account and grant report submission permission. The agent will retry delivery automatically.' : state.delivery.error === 'work_report_access_denied' ? 'Work report access denied. Ask your organization lead to verify permissions.' : state.delivery.state === 'Blocked' ? 'Report retained locally. Delivery stopped after permanent access revocation.' : 'Report saved on this device. Delivery retries while the agent is running.')} {t('Sending confirmed on this device')}: {state.delivery.confirmedAt ? new Date(state.delivery.confirmedAt).toLocaleString() : t('Not recorded')}</p> :
            <div className="actions">
              {!stalePreview && (!session.verification || preview && destination === 'Work') && <button className="primary" disabled={busy || !work.title.trim() || !work.summary.trim()} onClick={() => void action('report.send')}><Send size={16} />{t(session.verification?.result?.credits.some(x => x.flagged) ? 'Send with flags' : 'Send to Work')}</button>}
              <button disabled={busy} onClick={() => void action('report.preview', { destination: 'Work' }, 'Work')}>{t('Review report data')}</button>
            </div>}
        </section>}
        <section className="report-destination">
          <div className="task-heading"><h3>{t('Personal report')}</h3>
            <ContextHelp label={t('About the Personal report')}>{t(isWork ? 'Send only a sanitized assessment to your linked Personal profile. Apply it there to change your estimates.' : 'Sync sends questions, answers, linked code lines and results to the signed-in Sensei++ server.')}</ContextHelp>
          </div>
          {isWork
            ? !state.privateReceipt && <>
              <p>{t('Topic estimates and evidence only. No code, answers or Work notes.')}</p>
              {linked && <div className="report-private-preview" aria-live="polite">
                <h4>{linked.presentation?.title}</h4>
                <p>{linked.presentation?.summary}</p>
                <p>{linked.model}</p>
                {updates(linked.concepts, true)}
                {!!linked.activities?.length && <ul aria-label={t('Reported Work activities')}>{linked.activities.map((fact, i) => <li key={i}>{factLabel(fact.kind)}</li>)}</ul>}
              </div>}
            </>
            : fields('personal', personal, setPersonal, state.draft.personalAttempted || applied)}
          <div className="actions">
            {!isWork && !applied && <>
              <button className="primary" disabled={busy || !personal.title.trim() || !personal.summary.trim()} onClick={() => void action('report.send')}><Send size={16} />{t('Save to Personal')}</button>
              <button disabled={busy} onClick={() => void action('report.preview', { destination: 'Personal' }, 'Personal')}>{t('Review report data')}</button>
            </>}
            {isWork && !state.privateReceipt && (linked
              ? <button className="primary" disabled={busy} onClick={() => void action('report.knowledge.send')}><Send size={16} />{t('Send to Personal')}</button>
              : <button disabled={busy} onClick={() => void action('report.knowledge.prepare')}><FileText size={16} />{t('Preview Personal report')}</button>)}
            {!isWork && <button disabled={busy || !personal.summary} onClick={() => void copy()}><Copy size={16} />{t('Copy bullet')}</button>}
          </div>
          {isWork ? <>
          {state.privateReceipt && state.privateReport && <div className="report-private-preview"><h4>{t('Personal preview')}</h4>{state.privateReport.presentation && <p>{state.privateReport.presentation.summary}</p>}<p>{state.privateReport.model}</p>{state.privateReport.activities && <ul aria-label={t('Reported Work activities')}>{state.privateReport.activities.map((fact, i) => <li key={i}>{factLabel(fact.kind)} · {t('Outcome unknown')}</li>)}</ul>}{updates(state.privateReport.concepts, !!state.linkedPreview)}<p>{t('All listed results, including decreases, are sent to Personal for separate confirmation. Questions, answers and source code are excluded.')}</p>
          </div>}
          {state.privateReceipt && <><p role="status">{t('Report sent to Personal. Confirm saving in the Personal profile.')}</p><div className="actions"><a className="button-link" target="_blank" rel="noreferrer" href={new URL(`/profile?knowledgeReport=${state.privateReceipt.id}`, profile.issuer).href}>{t('Open Personal report')}</a></div></>}
        </> : applied && <><p role="status">{t('Personal report saved on the server.')}</p>
          <a className="button-link" href={new URL('/practice/code-checks',profile.issuer).href} target="_blank" rel="noreferrer">{t('Open Personal checks')}</a></>}
      </section>
      </div>
      {preview && <section className="report-exact-preview"><h3>{t(destination === 'Work' ? 'Work preview' : 'Personal preview')}</h3>{destination === 'Personal' && <p>{t('Server')}: {profile.issuer}</p>}<h4>{preview.payload.presentation.title}</h4><p className="report-prose">{preview.payload.presentation.summary}</p><p>{preview.payload.model} · {new Date(preview.payload.completedAt).toLocaleString()}</p>{destination === 'Personal' && <p>{t(preview.payload.assisted ? 'Assistance used' : 'No assistance reported')}</p>}
        {destination === 'Work' && <ContextHelp label={t('About the confirmation timestamp')}>{t('Sending confirmation time is recorded on this device when sending is confirmed.')}</ContextHelp>}{destination === 'Work' && <WorkReportAttributes payload={preview.payload} server={profile.issuer} repository={session.work?.repository} t={t} />}
        {preview.payload.externalContext && <><ExternalContextView snapshot={preview.payload.externalContext} t={t} /><p role="status">{t(preview.contextFreshness?.changed ? 'GitLab requirements changed after this review. Sending uses the approved older snapshot.' : 'This report uses the approved snapshot even if GitLab content changes before delivery.')}</p></>}{preview.payload.review && <section><h4>{t('Unresolved review findings')}</h4><ul>{preview.payload.review.limitations.map((x, i) => <li key={i}>{x}</li>)}</ul>{preview.payload.review.findings.map(f => <article key={f.id}><h5>{f.message}</h5><p>{t(f.severity === 'High' ? 'High severity' : f.severity === 'Medium' ? 'Medium severity' : f.severity === 'Low' ? 'Low severity' : 'Information')} · {t(f.confidence === 'High' ? 'High confidence' : f.confidence === 'Medium' ? 'Medium confidence' : 'Low confidence')}</p><code>{f.path} · {t('Preview line')} {f.sourceLine}</code><p className="report-prose">{f.reason}</p><p className="report-prose">{f.suggestedAction}</p>{!!f.limitations.length && <ul>{f.limitations.map((x, i) => <li key={i}>{x}</li>)}</ul>}<strong>{t(f.resolution === 'Disputed' ? 'Disputed' : 'Left unchanged')}</strong><p className="report-prose">{f.explanation}</p></article>)}</section>}
        {preview.payload.questions.map(q => <details key={q.id}><summary>{q.prompt}</summary><p className="report-prose">{q.answer}</p><strong>{percent(q.score)}</strong><p>{q.feedback}</p><p>{q.criterion ?? q.rubric}</p>{q.codeReference && <pre>{q.codeReference}</pre>}</details>)}
        {destination === 'Personal' && updates(preview.payload.experienceUpdates ?? state.personalUpdates)}
        <p>{t(destination === 'Work' ? preview.payload.review ? 'Review details, questions and answers are retained for one calendar month. The summary and report mode remain available.' : 'Questions and answers are retained for one calendar month. The Work summary remains available.' : 'Sync sends questions, answers, linked code lines and results to the signed-in Sensei++ server.')}</p>
        <div className="actions">{stalePreview && <button className="primary" disabled={busy || modified} onClick={() => void action('report.send')}><Send size={16} />{t('Confirm sending with this snapshot')}</button>}
          <button disabled={busy} onClick={() => { setPreview(null); setStalePreview(null) }}>{t('Close')}</button>
        </div>
      </section>}
    </>}
  </section>
}
