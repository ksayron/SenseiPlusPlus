import { useClearNotice, useNotify } from './useNotify'
import { SourceBlock } from './SourceBlock'
import { Loading } from './Loading'
import { ContextHelp } from './ContextHelp'
import type { Ask } from './useConfirmation'
import { useEffect, useMemo, useState } from 'react'
import { ReviewTrace, ReviewWait, type ReviewStatus as Status } from './ReviewTrace'
import { ShieldCheck, RefreshCw } from 'lucide-react'
import * as api from './api'
import type { ReviewRun, Resolution, Quiz } from './api'
import { ExternalContextView } from './ExternalContextPicker'
import en from './i18n/en.json'

type T = (key: keyof typeof en) => string
const states: Record<string, keyof typeof en> = { Prepared: 'Review prepared', Reviewing: 'Review interrupted or running', NeedsContext: 'Additional context requested', Completed: 'Review completed', Incomplete: 'Review incomplete', Partial: 'Partial review', Failed: 'Review failed', Cancelled: 'Review cancelled' }
const recovery = new Map<string, keyof typeof en>([
  ['openrouter_invalid_quiz', 'The local agent could not create the questionnaire. Retry question generation.'],
  ['state_busy', 'The local agent is busy. Check the latest status before trying again.'],
  ['review_revision_changed', 'The review changed. Load the saved resolutions before continuing.'],
  ['resolve_findings_first', 'Choose a resolution for every finding before opening the questionnaire.'],
  ['code_check_not_found', 'This saved check could not be found. Reopen it from the history or start a new review.'],
  ['invalid_finding_resolution', 'Check the resolution and explanation for each finding.'],
  ['invalid_request', 'The local agent rejected the request. Reopen the updated agent and try again.'],
  ['host_unavailable', 'The local agent is unavailable. Restart it and reconnect; saved answers remain on this device.'],
  ['work_model_response_too_large', 'The model response was too long to process.'],
  ['work_model_unavailable', 'The model is unavailable. Retry the review later.'],
  ['work_model_rate_limited', 'The model received too many requests. Wait before retrying the review.'],
  ['work_model_quota_unavailable_contact_manager', 'The model quota is unavailable. Ask the project manager to check the quota before retrying.'],
  ['work_model_outcome_unknown_explicit_retry_required', 'The model may have received the request. It wasn’t sent again. Retry only if you want to send another request.'],
  ['stage_changed_preview_again', 'The staged changes no longer match this review. Preview the current changes and start a new review.'],
  ['cancelled', 'The review was cancelled. Start it again when you’re ready.'],
  ['review_not_completed', 'The review stopped before completion. Check the saved review before deciding whether to retry.'],
  ['review_context_round_limit', 'The review reached the context request limit. Check which context is missing before retrying.'],
])
recovery.set('work_model_response_timeout', 'The company model did not respond in time. No request was sent again. Retry explicitly when the model is available.')
for (const code of ['work_model_invalid_output','work_model_empty_output','work_model_output_incomplete','invalid_review_response','review_model_refused','review_not_grounded_in_stage']) recovery.set(code, 'The model returned no usable review. Check the model connection and retry.')
for (const code of ['work_model_connection_disabled_or_key_unavailable','work_model_key_rejected_contact_manager','work_model_connection_refused']) recovery.set(code, 'The company model is unavailable. Ask the company manager to check the model connection, then preview the code again.')
recovery.set('codex_cli_not_found', 'Codex CLI was not found. Install it and reopen the agent.')
recovery.set('codex_cli_sign_in_required', 'Sign in to Codex CLI, then check again.')
recovery.set('codex_cli_timeout', 'Codex CLI did not respond in time.')
recovery.set('codex_cli_quota_exceeded', 'Your Codex quota is unavailable. Check your Codex account.')
recovery.set('codex_cli_failed', 'Codex CLI could not complete the request. Check its connection and try again.')
recovery.set('work_cli_not_allowed', 'Your company has not approved Codex CLI for this repository.')
recovery.set('codex_cli_restrictions_unavailable', "This Codex CLI can’t verify restricted access. Update Codex or choose another provider.")
const severities: Record<string, keyof typeof en> = { Info: 'Information', Low: 'Low severity', Medium: 'Medium severity', High: 'High severity' }
const confidences: Record<string, keyof typeof en> = { Low: 'Low confidence', Medium: 'Medium confidence', High: 'High confidence' }
export function CodeReviewPanel({ run, t, ask, changed, questionnaire, activity, dirty, blocked, hasQuestionnaire, starting }: { run: ReviewRun; t: T; ask: Ask; changed: (r: ReviewRun) => void; questionnaire: (q: Quiz) => void; activity: (v: boolean) => void; dirty: (v: boolean) => void; blocked: boolean; hasQuestionnaire: boolean; starting?: number }) {
  const [resolutions, setResolutions] = useState<Resolution[]>(run.resolutions ?? [])
  const notify = useNotify()
  const clearNotice = useClearNotice()
  const [busy, setBusy] = useState(false), [error, setError] = useState<keyof typeof en | null>(null)
  const lines = useMemo(() => run.source.sourceText.split('\n'), [run.source.sourceText])
  const [minimized, setMinimized] = useState(false)
  const [opening, setOpening] = useState(false)
  const [conflict, setConflict] = useState(false)
  const [attempt, setAttempt] = useState<number | null>(null)
  const monitor = attempt !== null
  const preparing = !!(monitor || starting)
  const questionError = run.stage === 'QuestionsFailed' || run.stage === 'QuestionsCancelled'
  const awaitingQuestions = run.stage === 'Questions' || questionError
  const [unavailable, setUnavailable] = useState(false)
  const [snapshot, setSnapshot] = useState<Status | null>(null)
  const status = snapshot?.id === run.id && snapshot.revision > run.revision ? snapshot : run
  // Never show the previous attempt's failure or last checkpoint while its retry is being admitted.
  const liveStatus = attempt !== null && status.revision <= attempt ? undefined : status
  useEffect(() => {
    if (!monitor && !starting) return
    let stopped = false, timer: ReturnType<typeof setTimeout>
    async function inspect() {
      try {
        const next = await api.query<Status>('work.review.progress', { id: run.id })
        if (!stopped && next?.id === run.id) {
          setUnavailable(false)
          setSnapshot(next)
          if (next.revision > run.revision && ['Completed', 'Partial', 'Failed', 'Cancelled', 'NeedsContext'].includes(next.state)) {
            const full = await api.query<ReviewRun>('work.review.get', { id: run.id })
            if (!stopped && full?.id === run.id && full.revision >= next.revision) changed(full)
            return
          }
        } else if (!stopped) setUnavailable(true)
      } catch { if (!stopped) setUnavailable(true) }
      if (!stopped) timer = setTimeout(inspect, 750)
    }
    void inspect()
    return () => { stopped = true; clearTimeout(timer) }
  }, [monitor, starting, run.id, run.state, run.revision, changed])
  const modified = JSON.stringify(resolutions) !== JSON.stringify(run.resolutions ?? [])
  useEffect(() => { dirty(modified); return () => dirty(false) }, [modified, dirty])
  const [expanded,setExpanded] = useState<Set<string>>(new Set())
  const pending = (run.findings ?? []).filter(f => !resolutions.some(r => r.findingId === f.id && (r.state === 'Fixed' || (['Disputed', 'Left'].includes(r.state) && r.explanation.trim()))))
  const allResolved = !pending.length
  const unsavedResolutions = JSON.stringify(resolutions) !== JSON.stringify(run.resolutions ?? [])
  function edit(id: string, state: string, explanation: string) {
    setResolutions(rows => [...rows.filter(r => r.findingId !== id), ...(state || explanation ? [{ findingId: id, state, explanation }] : [])])
  }
  async function action(method: string, params: object = {}) {
    setMinimized(false)
    setOpening(method === 'review.questions' && !run.quizId)
    if (method === 'review.run') { params = { ...params, prepareQuestions: true }; setAttempt(run.revision); setUnavailable(false) }
    setBusy(true); activity(true); setError(null)
    try {
      let current = run
      if (method === 'review.questions' && unsavedResolutions) current = await api.run<ReviewRun>('work.review.resolve', { id: run.id, revision: run.revision, resolutions })
      const result = await api.run<ReviewRun | Quiz>('work.' + method, { id: current.id, revision: current.revision, ...params })
      if (method === 'review.questions') {
        const quiz = result as Quiz
        if (!quiz?.questions?.length && !quiz?.verification) throw new api.AgentError('questionnaire_missing')
        clearNotice()
        questionnaire(quiz)
      } else {
        const next = result as ReviewRun
        if (!next || next.id !== run.id) throw new api.AgentError('request_failed')
        changed(next)
        setResolutions(next.resolutions ?? [])
        if (method === 'review.resolve' && next.revision > run.revision && !next.error)
          notify('success', t('Finding resolutions saved.'))
        else if (method === 'review.run' && next.state === 'Completed' && next.quizId && !next.error)
          notify('success', t('Questions ready'))
      }
    } catch (e) {
      const code = e instanceof api.AgentError ? e.code : 'request_failed'
      if (code === 'review_revision_changed') setConflict(true)
      try {
        const saved = await api.query<ReviewRun>('work.review.get', { id: run.id })
        if (saved?.id === run.id && saved.revision >= run.revision) {
          changed(saved)
          if (method === 'review.run' && api.hasReviewFailure(run, saved, e)) return
        }
      } catch { /* Keep the original operation error if recovery is unavailable. */ }
      // Ambiguous mutations have a separate recovery banner in the host.
      // Never recommend retry or announce an outcome until the receipt resolves.
      if (!api.pendingOperation() && code !== 'cancelled') {
        const message = recovery.get(code) ?? (method === 'review.questions'
          ? 'Could not open the questionnaire. Retry opening it from this review.'
          : 'The review action failed. Check the saved review and try again.')
        setError(message)
        notify('error', t(message))
      }
    } finally { setOpening(false); setAttempt(null); setBusy(false); activity(false) }
  }
  return <section className="technical-review" aria-labelledby="technical-review-heading">
    <div className="section-toolbar"><div className="task-heading"><h2 id="technical-review-heading"><ShieldCheck size={21} />{t('Technical review')}</h2>{run.completedAt && !!run.findings?.length && <ContextHelp label={t('About resolutions')}>{t('Findings are model suggestions. Record a resolution for each finding before starting the questionnaire.')}</ContextHelp>}</div>{status.state !== 'Completed' && <span role="status" className={status.state === 'Failed' ? 'review-failed' : undefined}>{t(states[status.state] ?? 'Review incomplete')}</span>}</div>
    {preparing && (!run.completedAt || !minimized)
      ? <ReviewWait minimize={run.completedAt ? () => setMinimized(true) : undefined} startedAt={starting} run={run} status={liveStatus} unavailable={unavailable} t={t} />
      : <details className="trace-history" open={preparing || status.state !== 'Completed'}>
        <summary>{t('Review stages')}</summary>
        <ReviewTrace run={run} status={status} live={preparing} unavailable={unavailable} t={t} />
        {preparing && <button onClick={() => void api.cancel().catch(() => {})}>{t('Cancel operation')}</button>}
      </details>}
    <p className="work-context">{run.binding.repository.projectName} / {run.binding.repository.name} · {run.binding.model.model}</p>
    {run.binding.contextNote && <details className="review-note"><summary>{t('Reviewer note')}</summary><p className="report-prose">{run.binding.contextNote}</p></details>}
    {run.binding.externalContext && <ExternalContextView snapshot={run.binding.externalContext} t={t} />}
    {run.error && run.state !== 'Cancelled' && run.error !== 'cancelled' && !run.completedAt && <div role="alert" className="error-banner review-failure">
      <strong>{t('No review was completed. Your selected repository and context are kept.')}</strong>
      <p>{t(recovery.get(run.error) ?? 'The review stopped before completion. Check the saved review before deciding whether to retry.')}</p>
    </div>}
    {run.completedAt && awaitingQuestions && !preparing && <div className={run.stage === 'QuestionsCancelled' ? 'quiz-retry' : 'error-banner quiz-retry'} role={run.stage === 'QuestionsCancelled' ? 'status' : 'alert'}>
      <div><strong>{t('Review saved. Questions are not ready yet.')}</strong>
        {run.error && run.stage !== 'QuestionsCancelled' && <><p>{t(run.error === 'work_model_response_timeout' ? 'Question generation timed out.'
          : run.error === 'work_model_response_too_large' ? 'The model response was too long to process.'
          : ['work_model_invalid_output', 'work_model_empty_output', 'work_model_output_incomplete'].includes(run.error) ? 'The model returned no usable questions.'
          : recovery.get(run.error) ?? 'Could not complete the review action. Saved findings remain available. Reload or retry explicitly.')}</p>
          <details><summary>{t('Error details')}</summary><code>{run.error}</code></details></>}
      </div>
      <button disabled={busy || blocked || conflict || unsavedResolutions} onClick={() => void action('review.run')}>{t('Retry questions')}</button>
    </div>}
    {busy && !monitor && <Loading label={t(opening ? 'Questionnaire' : 'Working…')} modal={opening}>{opening && <button onClick={() => void api.cancel().catch(() => {})}>{t('Cancel operation')}</button>}</Loading>}
    {!run.completedAt && !preparing && <>
      <div className="actions review-actions"><button className="primary" disabled={busy || blocked || conflict} onClick={() => void action('review.run')}><RefreshCw size={17} />{t(run.error ? 'Retry review' : 'Run code review')}</button></div>
    </>}
    {(run.limitations?.length || run.binding.rules.limitations.length) ? <details className="review-limits"><summary>{t('Review limitations')}</summary><ul>{[...new Set([...(run.limitations ?? []), ...run.binding.rules.limitations])].map(x => <li key={x}>{x}</li>)}</ul></details> : null}
    {run.state === 'Partial' && <p role="alert">{t('Only saved findings are shown. Retry the review to start the questionnaire.')}</p>}
    {(run.completedAt || run.state === 'Partial') && <>
      {run.completedAt && !run.findings?.length && <p>{t('No findings in the reviewed content. Coverage limitations still apply.')}</p>}
      {run.completedAt && !!run.findings?.length && <nav className="finding-nav" aria-label={t('Findings')}>
        <strong>{t('Unresolved')} · {pending.length} / {run.findings.length}</strong>
        {pending.map(f=><button key={f.id} onClick={()=>{
          const el=document.getElementById('finding-'+f.id)
          el?.scrollIntoView({block:'center'})
          el?.focus({preventScroll:true})
        }}>{f.path} · {f.sourceLine}</button>)}
      </nav>}
      {run.findings?.map(f => {
        const resolution = resolutions.find(r => r.findingId === f.id)
        const needsExplanation = resolution?.state === 'Disputed' || resolution?.state === 'Left'
        const requirement = !resolution?.state ? 'Select a resolution' : needsExplanation && !resolution.explanation.trim() ? 'Explanation required' : null
        // Collapse persisted resolutions only. An unsaved explanation must keep keyboard focus.
        const saved = run.resolutions?.find(r=>r.findingId===f.id)
        const collapsible = !!saved && !requirement && saved.state===resolution?.state && saved.explanation===resolution.explanation
        const folded = collapsible && !expanded.has(f.id)
        return <article key={f.id} tabIndex={-1} id={'finding-'+f.id} className="review-finding"  data-slot="card" data-severity={f.severity}>
          <div className="finding-meta"><span>{t(severities[f.severity] ?? 'Information')}</span><span>{t(confidences[f.confidence] ?? 'Low confidence')}</span>{!lines[f.sourceLine - 1]?.trim() && <code>{f.path} · {t('Preview line')} {f.sourceLine}</code>}</div>
          <h3>{f.message}</h3>
          {collapsible && <button aria-expanded={!folded} onClick={()=>setExpanded(old=>{
            const next=new Set(old)
            if(next.has(f.id)) next.delete(f.id)
            else next.add(f.id)
            return next
          })}>{t(folded?'Show resolution':'Collapse resolution')}</button>}
          {!folded && <>
          <SourceBlock lines={lines} line={f.sourceLine} path={f.path} t={t} />
          <dl className="finding-details"><dt>{t('Why it matters')}</dt><dd>{f.reason}</dd><dt>{t('Suggested change')}</dt><dd>{f.suggestedAction}</dd></dl>
          {!!f.limitations.length && <ul>{f.limitations.map((x, i) => <li key={i}>{x}</li>)}</ul>}
          {f.patch && <details><summary>{t('Optional patch suggestion')}: {f.patch.title}</summary><ContextHelp label={t('About the patch suggestion')}>{t('Patch suggestions are optional and are not applied by the agent.')}</ContextHelp>{f.patch.edits.map((e, i) => <div key={i}><code>{e.path}</code><pre className="review-patch"><code>{'- ' + e.before + '\n+ ' + e.after}</code></pre></div>)}</details>}
          {run.completedAt && <fieldset disabled={busy || blocked || conflict || run.frozen} className="review-resolution"><label htmlFor={'resolution-' + f.id}>{t('Finding resolution')}</label><select required aria-describedby={requirement ? 'required-' + f.id : undefined} id={'resolution-' + f.id} value={resolution?.state ?? ''} onChange={e => edit(f.id, e.target.value, resolution?.explanation ?? '')}>
            <option value="">{t('Not resolved')}</option><option value="Fixed">{t('Fixed')}</option><option value="Disputed">{t('Disputed')}</option><option value="Left">{t('Left unchanged')}</option></select>
            <label htmlFor={'explanation-' + f.id}>{t('Explanation')}</label><textarea id={'explanation-' + f.id} rows={3} maxLength={2000} required={needsExplanation} aria-describedby={requirement ? 'required-' + f.id : undefined} value={resolution?.explanation ?? ''} onChange={e => edit(f.id, resolution?.state ?? '', e.target.value)} />
            {requirement && !run.frozen && <small className="finding-required" id={'required-' + f.id}>{t(requirement)}</small>}
          </fieldset>}
          </>}
        </article>
      })}
      {run.completedAt && <div className="actions resolution-actions">{!run.frozen && <button aria-describedby={error ? 'review-action-error' : undefined} disabled={busy || blocked || conflict || !unsavedResolutions || !allResolved} onClick={() => void action('review.resolve', { resolutions })}>{t('Save finding resolutions')}</button>}
        {!hasQuestionnaire && !awaitingQuestions && <button className="primary" aria-describedby={error ? 'review-action-error' : undefined} disabled={busy || blocked || conflict || !allResolved} onClick={() => void action('review.questions')}>{t(run.quizId && run.frozen ? 'Open questionnaire' : 'Start questionnaire')}</button>}</div>}
    </>}
    {error && <p id="review-action-error" className="error-banner">{t(error)}</p>}
    {conflict && <button type="button" disabled={busy || blocked} onClick={() => ask({
      title: t('Load saved resolutions'), subject: run.binding.repository.name, action: 'Replace resolutions',
      description: 'Unsaved resolutions and context in this window will be replaced by the saved review.',
      proceed: async ensure => {
        const saved = await api.query<ReviewRun>('work.review.get', { id: run.id })
        ensure()
        if (!saved || saved.id !== run.id || saved.revision < run.revision) throw new api.AgentError('confirmation_changed')
        clearNotice()
        changed(saved); setResolutions(saved.resolutions ?? []); setConflict(false); setError(null)
      },
    })}>{t('Load saved resolutions')}</button>}
  </section>
}
