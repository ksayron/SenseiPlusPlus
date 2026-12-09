import { useEffect, useState } from 'react'
import { ShieldCheck, RefreshCw } from 'lucide-react'
import * as api from './api'
import type { ReviewRun, Resolution, Quiz } from './api'
import { ExternalContextView } from './ExternalContextPicker'
import en from './i18n/en.json'

type T = (key: keyof typeof en) => string
const states: Record<string, keyof typeof en> = { Prepared: 'Review prepared', Reviewing: 'Review interrupted or running', NeedsContext: 'Additional context requested', Completed: 'Review completed', Incomplete: 'Review incomplete', Partial: 'Partial review', Failed: 'Review failed', Cancelled: 'Review cancelled' }
const stages: Record<string, keyof typeof en> = { Validate: 'Check repository access and staged changes', Analyze: 'Analyze staged changes', Context: 'Check requested context', Verify: 'Verify the staged snapshot', Done: 'Review saved' }
const recovery = new Map<string, keyof typeof en>([
  ['work_model_unavailable', 'The model is unavailable. Retry the review later.'],
  ['work_model_rate_limited', 'The model received too many requests. Wait before retrying the review.'],
  ['work_model_quota_unavailable_contact_manager', 'The model quota is unavailable. Ask the project manager to check the quota before retrying.'],
  ['work_model_outcome_unknown_explicit_retry_required', 'The model may have received the request. It wasn’t sent again. Retry only if you want to send another request.'],
  ['stage_changed_preview_again', 'The staged changes no longer match this review. Preview the current changes and start a new review.'],
  ['cancelled', 'The review was cancelled. Start it again when you’re ready.'],
  ['review_not_completed', 'The review stopped before completion. Check the saved review before deciding whether to retry.'],
  ['review_context_round_limit', 'The review reached the context request limit. Check which context is missing before retrying.'],
])
type Status = Pick<ReviewRun, 'id' | 'revision' | 'state' | 'stage' | 'progress'>
const severities: Record<string, keyof typeof en> = { Info: 'Information', Low: 'Low severity', Medium: 'Medium severity', High: 'High severity' }
const confidences: Record<string, keyof typeof en> = { Low: 'Low confidence', Medium: 'Medium confidence', High: 'High confidence' }
export function CodeReviewPanel({ run, t, changed, questionnaire, activity, dirty, blocked, hasQuestionnaire }: { run: ReviewRun; t: T; changed: (r: ReviewRun) => void; questionnaire: (q: Quiz) => void; activity: (v: boolean) => void; dirty: (v: boolean) => void; blocked: boolean; hasQuestionnaire: boolean }) {
  const [resolutions, setResolutions] = useState<Resolution[]>(run.resolutions ?? [])
  const [busy, setBusy] = useState(false), [error, setError] = useState('')
  const [context, setContext] = useState<Record<string, string>>({})
  const [conflict, setConflict] = useState(false)
  const [monitor, setMonitor] = useState(false)
  const [snapshot, setSnapshot] = useState<Status | null>(null)
  const status = snapshot?.id === run.id && snapshot.revision > run.revision ? snapshot : run
  const percent = status.progress ?? (status.state === 'Completed' ? 100 : 0)
  useEffect(() => {
    if (!monitor && !(blocked && !run.completedAt) && (run.state !== 'Reviewing' || !api.pendingOperation())) return
    let stopped = false, timer: ReturnType<typeof setTimeout>
    async function inspect() {
      try {
        const next = await api.query<Status>('work.review.progress', { id: run.id })
        if (!stopped && next?.id === run.id) {
          setSnapshot(next)
          if (next.revision > run.revision && ['Completed', 'Partial', 'Failed', 'Cancelled', 'NeedsContext'].includes(next.state)) {
            const full = await api.query<ReviewRun>('work.review.get', { id: run.id })
            if (!stopped && full?.id === run.id && full.revision >= next.revision) changed(full)
            return
          }
        }
      } catch { /* Polling is read-only; do not retry a mutation. */ }
      if (!stopped) timer = setTimeout(inspect, 750)
    }
    void inspect()
    return () => { stopped = true; clearTimeout(timer) }
  }, [monitor, blocked, run.id, run.state, run.completedAt, run.revision, changed])
  const modified = JSON.stringify(resolutions) !== JSON.stringify(run.resolutions ?? []) || Object.values(context).some(Boolean)
  useEffect(() => { dirty(modified); return () => dirty(false) }, [modified, dirty])
  const allResolved = (run.findings ?? []).every(f => resolutions.some(r => r.findingId === f.id && (r.state === 'Fixed' || r.explanation.trim())))
  const unsavedResolutions = JSON.stringify(resolutions) !== JSON.stringify(run.resolutions ?? [])
  function edit(id: string, state: string, explanation: string) {
    setResolutions(rows => [...rows.filter(r => r.findingId !== id), ...(state ? [{ findingId: id, state, explanation }] : [])])
  }
  async function action(method: string, params: object = {}) {
    setMonitor(method === 'review.run'); setBusy(true); activity(true); setError('')
    try {
      let current = run
      if (method === 'review.questions' && unsavedResolutions) current = await api.run<ReviewRun>('work.review.resolve', { id: run.id, revision: run.revision, resolutions })
      const result = await api.run<ReviewRun | Quiz>('work.' + method, { id: current.id, revision: current.revision, ...params })
      if (method === 'review.questions') questionnaire(result as Quiz)
      else { const next = result as ReviewRun; changed(next); setResolutions(next.resolutions ?? []); setContext({}) }
    } catch (e) {
      const code = e instanceof api.AgentError ? e.code : 'request_failed'; setError(code); if (code === 'review_revision_changed') setConflict(true)
      // Recover the persisted attempt/error state after a failed or uncertain provider call.
      try { changed(await api.query<ReviewRun>('work.review.get', { id: run.id })) } catch { /* Keep the current local view. */ }
    } finally { setMonitor(false); setBusy(false); activity(false) }
  }
  return <section className="technical-review" aria-labelledby="technical-review-heading">
    <div className="section-toolbar"><h2 id="technical-review-heading"><ShieldCheck size={21} />{t('Technical review')}</h2><span role="status">{t(states[status.state] ?? 'Review incomplete')}</span></div>
    <div className="review-progress"><label htmlFor="technical-review-progress">{t('Review stages')} · {percent}%</label>{' '}
      <progress id="technical-review-progress" max={100} value={percent} />{' '}
      {status.stage && stages[status.stage] && <span role="status">{t(stages[status.stage])}</span>}
    </div>
    <p className="work-context">{run.binding.repository.projectName} / {run.binding.repository.name} · {run.binding.model.model}</p>
    {run.binding.externalContext && <ExternalContextView snapshot={run.binding.externalContext} t={t} />}
    {error && error !== run.error && <p role="alert" className="error-banner">{t(recovery.get(error) ?? 'Could not complete the review action. Saved findings remain available. Reload or retry explicitly.')}</p>}
    {conflict && <button onClick={() => { if (confirm(t('Replace unsaved resolutions with the saved version?'))) { setResolutions(run.resolutions ?? []); setContext({}); setConflict(false); setError('') } }}>{t('Load saved resolutions')}</button>}
    {run.error && <p role="status">{t(recovery.get(run.error) ?? 'The review stopped before completion. Check the saved review before deciding whether to retry.')}</p>}
    {busy && <p role="status">{t('Working…')}</p>}
    {!run.completedAt && <>
      {run.binding.rules.requests.filter(r => r.state === 'Pending').map(r => <section key={r.id} className="review-context-request">
        <h3>{t('Missing context')}: <code>{r.path}</code></h3><p>{r.reason}</p>{r.unavailableReason && <code>{r.unavailableReason}</code>}
        <label htmlFor={'context-' + r.id}>{t('Provide permitted context')}</label><textarea id={'context-' + r.id} rows={5} maxLength={65536} value={context[r.id] ?? ''} disabled={busy || blocked || conflict} onChange={e => setContext({ ...context, [r.id]: e.target.value })} />
        <button disabled={busy || blocked || conflict || !context[r.id]?.trim()} onClick={() => void action('review.provide', { requestId: r.id, text: context[r.id] })}>{t('Save context locally')}</button>
      </section>)}
      <div className="actions"><button className="primary" disabled={busy || blocked || conflict} onClick={() => void action('review.run')}><RefreshCw size={17} />{t('Run code review')}</button>
        {run.binding.rules.requests.some(r => r.state === 'Pending') && <button disabled={busy || blocked || conflict} onClick={() => void action('review.run', { limited: true })}>{t('Continue with available context')}</button>}</div>
    </>}
    {(run.limitations?.length || run.binding.rules.limitations.length) ? <details open className="review-limits"><summary>{t('Review limitations')}</summary><ul>{[...new Set([...(run.limitations ?? []), ...run.binding.rules.limitations])].map(x => <li key={x}>{x}</li>)}</ul></details> : null}
    {run.state === 'Partial' && <p role="alert">{t('Only saved findings are shown. Retry the review to start the questionnaire.')}</p>}
    {(run.completedAt || run.state === 'Partial') && <>
      {run.completedAt && !run.findings?.length && <p>{t('No findings in the reviewed content. Coverage limitations still apply.')}</p>}
      {run.completedAt && !!run.findings?.length && <p>{t('Findings are model suggestions. Record a resolution for each finding before starting the questionnaire.')}</p>}
      {run.findings?.map(f => {
        const resolution = resolutions.find(r => r.findingId === f.id)
        return <article key={f.id} className="review-finding">
          <div className="finding-meta"><span>{t(severities[f.severity] ?? 'Information')}</span><span>{t(confidences[f.confidence] ?? 'Low confidence')}</span><code>{f.path} · {t('Preview line')} {f.sourceLine}</code></div>
          <h3>{f.message}</h3><p className="report-prose">{f.reason}</p><p className="report-prose">{f.suggestedAction}</p>
          {!!f.limitations.length && <ul>{f.limitations.map((x, i) => <li key={i}>{x}</li>)}</ul>}
          {f.patch && <details><summary>{t('Optional patch suggestion')}: {f.patch.title}</summary><p>{t('Patch suggestions are optional and are not applied by the agent.')}</p>{f.patch.edits.map((e, i) => <div key={i}><code>{e.path}</code><pre className="review-patch"><code>{'- ' + e.before + '\n+ ' + e.after}</code></pre></div>)}</details>}
          {run.completedAt && <fieldset disabled={busy || blocked || conflict || run.frozen} className="review-resolution"><label htmlFor={'resolution-' + f.id}>{t('Finding resolution')}</label><select id={'resolution-' + f.id} value={resolution?.state ?? ''} onChange={e => edit(f.id, e.target.value, resolution?.explanation ?? '')}>
            <option value="">{t('Not resolved')}</option><option value="Fixed">{t('Fixed')}</option><option value="Disputed">{t('Disputed')}</option><option value="Left">{t('Left unchanged')}</option></select>
            <label htmlFor={'explanation-' + f.id}>{t('Explanation')}</label><textarea id={'explanation-' + f.id} rows={3} maxLength={2000} required={resolution?.state === 'Disputed' || resolution?.state === 'Left'} value={resolution?.explanation ?? ''} onChange={e => edit(f.id, resolution?.state ?? '', e.target.value)} />
          </fieldset>}
        </article>
      })}
      {run.completedAt && <div className="actions">{!run.frozen && <button disabled={busy || blocked || conflict || !unsavedResolutions || !allResolved} onClick={() => void action('review.resolve', { resolutions })}>{t('Save finding resolutions')}</button>}
        {!hasQuestionnaire && <button className="primary" disabled={busy || blocked || conflict || !allResolved || Object.values(context).some(Boolean)} onClick={() => void action('review.questions')}>{t(run.quizId ? 'Open questionnaire' : 'Start questionnaire')}</button>}</div>}
    </>}
  </section>
}
