import { Loading } from './Loading'
import { useEffect, useRef, useState } from 'react'
import { Circle, CircleAlert, CircleCheck, CircleDashed, CircleHelp, CircleMinus, CirclePause, LoaderCircle } from 'lucide-react'
import { cancel, type ReviewRun } from './api'
import en from './i18n/en.json'

type T = (key: keyof typeof en) => string
export type ReviewStatus = Pick<ReviewRun, 'id' | 'revision' | 'state' | 'stage'>
type Props = { t: T; run?: ReviewRun; status?: ReviewStatus; unavailable?: boolean }
const styles = {
  done: [CircleCheck, 'Done'], running: [LoaderCircle, 'Running'], pending: [CircleDashed, 'Not started'],
  error: [CircleAlert, 'Failed'], skipped: [CircleMinus, 'Skipped'], paused: [CirclePause, 'Waiting for input'],
  unknown: [CircleHelp, 'Outcome unknown'], stopped: [Circle, 'Not reached'], cancelled: [CircleMinus, 'Review cancelled'],
} as const
type State = keyof typeof styles

// Standalone adaptation of the shadcn Trace line/icon/title/description pattern:
// https://ui.shadcn.com/docs/components/base/trace. No UI framework or model events required.
function TraceLine({ step, state, title, t }: { step: string; state: State; title: keyof typeof en; t: T }) {
  const [Icon, label] = styles[state]
  return <li data-step={step} data-status={state} aria-current={state === 'running' ? 'step' : undefined}>
    <Icon aria-hidden size={17} /><span>{t(title)}</span><small>{t(label)}</small>
  </li>
}

export function ReviewTrace({ run, status, unavailable, t, live = false }: Props & { live?: boolean }) {
  // A persisted Reviewing record alone does not prove a model request is still live.
  // Validate and Verify are required; Context is conditional and can loop back to Analyze.
  const state = status?.state
  const stage = state === 'Prepared' ? null : status?.stage
  const saved = state === 'Completed' && !!run?.completedAt
  const questionState: State = run?.quizId ? 'done' : stage === 'QuestionsFailed' ? 'error'
    : stage === 'QuestionsCancelled' ? 'cancelled'
    : stage === 'Questions' ? (live && !unavailable ? 'running' : 'unknown')
    : saved ? 'skipped' : state === 'Failed' || state === 'Partial' || state === 'Cancelled' ? 'stopped' : 'pending'
  const failed = state === 'Failed' || state === 'Partial'
  const stopped = failed || state === 'Cancelled' || state === 'NeedsContext'
  const waiting = live && !unavailable && state === 'Reviewing'
  const current: State = state === 'NeedsContext' ? 'paused' : state === 'Cancelled' ? 'cancelled'
    : run?.error === 'work_model_outcome_unknown_explicit_retry_required' && state === run.state ? 'unknown'
    : failed ? 'error' : waiting ? 'running' : 'unknown'
  const later: State = stopped ? 'stopped' : 'pending'
  const verifiedResponse = saved || stage === 'Verify'
  const analyzed = stage === 'Analyze' || stage === 'Context' || verifiedResponse
  const validation: State = analyzed ? 'done' : stage === 'Validate' ? current
    : unavailable || (state && state !== 'Prepared') ? 'unknown' : 'pending'
  const model: State = verifiedResponse ? 'done' : stage === 'Analyze' ? current
    : stage === 'Context' ? 'done' : later
  return <ol className="review-trace" aria-label={t('Review stages')}>
    <TraceLine step="prepare" state={run ? 'done' : 'running'} title={run ? 'Review preparation' : 'Preparing review…'} t={t} />
    {run && <TraceLine step="task" state={run.binding.externalContext || run.binding.contextNote ? 'done' : 'skipped'}
      title={run.binding.externalContext ? 'Approved task context' : run.binding.contextNote ? 'Reviewer note' : 'No task context selected'} t={t} />}
    <TraceLine step="Validate" state={validation} title="Repository access and staged changes" t={t} />
    <TraceLine step="Analyze" state={model} title={model === 'running' ? 'Waiting for the company model' : stage === 'Context' ? 'Model requested more context' : 'Company model review'} t={t} />
    {stage === 'Context' && <TraceLine step="Context" state={current} title="Check requested context" t={t} />}
    <TraceLine step="Verify" state={saved ? 'done' : stage === 'Verify' ? current : later} title="Staged snapshot verification" t={t} />
    <TraceLine step="Done" state={saved ? 'done' : later} title={saved ? 'Review saved' : 'Local review result'} t={t} />
    <TraceLine step="Questions" state={questionState} title={questionState === 'done' ? 'Questions ready' : questionState === 'running' ? 'Generating questions…' : 'Question generation'} t={t} />
  </ol>
}

export function ReviewWait({ run, status, unavailable, t, startedAt, minimize }: Props & { startedAt?: number; minimize?: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null)
  const [elapsed, setElapsed] = useState(() => startedAt ? Math.max(0, Math.floor((Date.now() - startedAt) / 1000)) : 0)
  useEffect(() => {
    const d = dialog.current
    d?.showModal()
    const start = startedAt ?? Date.now()
    const timer = setInterval(() => setElapsed(Math.max(0, Math.floor((Date.now() - start) / 1000))), 1000)
    return () => { clearInterval(timer); d?.close() }
  }, [startedAt])
  return <dialog ref={dialog} className="review-wait" aria-labelledby="review-wait-title" onCancel={e => { e.preventDefault(); minimize?.() }}>
    <div className="trace-card">
      <div className="trace-heading"><h2 id="review-wait-title">{t('Review stages')}</h2>
        <span role="timer">{Math.floor(elapsed / 60)}:{String(elapsed % 60).padStart(2, '0')}</span>
      </div>
      {run && <p className="trace-model">{run.binding.repository.name} · {run.binding.model.model}</p>}
      <progress aria-label={t('Review stages')} />
      <div aria-live="polite" aria-atomic="false">
        <ReviewTrace run={run} status={status} unavailable={unavailable} live t={t} />
        {run && (unavailable || !status || status.state === 'Prepared') &&
          (unavailable ? <p>{t('Review status unavailable')}</p> : <Loading label={t('Checking review status…')} />)}
      </div>
      <div className="trace-actions">{minimize && <button className="primary" onClick={minimize}>{t('Show findings')}</button>}<button onClick={() => void cancel().catch(() => {})}>{t('Cancel operation')}</button></div>
    </div>
  </dialog>
}
