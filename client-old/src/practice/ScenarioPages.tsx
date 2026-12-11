import { lazy, Suspense, useEffect, useRef, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { BookOpen, Braces, Network, RefreshCw, Save, Check, X, Play, CircleHelp } from 'lucide-react'
import { ApiError } from '../api'
import { t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { useLoad } from '../learning/useLoad'
const CodeEditor = lazy(() => import('./CodeEditor').then(module => ({ default: module.CodeEditor })))
import { ScenarioGraph } from './ScenarioGraph'
import { scenarioRequest, versionHeaders, traceText, type ScenarioAnswer, type ScenarioArticle, type ScenarioCard, type ScenarioRun, type CodeJob } from './scenarios'
import { QuizProgress, SaveIndicator, FeedbackPanel } from '@sensei/quiz-ui'
import './scenarios.css'

const icons = { 'message-ack': Network, 'di-scope': Braces, 'http-retry': RefreshCw }
export function ScenarioHome() {
  const locale = useLocale()
  const state = useLoad(async () => ({ cards: await scenarioRequest<ScenarioCard[]>(`/scenarios?locale=${locale}`), runs: await scenarioRequest<{ id: string; scenarioKey: string; completedAt: string | null }[]>('/runs') }), locale)
  return <section className="scenario-home"><header><h1>{t('Practical exercises')}</h1><p>{t('Model a system, repair code or compare failure cases.')}</p></header>
    {!state.data ? <p role={state.error ? 'alert' : 'status'}>{state.error ? t('Could not load exercises.') : t('Loading exercises…')} {state.error && <Button onClick={state.reload}>{t('Try again')}</Button>}</p> : <>
      <div className="scenario-catalogue">{state.data.cards.map((card, i) => { const Icon = icons[card.key as keyof typeof icons] ?? BookOpen; return <Link className="scenario-card" key={card.key} to={`/practice/scenarios/${card.key}`}><span className="scenario-card-icon"><Icon size={36} /></span><span className="scenario-card-number">0{i + 1}</span><span className="scenario-card-type">{t(card.layout === 'lesson' ? 'Mini-lesson' : 'Laboratory')}</span><h2>{card.title}</h2><p>{card.description}</p><span className="scenario-card-action">{t(card.layout === 'lesson' ? 'Read and practise' : 'Open exercise')}</span></Link> })}</div>
      {state.data.runs.some(r => !r.completedAt) && <section className="scenario-resume"><h2>{t('Saved practice')}</h2>{state.data.runs.filter(r => !r.completedAt).map(r => <Link key={r.id} to={`/practice/runs/${r.id}`}>{state.data!.cards.find(c => c.key === r.scenarioKey)?.title ?? r.scenarioKey}<span>{t('Resume')}</span></Link>)}</section>}
    </>}
  </section>
}

export function ScenarioIntroduction() {
  const { key } = useParams(), locale = useLocale(), navigate = useNavigate()
  const state = useLoad(() => scenarioRequest<ScenarioArticle>(`/scenarios/${key}?locale=${locale}`), `${key}:${locale}`)
  const [busy, setBusy] = useState(false), [error, setError] = useState(false)
  const operation = useRef(crypto.randomUUID())
  async function start() { setBusy(true); setError(false); try { const run = await scenarioRequest<ScenarioRun>('/runs', { method: 'POST', body: JSON.stringify({ operationId: operation.current, key, locale }) }); navigate(`/practice/runs/${run.id}`) } catch { setError(true) } finally { setBusy(false) } }
  if (!state.data) return <p role={state.error ? 'alert' : 'status'}>{state.error ? t('Could not load this exercise.') : t('Loading exercise…')}{state.error && <Button onClick={state.reload}>{t('Try again')}</Button>}</p>
  const article = state.data
  return <article className="scenario-intro"><Link to="/practice">{t('Practice')}</Link><header><span className="scenario-eyebrow">{t('Draft content · preview')}</span><h1>{article.title}</h1><p>{article.description}</p></header>
    {article.article.length > 0 && <div className="scenario-reading">{article.article.map((block, i) => block.kind === 'heading' ? <h2 key={i}>{block.text}</h2> : <p key={i}>{block.text}</p>)}</div>}
    <details className="scenario-sources"><summary>{t('Sources')}</summary><ul>{article.sources.map(url => <li key={url}><a href={url} target="_blank" rel="noreferrer">{new URL(url).hostname + new URL(url).pathname}</a></li>)}</ul></details>
    <div className="scenario-start"><p>{t('Only the new case changes the practice estimate. Hints reduce its weight. Work experience stays separate.')}</p><p>{t('Online practice. Drafts are saved to the server.')}</p><Button disabled={busy || !navigator.onLine} onClick={start}>{busy ? t('Starting…') : t('Start exercise')}<Play size={19} /></Button>{error && <p role="alert">{t('Could not start the exercise. Try again.')}</p>}</div>
  </article>
}

function sameAnswer(a: ScenarioAnswer, b: ScenarioAnswer) { return JSON.stringify({ ...a, jobId: null }) === JSON.stringify({ ...b, jobId: null }) }
export function ScenarioWorkspace() {
  const { id } = useParams()
  const state = useLoad(() => scenarioRequest<ScenarioRun>(`/runs/${id}`), id!)
  if (!state.data) return <p role={state.error ? 'alert' : 'status'}>{state.error ? t('Could not load saved practice.') : t('Loading exercise…')}{state.error && <Button onClick={state.reload}>{t('Try again')}</Button>}</p>
  return <Workspace key={state.data.id} initial={state.data} />
}
function Workspace({ initial }: { initial: ScenarioRun }) {
  useLocale()
  const [run, setRun] = useState(initial), runRef = useRef(run)
  const [answer, setAnswer] = useState(initial.current.state.answer), draft = useRef(answer)
  const [busy, setBusy] = useState(false), [error, setError] = useState(''), [saving, setSaving] = useState(false), [job, setJob] = useState<CodeJob | null>(null)
  const [online, setOnline] = useState(navigator.onLine)
  const queue = useRef(Promise.resolve()), alive = useRef(true), stepTitle = useRef<HTMLHeadingElement>(null)
  const locked = run.completed || run.current.phase === 'transfer' && (run.current.state.submitted || !!run.current.state.answer.jobId)
  const dirty = !sameAnswer(answer, run.current.state.answer)
  useEffect(() => { const on = () => setOnline(navigator.onLine); window.addEventListener('online', on); window.addEventListener('offline', on); return () => { window.removeEventListener('online', on); window.removeEventListener('offline', on) } }, [])
  useEffect(() => { alive.current = true; return () => { alive.current = false } }, [])
  useEffect(() => { const warn = (e: BeforeUnloadEvent) => { if (!sameAnswer(draft.current, runRef.current.current.state.answer)) e.preventDefault() }; window.addEventListener('beforeunload', warn); return () => window.removeEventListener('beforeunload', warn) }, [])
  function accept(next: ScenarioRun, replaceDraft = false) { runRef.current = next; if (alive.current) { setRun(next); if (replaceDraft) { draft.current = next.current.state.answer; setAnswer(draft.current); setJob(null) } } }
  function edit(next: ScenarioAnswer) { draft.current = next; setAnswer(next); setError('') }
  async function command(action: string, extra: Record<string, unknown> = {}) {
    const current = runRef.current
    const result = await scenarioRequest<ScenarioRun>(`/runs/${current.id}/commands`, { method: 'POST', headers: versionHeaders(current.version), body: JSON.stringify({ operationId: crypto.randomUUID(), action, ...extra }) })
    accept(result, action === 'next')
    if (action === 'next') requestAnimationFrame(() => stepTitle.current?.focus())
  }
  async function saveDraft() {
    if (sameAnswer(draft.current, runRef.current.current.state.answer)) return
    setSaving(true)
    try { await command('save', { answer: { ...draft.current, jobId: runRef.current.current.state.answer.jobId } }) } finally { if (alive.current) setSaving(false) }
  }
  function failure(e: unknown) { if (alive.current) setError(e instanceof ApiError && e.status === 412 ? 'This practice was changed in another tab. Reload before continuing.' : e instanceof ApiError && e.code === 'experiments_required' ? 'Run both failure experiments before checking the model.' : 'Could not save this action. Check the connection and try again.') }
  function perform(action: string, extra: Record<string, unknown> = {}) {
    setBusy(true); setError('')
    queue.current = queue.current.then(async () => { await saveDraft(); await command(action, extra) }).catch(failure).finally(() => { if (alive.current) setBusy(false) })
  }
  useEffect(() => {
    if (!dirty || !online || locked) return
    const timer = setTimeout(() => { queue.current = queue.current.then(saveDraft).catch(failure) }, 650)
    return () => clearTimeout(timer)
    // The draft is kept in a ref so queued saves never overwrite newer edits.
  }, [answer, dirty, online, locked])
  async function runTests() {
    setBusy(true); setError('')
    queue.current = queue.current.then(async () => {
      await saveDraft(); const current = runRef.current
      const started = await scenarioRequest<CodeJob>(`/runs/${current.id}/code-tests`, { method: 'POST', headers: versionHeaders(current.version) })
      setJob(started); accept(await scenarioRequest<ScenarioRun>(`/runs/${current.id}`))
    }).catch(failure).finally(() => { if (alive.current) setBusy(false) })
  }
  const pendingJob = job?.state === 'Queued' || job?.state === 'Running'
  useEffect(() => {
    const jobId = job?.id ?? run.current.state.answer.jobId
    if (!jobId || job && !pendingJob) return
    let disposed = false
    const poll = async () => { try { const updated = await scenarioRequest<CodeJob>(`/code-tests/${jobId}`); if (!disposed) { setJob(updated); if (!['Queued', 'Running'].includes(updated.state) && runRef.current.current.phase === 'transfer') accept(await scenarioRequest<ScenarioRun>(`/runs/${runRef.current.id}`)) } } catch (e) { if (!disposed) failure(e) } }
    void poll(); const timer = setInterval(() => { void poll() }, 1000)
    return () => { disposed = true; clearInterval(timer) }
  }, [job?.id, pendingJob, run.current.state.answer.jobId])
  async function cancelTest() { if (job) { try { await scenarioRequest(`/code-tests/${job.id}`, { method: 'DELETE' }); setJob({ ...job, state: 'Cancelled', passed: null }) } catch (e) { failure(e) } } }
  const current = run.current, feedback = current.state.feedback
  const displayFeedback = feedback === 'prediction_matched' ? t('The prediction matches the experiment.') : feedback === 'prediction_differed' ? t('The experiment differs from the prediction. Compare the event trace.') : feedback
  return <article className={`scenario-workspace scenario-${run.layout}`}>
    <header className="scenario-workspace-header"><Link to="/practice">{t('Practice')}</Link><SaveIndicator icon={<Save size={15} />} text={saving || dirty ? t('Saving draft…') : t('Saved to server')} /><h1>{run.title}</h1><QuizProgress count={run.stepCount} current={run.step} label={t('Exercise progress')} className="scenario-progress" /></header>
    {!online && <p role="alert">{t('Reconnect to save the draft and run checks. This exercise requires the server.')}</p>}
    {run.completed ? <section className="scenario-completion"><Check size={44} /><h2>{t('Practice completed')}</h2><p>{t('The new case was recorded in the practice estimate. Work experience was not changed.')}</p><p>{t('Evidence weight: {weight}', { weight: current.state.help === 0 ? '1' : current.state.help === 1 ? '0.5' : '0.25' })}</p><Link className="scenario-card-action" to="/profile">{t('View concept estimates')}</Link><Link to="/practice">{t('Other exercises')}</Link></section> : <>
      <div className="scenario-step-heading"><h2 ref={stepTitle} tabIndex={-1}>{current.title}</h2><p className="scenario-phase">{t(current.phase === 'transfer' ? 'New case · changes practice estimate' : 'Learning · no estimate change')}</p><p>{current.prompt}</p></div>
      <div className="scenario-work-area">
        {current.kind === 'choice' && <fieldset className="scenario-choices" disabled={locked || busy}><legend className="sr-only">{t('Choose an action')}</legend>{current.options.map((option, i) => <label key={option.id} className={answer.choice === option.id ? 'is-selected' : ''}><input type="radio" name="scenario-choice" value={option.id} checked={answer.choice === option.id} onChange={() => edit({ ...answer, choice: option.id })} /><span>{i + 1}</span><strong>{option.text}</strong></label>)}</fieldset>}
        {current.kind === 'graph' && <ScenarioGraph answer={answer} onChange={edit} disabled={locked || busy} training={current.phase === 'learning'} experiment={(failure, prediction) => perform('experiment', { failure, prediction })} />}
        {current.kind === 'code' && <><div className="scenario-code-toolbar"><strong>Solution.cs</strong><span>C# · .NET 10</span></div><Suspense fallback={<p role="status">{t('Loading editor…')}</p>}><CodeEditor value={answer.source ?? ''} onChange={source => edit({ ...draft.current, source })} disabled={locked} label={t('C# solution editor')} /></Suspense><div className="scenario-test-actions">{current.phase === 'learning' && <Button onClick={runTests} disabled={busy || pendingJob || locked || !online}><Play size={18} />{t('Compile and run tests')}</Button>}{pendingJob && <Button variant="secondary" onClick={cancelTest}>{t('Cancel tests')}</Button>}</div>{job && <section className="scenario-test-result" aria-live="polite"><strong>{t(job.state === 'Queued' ? 'Tests queued' : job.state === 'Running' ? 'Compiling and running tests…' : job.passed === true ? 'Behavioral tests passed' : job.passed === false ? 'Behavioral tests failed' : 'Tests did not complete')}</strong>{job.output && <pre>{job.output}</pre>}</section>}</>}
        {current.state.trace && <ol className="scenario-trace" aria-label={t('Event trace')}>{current.state.trace.map((event, i) => <li key={`${event}-${i}`} className={event === 'effect_duplicated' || event === 'effect_missing' || event === 'invalid_connections' ? 'is-error' : ''}><span>{i + 1}</span>{t(traceText[event] ?? event)}</li>)}</ol>}
      </div>
      {displayFeedback && <FeedbackPanel className={`scenario-feedback ${current.state.correct === false ? 'is-incorrect' : ''}`}><h3>{current.state.submitted ? <>{current.state.correct ? <Check size={20} /> : <X size={20} />}{t(current.state.correct ? 'Answer checked' : 'Review the result')}</> : t('Feedback')} </h3><pre>{displayFeedback}</pre>{current.state.help > 0 && <p>{t('Evidence weight: {weight}', { weight: current.state.help === 1 ? '0.5' : '0.25' })}</p>}</FeedbackPanel>}
      {error && <div role="alert"><p>{t(error)}</p>{error.startsWith('This practice') && <Button onClick={() => window.location.reload()}>{t('Reload saved practice')}</Button>}</div>}
      <footer className="scenario-actions"><div><Button variant="ghost" disabled={busy || locked || !online} onClick={() => perform('hint')}><CircleHelp size={18} />{t('Hint')}</Button><Button variant="ghost" disabled={busy || locked || !online} onClick={() => perform('reference')}>{t('Show reference')}</Button></div><Button disabled={busy || !online || pendingJob || current.kind === 'choice' && !answer.choice || current.kind === 'code' && current.phase === 'learning' && !job?.passed && job?.passed !== false} onClick={() => current.kind === 'code' && current.phase === 'transfer' && !current.state.submitted ? void runTests() : perform(current.state.submitted && !dirty ? 'next' : 'submit')}>{busy ? t('Saving…') : current.state.submitted && !dirty ? t(run.step === run.stepCount - 1 ? 'Finish practice' : 'Next step') : t(current.phase === 'transfer' ? 'Submit new case' : 'Check answer')}</Button></footer>
    </>}
  </article>
}
