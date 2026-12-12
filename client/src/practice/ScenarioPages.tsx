import { LoadingState, Spinner } from '../components/ui/loading'
import { lazy, Suspense, useEffect, useRef, useState } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { BookOpen, Braces, Network, RefreshCw, Save, Check, X, Play, CircleHelp } from 'lucide-react'
import { ApiError, getOwnerId } from '../api'
import { useAccount } from '../auth/AccountContext'
import { dateTime, t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { useLoad } from '../learning/useLoad'
import { ScenarioGraph } from './ScenarioGraph'
import { scenarioRequest, versionHeaders, traceText, type ScenarioArticle, type ScenarioCard, type ScenarioRun, type CodeJob } from './scenarios'
import { usePracticeCommands } from './usePracticeCommands'
import { purgeDrafts } from './practiceDraft'
import { QuizProgress, SaveIndicator, FeedbackPanel } from '@sensei/quiz-ui'
import './scenarios.css'
import './practice-recovery.css'

const CodeEditor = lazy(() => import('./CodeEditor').then(module => ({ default: module.CodeEditor })))
const icons = { 'message-ack': Network, 'di-scope': Braces, 'http-retry': RefreshCw }
type HistoryRow = { id: string; scenarioKey: string; createdAt?: string; completedAt: string | null }
const loadCards = (locale: string) => scenarioRequest<ScenarioCard[]>(`/scenarios?locale=${locale}`)
const runnerUnavailable = 'The C# test runner is unavailable.'

if (typeof window !== 'undefined') window.addEventListener('sensei-owner-change', () => purgeDrafts(getOwnerId()))

function useOrigin() {
  const [params] = useSearchParams()
  const origin = params.get('returnTo') ?? ''
  if (!/^\/(learn(\/|\?|$)|profile\/concepts\/)/.test(origin)) return ''
  const url = new URL(origin, location.origin)
  return url.origin === location.origin && /^(\/learn(\/|$)|\/profile\/concepts\/)/.test(url.pathname)
    ? url.pathname + url.search + url.hash : ''
}
const withOrigin = (path: string, origin: string) => origin ? path + '?' + new URLSearchParams({ returnTo: origin }) : path
function BackLinks({ origin }: { origin: string }) {
  return <div className="practice-back">
    <Link to={withOrigin('/practice', origin)}>{t('Practice')}</Link>
    {origin && <Link to={origin}>{t(origin.startsWith('/profile/') ? 'Back to concept' : 'Back to reading')}</Link>}
  </div>
}
function Notice({ message, reload }: { message: string; reload?: () => void }) {
  return <div className="practice-notice">
    <p role="alert">{t(message)}</p>
    {reload && <Button variant="outline" onClick={reload}><RefreshCw data-icon="inline-start" />{t('Try again')}</Button>}
  </div>
}

function History({ rows, cards, completed = false, origin }: {
  rows: HistoryRow[]; cards: ScenarioCard[]; completed?: boolean; origin: string
}) {
  if (!rows.length) return null
  return <section className={completed ? 'scenario-resume scenario-history' : 'scenario-resume'}>
    <h2>{t(completed ? 'Recent results' : 'Saved practice')}</h2>
    {rows.map(row => {
      const date = row.completedAt ?? row.createdAt
      return <Link key={row.id} to={withOrigin('/practice/runs/' + row.id, origin)}>
        <div>{cards.find(c => c.key === row.scenarioKey)?.title ?? row.scenarioKey}
          {date && <time dateTime={date}>{dateTime(date)}</time>}</div>
        <span>{t(completed ? 'View result' : 'Resume')}</span>
      </Link>
    })}
  </section>
}

export function ScenarioHome() {
  const locale = useLocale(), owner = useAccount().id, origin = useOrigin()
  const catalogue = useLoad(async () => {
    try { return await loadCards(locale) }
    catch (e) { if (e instanceof ApiError && e.status === 404) return null; throw e }
  }, owner + ':' + locale)
  const history = useLoad(() => scenarioRequest<HistoryRow[]>('/runs'), owner)
  const cards = Array.isArray(catalogue.data) ? catalogue.data : []
  const rows = Array.isArray(history.data) ? history.data : []
  return <section className="scenario-home"><header>
    <h1>{t('Practical exercises')}</h1>
    {origin && <Link to={origin}>{t(origin.startsWith('/profile/') ? 'Back to concept' : 'Back to reading')}</Link>}
  </header>
    {catalogue.data === null ? <p role="status">{t('Practice is not enabled on this server.')}</p> : <>
      {history.error ? <Notice message="Could not load practice history." reload={history.reload} />
        : !history.data ? <LoadingState label={t('Loading saved practice…')} />
        : <History rows={rows.filter(r => !r.completedAt)} cards={cards} origin={origin} />}
      {catalogue.error ? <Notice message="Could not load exercises." reload={catalogue.reload} />
        : !catalogue.data ? <LoadingState label={t('Loading exercises…')} layout="cards" />
        : !cards.length ? <div className="practice-notice">
          <p role="status">{t('No exercises are available yet.')}</p>
          <Link to="/learn/materials">{t('Open material library')}</Link>
        </div> : <div className="scenario-catalogue">{cards.map((card, i) => {
          const Icon = icons[card.key as keyof typeof icons] ?? BookOpen
          const unavailable = card.key === 'di-scope' && !card.codeAvailable
          return <Link className="scenario-card" key={card.key} to={withOrigin('/practice/scenarios/' + card.key, origin)}>
            <span className="scenario-card-icon"><Icon size={36} /></span>
            <span className="scenario-card-number">0{i + 1}</span>
            <span className="scenario-card-type">{t(card.layout === 'lesson' ? 'Mini-lesson' : 'Laboratory')}</span>
            <h2>{card.title}</h2><p>{card.description}</p>
            {unavailable ? <span className="practice-unavailable">{t(runnerUnavailable)}</span>
              : <span className="scenario-card-action">{t(card.layout === 'lesson' ? 'Read and practise' : 'Open exercise')}</span>}
          </Link>
        })}</div>}
      <History rows={rows.filter(r => r.completedAt)} cards={cards} completed origin={origin} />
    </>}
  </section>
}

// The availability flag describes the runner, not the entire catalogue.
function useRunner(required: boolean) {
  const locale = useLocale(), owner = useAccount().id
  const [probe, setProbe] = useState(0)
  const state = useLoad(async () => !required || (await loadCards(locale)).some(card => card.key === 'di-scope' && card.codeAvailable === true),
    JSON.stringify([owner, required, locale, probe]))
  return { ready: !required || (!state.error && state.data === true), checking: required && !state.error && state.data === undefined, reload: () => setProbe(n => n + 1) }
}

export function ScenarioIntroduction() {
  const { key } = useParams(), locale = useLocale(), navigate = useNavigate(), owner = useAccount().id
  const origin = useOrigin()
  const state = useLoad(() => scenarioRequest<ScenarioArticle>(`/scenarios/${key}?locale=${locale}`), JSON.stringify([owner, key, locale]))
  const runner = useRunner(key === 'di-scope')
  const [busy, setBusy] = useState(false), [error, setError] = useState(false)
  const operation = useRef<{ identity: string; operationId: string } | null>(null)
  async function start() {
    if (!runner.ready || busy || getOwnerId() !== owner) return
    const identity = JSON.stringify([owner, key, locale])
    if (operation.current?.identity !== identity) operation.current = { identity, operationId: crypto.randomUUID() }
    setBusy(true); setError(false)
    try {
      if (key === 'di-scope' && !(await loadCards(locale)).some(c => c.key === key && c.codeAvailable === true)) {
        runner.reload()
        return
      }
      if (getOwnerId() !== owner) return
      const run = await scenarioRequest<ScenarioRun>('/runs', { method: 'POST', body: JSON.stringify({ operationId: operation.current.operationId, key, locale }) })
      navigate(withOrigin('/practice/runs/' + run.id, origin))
    } catch { setError(true) } finally { setBusy(false) }
  }
  if (!state.data) return state.error ? <><BackLinks origin={origin} /><Notice message="Could not load this exercise." reload={state.reload} /></>
    : <LoadingState label={t('Loading exercise…')} layout="detail" />
  const article = state.data
  return <article className="scenario-intro"><BackLinks origin={origin} />
    <header><span className="scenario-eyebrow">{t('Draft content · preview')}</span><h1>{article.title}</h1><p>{article.description}</p></header>
    {article.article.length > 0 && <div className="scenario-reading">{article.article.map((block, i) => block.kind === 'heading' ? <h2 key={i}>{block.text}</h2> : <p key={i}>{block.text}</p>)}</div>}
    {article.sources.length > 0 && <details className="scenario-sources"><summary>{t('Sources')}</summary><ul>{article.sources.map(url => <li key={url}><a href={url} target="_blank" rel="noreferrer">{new URL(url).hostname + new URL(url).pathname}</a></li>)}</ul></details>}
    {runner.checking ? <LoadingState label={t('Checking the C# test runner…')} />
      : !runner.ready ? <Notice message={runnerUnavailable} reload={runner.reload} />
      : <div className="scenario-start">
        <p>{t('Only the new case changes the practice estimate. Hints reduce its weight. Work experience stays separate.')}</p>
        <p>{t('Online practice. Drafts are saved to the server.')}</p>
        <Button disabled={busy} onClick={start}>{busy && <Spinner data-icon="inline-start" />}{t('Start exercise')}{!busy && <Play size={19} />}</Button>
        {error && <p role="alert">{t('Could not start the exercise. Try again.')}</p>}
      </div>}
  </article>
}

export function ScenarioWorkspace() {
  const { id } = useParams(), owner = useAccount().id
  const state = useLoad(() => scenarioRequest<ScenarioRun>(`/runs/${id}`), owner + ':' + id)
  if (!state.data) return state.error ? <Notice message="Could not load saved practice." reload={state.reload} />
    : <LoadingState label={t('Loading exercise…')} layout="detail" />
  return <Workspace key={owner + ':' + state.data.id} initial={state.data} />
}

function Workspace({ initial }: { initial: ScenarioRun }) {
  const origin = useOrigin()
  const [job, setJob] = useState<CodeJob | null>(null)
  const stepTitle = useRef<HTMLHeadingElement>(null)
  const { run, answer, dirty, failure, busy, saving, online, locked, blocked, guard, edit, perform, accept, fail, resolveConflict } =
    usePracticeCommands(initial, () => { setJob(null); requestAnimationFrame(() => stepTitle.current?.focus()) })
  const current = run.current, feedback = current.state.feedback
  const runner = useRunner(!run.completed && run.scenarioKey === 'di-scope' && !current.state.submitted)
  const runnerDown = !runner.ready || failure === 'unavailable'
  const pendingJob = job?.state === 'Queued' || job?.state === 'Running'
  const activeJob = dirty ? undefined : job?.id ?? current.state.answer.jobId
  const displayFeedback = feedback === 'prediction_matched' ? t('The prediction matches the experiment.') : feedback === 'prediction_differed' ? t('The experiment differs from the prediction. Compare the event trace.') : feedback
  const saved = failure === 'uncertain' || failure === 'stale' || failure === 'conflict' || dirty && (!online || failure === 'rejected')
    ? t('Not saved to server') : saving || dirty ? t('Saving draft…') : t('Saved to server')
  const canAdvance = current.state.submitted && !dirty
  const canCheck = current.kind === 'code' ? !runnerDown && (current.phase === 'transfer' || job?.passed != null)
    : current.kind !== 'choice' || !!answer.choice

  function runTests() {
    if (runnerDown || pendingJob) return
    void perform('tests', {}, async snapshot => {
      const started = await scenarioRequest<CodeJob>(`/runs/${snapshot.id}/code-tests`, { method: 'POST', headers: versionHeaders(snapshot.version) })
      setJob(started)
      accept(await scenarioRequest<ScenarioRun>(`/runs/${snapshot.id}`))
    })
  }
  useEffect(() => {
    if (!activeJob || (job && !pendingJob) || run.completed || !online) return
    let disposed = false, timer: ReturnType<typeof setTimeout> | undefined
    async function poll() {
      try {
        const updated = await scenarioRequest<CodeJob>(`/code-tests/${activeJob}`)
        if (disposed) return
        if (updated.state === 'Queued' || updated.state === 'Running') timer = setTimeout(poll, 1000)
        else if (current.phase === 'transfer') {
          const latest = await scenarioRequest<ScenarioRun>(`/runs/${run.id}`)
          if (!disposed) accept(latest)
        }
        if (!disposed) setJob(updated)
      } catch { if (!disposed) fail('tests') }
    }
    void poll()
    return () => { disposed = true; clearTimeout(timer) }
  }, [activeJob, pendingJob, current.phase, run.id, run.completed, online])
  async function cancelTest() {
    if (!job) return
    try {
      await scenarioRequest(`/code-tests/${job.id}`, { method: 'DELETE' })
      setJob({ ...job, state: 'Cancelled', passed: null })
    } catch { fail('tests') }
  }
  function checkRunner() {
    if (failure === 'unavailable') fail('')
    runner.reload()
  }
  return <article className={`scenario-workspace scenario-${run.layout}`}>
    <header className="scenario-workspace-header">
      <BackLinks origin={origin} />
      <SaveIndicator icon={<Save size={15} />} text={saved} />
      <h1>{run.title}</h1>
      <QuizProgress count={run.stepCount} current={run.step} label={t('Exercise progress')} className="scenario-progress" />
    </header>
    {!online && <p role="alert">{t('Reconnect to save the draft and run checks. This exercise requires the server.')}</p>}
    {guard.state === 'blocked' && <Notice message="Stay here until your draft is saved." reload={guard.reset} />}
    {failure === 'uncertain' && <Notice message="The server did not confirm this action." reload={online && !busy ? () => void perform('retry') : undefined} />}
    {failure === 'stale' && <div className="practice-notice">
      <p role="alert">{t('This practice was changed in another tab. Reload before continuing.')}</p>
      <Button onClick={() => window.location.reload()}>{t('Reload saved practice')}</Button>
    </div>}
    {failure === 'conflict' && <div className="practice-notice">
      <p role="alert">{t('Your draft differs from the newer server answer. Choose which one to keep.')}</p>
      <div className="practice-back">
        <Button onClick={() => resolveConflict(true)}>{t('Keep my draft')}</Button>
        <Button variant="outline" onClick={() => resolveConflict(false)}>{t('Use server answer')}</Button>
      </div>
    </div>}
    {run.completed ? <section className="scenario-completion">
      <Check size={40} /><h2>{t('Practice completed')}</h2>
      {current.state.correct != null && <strong>{t(current.state.correct ? 'Last case: correct' : 'Last case: incorrect')}</strong>}
      {displayFeedback && <pre>{displayFeedback}</pre>}
      <p>{t('The new case was recorded in the practice estimate. Work experience was not changed.')}</p>
      <p>{t(current.state.help === 0 ? 'Completed without help' : current.state.help === 1 ? 'Hint used' : 'Reference viewed')}</p>
      <Link className="scenario-card-action" to="/profile">{t('View concept estimates')}</Link>
      <Link to={withOrigin('/practice', origin)}>{t('Other exercises')}</Link>
    </section> : <>
      {runner.checking ? <LoadingState label={t('Checking the C# test runner…')} />
        : runnerDown && <Notice message={runnerUnavailable} reload={checkRunner} />}
      <div className="scenario-step-heading"><h2 ref={stepTitle} tabIndex={-1}>{current.title}</h2><p className="scenario-phase">{t(current.phase === 'transfer' ? 'New case · changes practice estimate' : 'Learning · no estimate change')}</p><p>{current.prompt}</p></div>
      <div className="scenario-work-area">
        {current.kind === 'choice' && <fieldset className="scenario-choices" disabled={locked || busy}><legend className="sr-only">{t('Choose an action')}</legend>{current.options.map((option, i) => <label key={option.id} className={answer.choice === option.id ? 'is-selected' : ''}><input type="radio" name="scenario-choice" value={option.id} checked={answer.choice === option.id} onChange={() => edit({ ...answer, choice: option.id })} /><span>{i + 1}</span><strong>{option.text}</strong></label>)}</fieldset>}
        {current.kind === 'graph' && <ScenarioGraph answer={answer} onChange={edit} disabled={locked || busy} training={current.phase === 'learning'} experiment={(failure, prediction) => perform('experiment', { failure, prediction })} />}
        {current.kind === 'code' && <>
          <div className="scenario-code-toolbar"><strong>Solution.cs</strong><span>C# · .NET 10</span></div>
          <Suspense fallback={<LoadingState label={t('Loading editor…')} layout="editor" />}>
            <CodeEditor key={current.id} value={answer.source ?? ''} onChange={source => {
              setJob(null)
              edit({ ...answer, source })
            }} disabled={locked || busy || (pendingJob && failure !== 'tests')} label={t('C# solution editor')} />
          </Suspense>
          <div className="scenario-test-actions">
            {current.phase === 'learning' && <Button onClick={runTests} disabled={runnerDown || busy || pendingJob || locked || !online || failure === 'tests'}><Play size={18} />{t('Compile and run tests')}</Button>}
            {pendingJob && <Button variant="secondary" onClick={cancelTest}>{t('Cancel tests')}</Button>}
          </div>
          {job && <section className="scenario-test-result" aria-live="polite">
            <strong>{t(job.state === 'Queued' ? 'Tests queued' : job.state === 'Running' ? 'Compiling and running tests…' : job.passed === true ? 'Behavioral tests passed' : job.passed === false ? 'Behavioral tests failed' : 'Tests did not complete')}</strong>
            {job.output && <pre>{job.output}</pre>}
          </section>}
        </>}
        {current.state.trace && <ol className="scenario-trace" aria-label={t('Event trace')}>{current.state.trace.map((event, i) => <li key={`${event}-${i}`} className={event === 'effect_duplicated' || event === 'effect_missing' || event === 'invalid_connections' ? 'is-error' : ''}><span>{i + 1}</span>{t(traceText[event] ?? event)}</li>)}</ol>}
      </div>
      {!dirty && displayFeedback && <FeedbackPanel className={`scenario-feedback ${current.state.correct === false ? 'is-incorrect' : ''}`}>
        <h3>{current.state.submitted ? <>{current.state.correct ? <Check size={20} /> : <X size={20} />}{t(current.state.correct ? 'Answer checked' : 'Review the result')}</> : t('Feedback')}</h3>
        <pre>{displayFeedback}</pre>
        {current.phase === 'transfer' && current.state.help > 0 && <p>{t(current.state.help === 1 ? 'Hint used' : 'Reference viewed')}</p>}
      </FeedbackPanel>}
      {failure === 'experiments' && <Notice message="Run both failure experiments before checking the model." />}
      {failure === 'staleTests' && <Notice message="Run tests again for this version of the code." />}
      {failure === 'tests' && <Notice message="Could not verify the test result. Reload saved practice to check it." reload={() => window.location.reload()} />}
      {failure === 'rejected' && <Notice message="The server rejected this action. Check your answer and try again." />}
      <footer className="scenario-actions">
        <div>
          <Button variant="ghost" disabled={busy || locked || !online} onClick={() => void perform('hint')}><CircleHelp size={18} />{t('Hint')}</Button>
          <Button variant="ghost" disabled={busy || locked || !online} onClick={() => void perform('reference')}><CircleHelp size={18} />{t('Show reference')}</Button>
        </div>
        <Button disabled={busy || blocked || !online || pendingJob || failure === 'tests' || (!canAdvance && !canCheck)}
          onClick={() => current.kind === 'code' && current.phase === 'transfer' && !canAdvance ? runTests() : void perform(canAdvance ? 'next' : 'submit')}>
          {busy && <Spinner data-icon="inline-start" />}{canAdvance ? t(run.step === run.stepCount - 1 ? 'Finish practice' : 'Next step') : t(current.phase === 'transfer' ? 'Submit new case' : 'Check answer')}
        </Button>
      </footer>
    </>}
  </article>
}
