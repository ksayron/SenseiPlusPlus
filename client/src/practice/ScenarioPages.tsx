import { PracticeCatalog } from './PracticeCatalog'
import { ExperimentPanel, panels } from './ExperimentPanel'
import { ProcedureBoard } from './ProcedureBoard'
import { PipelineOrderPolicy } from './PipelineOrderPolicy'
import { DeadlinePolicy } from './DeadlinePolicy'
import { RolloutPolicy } from './RolloutPolicy'
import { VolumePolicy } from './VolumePolicy'
import { ReleasePolicy } from './ReleasePolicy'
import { TracePolicy } from './TracePolicy'
import { PricePolicy } from './PricePolicy'
import { TicketPolicy } from './TicketPolicy'
import { RetryPolicy } from './RetryPolicy'
import { createPortal } from 'react-dom'
import { Navigate } from 'react-router-dom'
import { Badge } from '../components/ui/badge'
import { Card, CardHeader, CardContent } from '../components/ui/card'
import { CodeBlock, CodeBlockHeader, CodeBlockTitle, CodeBlockActions, CodeBlockAction, CodeBlockCopyButton, CodeBlockContent, CodeBlockFooter } from '../components/ui/code-block'
import { LoadingState, Spinner } from '../components/ui/loading'
import { lazy, Suspense, useEffect, useRef, useState } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { RefreshCw, Save, Check, X, Play, CircleHelp, WrapText } from 'lucide-react'
import { ApiError, getOwnerId } from '../api'
import { useAccount } from '../auth/AccountContext'
import { dateTime, t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { useLoad } from '../learning/useLoad'
import { incidentBrief } from './flowPreview'
import { ScenarioGraph } from './ScenarioGraph'
import { starterPipelineOrder, starterDeadline, starterRollout, starterVolume, starterRelease, starterTrace, starterPrice, starterTicket, starterPolicy, scenarioRequest, versionHeaders, traceText, type HistoryRow, type ScenarioArticle, type ScenarioCard, type ScenarioRun, type CodeJob } from './scenarios'
import { usePracticeCommands } from './usePracticeCommands'
import { purgeDrafts } from './practiceDraft'
import { QuizProgress, SaveIndicator, FeedbackPanel } from '@sensei/quiz-ui'
import './scenarios.css'
import './practice-recovery.css'

const PracticeLab = lazy(()=>import('./lab/PracticeLab'))
const CodeEditor = lazy(() => import('./CodeEditor').then(module => ({ default: module.CodeEditor })))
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
function withOrigin(path: string, origin: string, extra?: Record<string,string>) {
  const params = new URLSearchParams(extra)
  if (origin) params.set('returnTo', origin)
  const current = new URLSearchParams(location.search)
  for (const key of ['q','course','chapter','format','status','fromExercise']) {
    const value = current.get(key)
    if (value) params.set(key, value)
  }
  if (location.pathname === '/practice' && path.startsWith('/practice/scenarios/'))
    params.set('fromExercise', path.split('/').pop()!)
  return path + (params.size ? '?' + params : '')
}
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

function History({ rows, cards, completed = false, origin, refresh }: {
  rows: HistoryRow[]; cards: ScenarioCard[]; completed?: boolean; origin: string; refresh:()=>void
}) {
  const ru = useLocale() === 'ru'
  const [limit, setLimit] = useState(3)
  const [busy, setBusy] = useState(false)
  const [error,setError] = useState(false)
  async function discard(row:HistoryRow, title:string) {
    if (!row.version || !window.confirm(ru ? 'Удалить черновик «'+title+'» с сервера? Восстановить ответы нельзя.' : 'Delete the draft for “'+title+'” from the server? Its answers cannot be recovered.')) return
    setBusy(true)
    setError(false)
    try {
      await scenarioRequest('/runs/'+row.id,{method:'DELETE',headers:versionHeaders(row.version)})
      refresh()
    } catch { setError(true); refresh() }
    finally { setBusy(false) }
  }
  if (!rows.length) return null
  return <section id={completed ? 'practice-results' : undefined} tabIndex={completed ? -1 : undefined} className={completed ? 'scenario-resume scenario-history' : 'scenario-resume'}>
    <h2>{t(completed ? 'Recent results' : 'Saved practice')} · {rows.length}</h2>
    {error && <p role="alert">{ru?'Не удалось удалить черновик. Проверьте состояние занятия и повторите попытку.':'Could not delete the draft. Check the session status and try again.'}</p>}
    {rows.slice(0,limit).map(row => {
      const date = row.completedAt ?? row.createdAt
      const title = cards.find(c => c.key === row.scenarioKey)?.title ?? row.scenarioKey
      return <div key={row.id} className="recent-run">
        <Link to={withOrigin('/practice/runs/' + row.id, origin)}>
          <div>{title}
            {date && <time dateTime={date}>{dateTime(date)}</time>}
            {row.correct != null ? <small>{row.correct ? (ru?'Проверка пройдена':'Passed') : (ru?'Проверка не пройдена':'Unsuccessful')}{row.assisted && (ru?' · с помощью':' · assisted')}</small>
              : row.step != null && <small>{ru?'Шаг':'Step'} {row.step+1}</small>}</div>
          <span>{t(completed ? 'View result' : 'Resume')}</span>
        </Link>
        {!completed && row.version && row.correct == null && <Button variant="ghost" size="sm" disabled={busy} onClick={()=>void discard(row,title)}>{ru?'Удалить':'Discard'}</Button>}
      </div>
    })}
    {rows.length>3 && <Button variant="outline" size="sm" onClick={()=>setLimit(limit>=rows.length?3:limit+10)}>
      {limit>=rows.length?(ru?'Свернуть':'Collapse'):(ru?'Показать ещё':'Show more')}</Button>}
  </section>
}

export function ScenarioHome() {
  const locale = useLocale(), owner = useAccount().id, origin = useOrigin()
  const catalogue = useLoad(async () => {
    try { return await loadCards(locale) }
    catch (e) { if (e instanceof ApiError && e.status === 404) return null; throw e }
  }, owner + ':' + locale)
  const history = useLoad(() => scenarioRequest<HistoryRow[]>('/runs'), owner)
  const [params] = useSearchParams()
  const anchor = params.get('fromExercise')
  useEffect(()=>{
    if (anchor && catalogue.data && history.data) document.getElementById('exercise-'+anchor)?.scrollIntoView({block:'center'})
  },[anchor,catalogue.data,history.data])
  const cards = Array.isArray(catalogue.data) ? catalogue.data : []
  const rows = Array.isArray(history.data) ? history.data : []
  return <section className="scenario-home"><header>
    <h1>{t('Practical exercises')}</h1>
    {rows.some(row=>row.completedAt) && <a href="#practice-results">{t('Recent results')}</a>}
    {origin && <Link to={origin}>{t(origin.startsWith('/profile/') ? 'Back to concept' : 'Back to reading')}</Link>}
  </header>
    {catalogue.data === null ? <p role="status">{t('Practice is not enabled on this server.')}</p> : <>
      {history.error ? <Notice message="Could not load practice history." reload={history.reload} />
        : !history.data ? <LoadingState label={t('Loading saved practice…')} />
        : <History refresh={history.reload} rows={rows.filter(r => !r.completedAt)} cards={cards} origin={origin} />}
      {catalogue.error ? <Notice message="Could not load exercises." reload={catalogue.reload} />
        : !catalogue.data ? <LoadingState label={t('Loading exercises…')} layout="cards" />
        : !cards.length ? <div className="practice-notice">
          <p role="status">{t('No exercises are available yet.')}</p>
          <Link to="/learn/materials">{t('Open material library')}</Link>
        </div> : <PracticeCatalog cards={cards} history={rows} href={key=>withOrigin('/practice/scenarios/' + key, origin)} />}
      <History refresh={history.reload} rows={rows.filter(r => r.completedAt)} cards={cards} completed origin={origin} />
    </>}
  </section>
}

// The availability flag describes the runner, not the entire catalogue.
function useRunner(required: boolean, scenarioKey?: string) {
  const locale = useLocale(), owner = useAccount().id
  const [probe, setProbe] = useState(0)
  const state = useLoad(async () => !required || (await loadCards(locale)).some(card => card.key === scenarioKey && card.codeAvailable === true),
    JSON.stringify([owner, required, scenarioKey, locale, probe]))
  return { ready: !required || (!state.error && state.data === true), checking: required && !state.error && state.data === undefined, reload: () => setProbe(n => n + 1) }
}

export function ScenarioIntroduction() {
  const { key } = useParams(), locale = useLocale(), navigate = useNavigate(), owner = useAccount().id
  const origin = useOrigin()
  const state = useLoad(() => scenarioRequest<ScenarioArticle>(`/scenarios/${key}?locale=${locale}`), JSON.stringify([owner, key, locale]))
  const required = state.data?.requiresCompiler === true
  const runner = useRunner(required, key)
  const [busy, setBusy] = useState(false), [error, setError] = useState(false)
  const operation = useRef<{ identity: string; operationId: string } | null>(null)
  async function start() {
    if (!runner.ready || busy || getOwnerId() !== owner) return
    const identity = JSON.stringify([owner, key, locale])
    if (operation.current?.identity !== identity) operation.current = { identity, operationId: crypto.randomUUID() }
    setBusy(true); setError(false)
    try {
      if (required && !(await loadCards(locale)).some(c => c.key === key && c.codeAvailable === true)) {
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
  const example = ({'message-ack':'orders','http-retry':'payments','redis-price':'web','di-scope':'jobs'} as Record<string,string>)[key??'']
  const article = state.data
  return <article className="scenario-intro"><BackLinks origin={origin} />
    {key === 'message-ack' && <Link className="assembly-link" to="/practice/scenarios/message-ack/build">{locale==='ru'?'Собрать с нуля · без оценки':'Build from scratch · ungraded'}</Link>}
    {example && <Link className="assembly-link" to={withOrigin('/practice/sandbox',origin,{example,exercise:key!})}>{locale==='ru'?'Открыть пример в песочнице без оценки':'Explore an ungraded sandbox example'}</Link>}
    <header>{article.editorialState !== 'Published' && <span className="scenario-eyebrow">{t('Draft content · preview')}</span>}<h1>{article.title}</h1><p>{article.description}</p></header>
    {article.article.length > 0 && <div className="scenario-reading">{article.article.map((block, i) => block.kind === 'heading' ? <h2 key={i}>{block.text}</h2> : <p key={i}>{block.text}</p>)}</div>}
    {article.sources.length > 0 && <details className="scenario-sources"><summary>{t('Sources')}</summary><ul>{article.sources.map(url => <li key={url}><a href={url} target="_blank" rel="noreferrer">{new URL(url).hostname + new URL(url).pathname}</a></li>)}</ul></details>}
    {runner.checking ? <LoadingState label={t('Checking the C# test runner…')} />
      : !runner.ready ? <Notice message={runnerUnavailable} reload={runner.reload} />
      : <div className="scenario-start">
        {article.editorialState !== 'Published' && <p>{t('Only the new case changes the practice estimate. Hints reduce its weight. Work experience stays separate.')}</p>}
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
  if (!state.data.completed && state.data.scenarioKey === 'message-ack' && state.data.superseded)
    return <Navigate to="/practice/scenarios/message-ack" replace />
  return <Workspace key={owner + ':' + state.data.id} initial={state.data} />
}

const stageFailures: Record<string, [string, string]> = {
  'stage_chapter_cs-greeting_first': ["Проверь регистр и знаки приветствия.", "Check capitalization and punctuation."],
  'stage_chapter_cs-greeting_empty': ["Пустой массив: не обращайся к args[0].", "Do not index an empty array."],
  'stage_chapter_cs-greeting_trim': ["Не меняй пробелы внутри имени и не добавляй другие аргументы.", "Preserve interior spaces and ignore later arguments."],
  'stage_chapter_cs-greeting_space': ["Если первый аргумент пуст после Trim, используй world.", "A blank first argument means world."],
  'stage_chapter_cs-streak_split': ["Серия прерывается на 0.", "Zero splits this series."],
  'stage_chapter_cs-streak_equal': ["Равенство порогу не засчитывается.", "Ties do not count."],
  'stage_chapter_cs-streak_empty': ["Пустой массив даёт ноль.", "An empty array returns zero."],
  'stage_chapter_cs-streak_tail': ["Учти отрицательный порог и серию на конце.", "Handle negative thresholds and trailing runs."],
  'stage_chapter_cs-streak_inner': ["Сохрани максимум до конца обхода.", "Keep the maximum through the end."],
  'stage_chapter_cs-contact_alias': ["Пробелы не должны скрывать Alias.", "Whitespace must not hide Alias."],
  'stage_chapter_cs-contact_empty': ["Учти отсутствие объекта.", "Handle missing objects."],
  'stage_chapter_cs-contact_none': ["Используй переданный номер.", "Use the supplied ID."],
  'stage_chapter_cs-contact_keep': ["Сохрани Display без изменений; верни очищенную копию.", "Preserve Display and return a trimmed copy."],
  'stage_chapter_cs-shipping_mix': ["Через Rate экспресс должен добавить 8.", "Express must add 8 through a Rate reference."],
  'stage_chapter_cs-shipping_base': ["Проверь базовую стоимость.", "Check the base fee."],
  'stage_chapter_cs-shipping_override': ["Проверь виртуальное переопределение, а не скрытие метода.", "Override rather than hide the method."],
  'stage_chapter_cs-shipping_empty': ["Нет доставок — нет начислений.", "No deliveries means no charge."],
  'stage_chapter_cs-optional_success': ["Успешное чтение тоже требует очистки.", "Successful reads also require cleanup."],
  'stage_chapter_cs-optional_parse': ["При неверном формате верни fallback и заверши работу.", "Use fallback and finish on format errors."],
  'stage_chapter_cs-optional_propagate': ["Не перехватывай постороннюю ошибку и не пропускай finish.", "Propagate unrelated failures and still finish."],
  'stage_chapter_cs-capture_index': ["Индекс цикла может измениться до вызова.", "The loop index may change before invocation."],
  'stage_chapter_cs-capture_snapshot': ["Сохраняй исходное значение, а не позицию в массиве.", "Capture the original value, not an array position."],
  'stage_chapter_cs-capture_repeat': ["Каждый вызов должен работать независимо, даже в обратном порядке.", "Each callback must work independently in reverse order."],
  'stage_chapter_cs-capture_none': ["Обработай отсутствие записей.", "Handle zero records."],
  'stage_chapter_cs-channel_fallback': ["Отказ первого канала не завершает перебор.", "A rejection does not stop the search."],
  'stage_chapter_cs-channel_first': ["Не отправляй сообщение повторно после успеха.", "Do not duplicate a successful send."],
  'stage_chapter_cs-channel_empty': ["У пустого массива нет первого элемента.", "An empty array has no first element."],
  'stage_chapter_cs-channel_failed': ["При полном отказе сохрани текст и верни false.", "Preserve text and return false on total rejection."],
  'stage_chapter_cs-tags_case': ["Сравни ключи без учёта регистра после Trim.", "Use case-insensitive lookup after trimming."],
  'stage_chapter_cs-tags_blank': ["Не создавай пустой ключ.", "Exclude blank keys."],
  'stage_chapter_cs-tags_query': ["Запрос с другим регистром должен работать и после возврата словаря.", "The returned dictionary must support mixed-case queries."],
  'stage_chapter_cs-tags_original': ["Не изменяй исходный массив.", "Leave the original array unchanged."],
  'stage_chapter_cs-counter_last': ["Отказ не уменьшает остаток.", "Rejection must not decrement stock."],
  'stage_chapter_cs-counter_empty': ["Проверь нулевой запас.", "Check zero stock."],
  'stage_chapter_cs-counter_race': ["Не разделяй проверку и уменьшение между вызовами.", "Keep the check and decrement atomic."],
  'stage_chapter_cs-counter_instance': ["Не разделяй счётчик между объектами.", "Do not share stock across instances."],
  'stage_chapter_cs-feed_order': ["Пропускай дубли до ограничения размера.", "Skip duplicates before limiting."],
  'stage_chapter_cs-feed_few': ["Возвращай только имеющиеся положительные значения.", "Return only available positives."],
  'stage_chapter_cs-feed_eager': ["Не оставляй отложенную зависимость от источника.", "Detach the snapshot from later changes."],
  'stage_chapter_cs-feed_once': ["Остановись на третьем уникальном числе и не повторяй чтение.", "Stop at the third distinct item and avoid rereading."],
  'stage_chapter_cs-resource_one': ["Открой поток один раз и освободи его до возврата.", "Open once and dispose before returning."],
  'stage_chapter_cs-resource_eof': ["EOF не отменяет освобождение.", "Dispose on EOF too."],
  'stage_chapter_cs-resource_io': ["Сохрани IOException и вызови Dispose.", "Propagate IOException and dispose."],
  'stage_chapter_cs-resource_open': ["Не повторяй открытие после ошибки.", "Do not retry failed acquisition."],
  'stage_chapter_cs-record_source': ["Не изменяй исходные теги и название.", "Keep source tags and title intact."],
  'stage_chapter_cs-record_copy': ["Раздели изменяемые коллекции.", "Separate mutable lists."],
  'stage_chapter_cs-record_order': ["Не сортируй и не убирай дубликаты.", "Preserve order and duplicates."],
  stage_chapter_output: ["Верни результат без печати в консоль.", "Return the result without printing to stdout."],
  stage_chapter_execution: ["Программа завершилась без результата.", "Program exited without a result."],
  stage_cancel_signature: ['Сохраните сигнатуру Solution.RunAsync.', 'Keep the Solution.RunAsync signature.'],
  stage_cancel_next: ['После отмены следующий запрос не получил свой результат.', 'The next request failed to return its result after cancellation.'],
  stage_cancel_acquire: ['Проверьте, занят ли слот во время io.', 'Check that io holds a permit while running.'],
  stage_cancel_token: ['Передайте исходный токен в io и дождитесь завершения.', 'Forward the original token to io and await completion.'],
  stage_cancel_queued: ['Отменённое ожидание не должно менять число слотов или вызывать io.', 'A cancelled waiter must not change capacity or start io.'],
  stage_cancel_running: ['После отмены внутри io проверьте передачу отмены и возврат занятого слота.', 'On cancellation during io, propagate cancellation and return the acquired permit.'],
  stage_cancel_early: ['Уже отменённый запрос не должен запускать io.', 'An already cancelled request must not start io.'],
  stage_cancel_error: ['Проверьте возврат слота и проброс исходной ошибки, включая синхронный сбой io.', 'Return the permit and propagate the original error, including synchronous io failures.'],
  stage_cancel_permit: ['Два слота должны обслуживать два параллельных вызова и вернуться после них.', 'Two permits must support two concurrent calls and be restored afterwards.'],
  stage_orders_runtime: ['Проверьте сигнатуру Load и перевод LINQ в SQLite.', 'Check the Load signature and LINQ translation to SQLite.'],
  stage_orders_result: ['Проверьте порядок, сумму Quantity и заказы без строк.', 'Check ordering, summed quantities and empty orders.'],
  stage_orders_missing: ['Читайте данные через переданный Shop.', 'Read through the supplied Shop.'],
  stage_processor_not_singleton: ['Обработчик должен оставаться singleton.', 'Keep the processor registered as a singleton.'],
  stage_failure_suppressed: ['Обработчик скрыл исключение первого этапа.', 'The processor swallowed the first-stage exception.'],
  stage_scope_not_disposed: ['К моменту выхода из Run не все WorkUnit освобождены.', 'Some WorkUnits were still alive when Run returned.'],
  stage_work_unit_reused_or_not_executed: ['Один WorkUnit использован дважды или не вызван. Проверьте границы scope.', 'A WorkUnit ran twice or not at all. Check the scope boundaries.'],
  stage_failure_did_not_abort: ['Проверьте остановку второго этапа при ошибке первого и следующий запуск.', 'Check that the second stage stops on failure and the next run recovers.'],
  stage_two_required: ['Для каждого Run нужны два отдельных WorkUnit, по одному на этап.', 'Each Run needs two separate WorkUnits, one per stage.'],
  runner_unavailable: ['Среда C# недоступна. Проверьте Docker и образ проверки.', 'C# runner unavailable. Check Docker and the runner image.'],
  runner_build_failed: ['Среда не смогла собрать проект. Оценка не выставлена.', 'The runner could not build the project. No grade was recorded.'],
  runner_resource_limit: ['Не хватило памяти для сборки. Оценка не выставлена.', 'Build memory limit reached. No grade was recorded.'],
  execution_timeout: ['Проверка превысила лимит времени. Оценка не выставлена.', 'The test run timed out. No grade was recorded.'],
  compile_error: ['Код не скомпилировался.', 'The code did not compile.'],
}

function ReviewDetails({ run }: { run: ScenarioRun }) {
  const ru = useLocale() === 'ru'
  const incident = run.incident
  const reason = run.failureReason && stageFailures[run.failureReason]
  if (run.failureReason?.startsWith("SQL [")) return <p role="status">{run.failureReason}</p>
  if (reason) return <p role="status">{reason[ru ? 0 : 1]}</p>
  if (!incident) return null
  return <section className="practice-incident">
    <strong>{incident.diagnosisCorrect ? (ru ? 'Причина определена верно' : 'Correct diagnosis') : (ru ? 'Причина определена неверно' : 'Incorrect diagnosis')}</strong>
    {([['beforeWrite', ru ? 'Сбой до записи' : 'Stop before write'], ['afterWrite', ru ? 'Сбой после записи' : 'Stop after write']] as const).map(([key, label]) => {
      const events = incident[key]
      const failed = events.some(event => ['invalid_connections', 'effect_missing', 'effect_duplicated'].includes(event))
      return <div key={key}>
        <Badge variant={failed ? 'destructive' : 'secondary'}>{failed ? <X aria-hidden /> : <Check aria-hidden />}{label}</Badge>
        <p>{events.map(event => t(traceText[event] ?? event)).join(' → ')}</p>
      </div>
    })}
  </section>
}

const policyEditors = {
  'deadline-policy': DeadlinePolicy, 'asp-policy': PipelineOrderPolicy, 'rollout-policy': RolloutPolicy,
  'volume-policy': VolumePolicy, 'release-policy': ReleasePolicy, 'trace-policy': TracePolicy,
  'price-policy': PricePolicy, 'ticket-policy': TicketPolicy, 'http-policy': RetryPolicy,
}
function PolicyEditor({kind,...props}: {kind:string;ru:boolean;source?:string|null;disabled:boolean;edit:(source:string)=>void}) {
  if (Object.hasOwn(panels,kind)) return <ExperimentPanel key={kind} kind={kind} {...props}/>
  if (!Object.hasOwn(policyEditors,kind)) return null
  const Editor = policyEditors[kind as keyof typeof policyEditors]
  return <Editor {...props}/>
}

function SubmittedAnswer({step,ru}:{step:ScenarioRun['current'];ru:boolean}) {
  const {kind,options,state:{answer}}=step
  const source=answer.source
  if (!source) return <p>{options?.find(o=>o.id===answer.choice)?.text}</p>
  if (kind==='procedure') return <ol>{source.split(',').map(id=><li key={id}>{options.find(o=>o.id===id)?.text}</li>)}</ol>
  if (kind==='lab' && step.id==='refund-v1') {
    try {
      const plan:import('./lab/model').Solution=JSON.parse(source)
      const labels:Record<string,string>=ru ? {
        source:'Поставщик',broker:'RabbitMQ',handler:'Обработчик',ledger:'Баланс',mail:'Почта',refund:'Возврат',notice:'Уведомление',
        always:'Всегда',write:'Добавить сумму',send:'Отправить письмо',atomic:'Записать ID и сумму атомарно',upsert:'Зачислить по уникальному ID',ack:'Подтвердить (ACK)'
      } : {
        source:'Producer',broker:'RabbitMQ',handler:'Handler',ledger:'Balance',mail:'Email',refund:'Refund',notice:'Notification',
        always:'Always',write:'Credit the amount',send:'Send email',atomic:'Save ID and amount atomically',upsert:'Credit by unique ID',ack:'Acknowledge (ACK)'
      }
      return <>
        <ol>{plan.rules.map((rule,i)=><li key={i}>{labels[rule.condition]} → {labels[rule.action]}</li>)}</ol>
        <ul>{plan.edges.map(edge=><li key={edge.from+edge.port}>{labels[edge.from]} → {labels[edge.to]}</li>)}</ul>
      </>
    } catch { return <pre>{source}</pre> }
  }
  if (Object.hasOwn(policyEditors,kind)||Object.hasOwn(panels,kind))
    return <PolicyEditor kind={kind} ru={ru} source={source} disabled edit={()=>{}}/>
  return <pre>{source}</pre>
}

function PracticeCompletion({ run, feedback, origin }: {
  run: ScenarioRun; feedback: string | null; origin: string
}) {
  const locale = useLocale()
  const [wrap, setWrap] = useState(false)
  const [copyFailed, setCopyFailed] = useState(false)
  const { current, summary } = run
  const ru = locale === 'ru'
  const { correct, help } = current.state
  const percent = (n:number|null)=>n == null ? '—' : Math.round(n*100)+'%'
  const evidence = run.breakdown
  const submitted = current.state.answer.source || current.options?.find(o=>o.id===current.state.answer.choice)?.text
  const reference = locale === 'ru' ? 'Пример решения' : 'Reference solution'
  return <Card role="region" aria-labelledby="practice-result-title" className="scenario-completion">
    <CardHeader>
      <h2 id="practice-result-title">{t('Practice completed')}</h2>
      <div className="practice-outcome">
        {correct != null && <Badge variant={correct ? 'secondary' : 'destructive'}>
          {correct ? <Check aria-hidden="true" /> : <X aria-hidden="true" />}
          {correct ? (ru ? 'Проверка пройдена' : 'Assessment passed') : (ru ? 'Проверка не пройдена' : 'Assessment failed')}
        </Badge>}
        <span>{help === 0 ? (ru ? 'На проверке без подсказок' : 'Unaided assessment') : t(help === 1 ? 'Hint used' : 'Reference viewed')}</span>
      </div>
      {summary?.estimate != null && <div className="practice-score">
        <strong>{ru ? 'Практика по теме' : 'Topic practice'}: {Math.round(summary.estimate * 100)}%</strong>
        <span>{ru ? 'Результатов в оценке' : 'Results counted'}: {summary.evidenceCount}</span>
      </div>}
      {evidence && <div className="estimate-details">
        <strong>{ru?'Оценка до и после попытки':'Estimate before and after this attempt'} · {percent(evidence.before)} → {percent(evidence.after)}</strong>
        <span>{ru?'Сейчас без помощи':'Current unaided results'} · {evidence.independent} / {evidence.independent + evidence.assisted}</span>
        {evidence.independent < 2 && <span>{ru?'Предварительная оценка. Менее двух результатов без помощи.':'Preliminary estimate. Fewer than two unaided results.'}</span>}
        {evidence.replaced && <span>{ru?'Эта попытка заменила предыдущий результат по заданию.':'This attempt replaced the previous result for this exercise.'}</span>}
        <details><summary>{ru?'Как рассчитана оценка':'How the estimate works'}</summary>
          <p>{ru?'Учитывается последний результат каждой из 20 последних групп заданий. Вес ответа без помощи — 1, с подсказкой — 0,5, после просмотра решения — 0,25. Для единственного результата вес не меняет процент.':'The latest result in each of the 20 most recent exercise groups counts. An unaided answer weighs 1, a hint 0.5 and a reference solution 0.25. With one result the weight does not change the percentage.'}</p>
        </details>
      </div>}
      <ReviewDetails run={run} />
      {submitted && <details className="my-attempt"><summary>{ru?'Мой ответ':'My answer'}</summary><SubmittedAnswer step={current} ru={ru}/></details>}
      <div className="practice-next">
        <Button nativeButton={false} render={<Link to={run.conceptId?'/profile/concepts/'+run.conceptId:'/profile'} />}>{t('View concept estimates')}</Button>
        <Button nativeButton={false} variant="outline" render={<Link to={withOrigin('/practice/scenarios/'+run.scenarioKey,origin)} />}>{ru?'Повторить задание':'Retry exercise'}</Button>
        {run.conceptId && <Link to={'/learn/materials?topic='+run.conceptId}>{ru?'Материалы по теме':'Related reading'}</Link>}
        <Button nativeButton={false} variant="outline" render={<Link to={withOrigin('/practice', origin)} />}>{t('Other exercises')}</Button>
      </div>
    </CardHeader>
    {feedback && (current.kind === 'code' ? <CodeBlock>
      <CodeBlockHeader>
        <CodeBlockTitle>{reference} · C#</CodeBlockTitle>
        <CodeBlockActions>
          <CodeBlockAction label={t('Wrap lines')} aria-pressed={wrap} onClick={() => setWrap(value => !value)}>
            <WrapText aria-hidden="true" />
          </CodeBlockAction>
          <CodeBlockCopyButton value={feedback} onFailureChange={setCopyFailed} />
        </CodeBlockActions>
      </CodeBlockHeader>
      <CodeBlockContent lineNumbers wrap={wrap} aria-label={reference}>{feedback}</CodeBlockContent>
      {copyFailed && <CodeBlockFooter role="status">{t('Could not copy. Select the code and copy it manually.')}</CodeBlockFooter>}
    </CodeBlock> : <CardContent><h3>{t('Feedback')}</h3><p>{feedback}</p></CardContent>)}
  </Card>
}

function Workspace({ initial }: { initial: ScenarioRun }) {
  const origin = useOrigin()
  const [job, setJob] = useState<CodeJob | null>(null)
  const stepTitle = useRef<HTMLHeadingElement>(null)
  const { run, answer, dirty, failure, busy, saving, online, locked, blocked, guard, edit, perform, accept, fail, resolveConflict } =
    usePracticeCommands(initial, () => { setJob(null); requestAnimationFrame(() => stepTitle.current?.focus()) })
  const ru = useLocale() === 'ru'
  const current = run.current, feedback = current.state.feedback
  const runner = useRunner(!run.completed && (run.requiresCompiler || current.kind === 'code') && !current.state.submitted, run.scenarioKey)
  const runnerDown = !runner.ready || failure === 'unavailable'
  const pendingJob = job?.state === 'Queued' || job?.state === 'Running'
  const activeJob = dirty ? undefined : job?.id ?? current.state.answer.jobId
  const displayFeedback = feedback === 'prediction_matched' ? t('The prediction matches the experiment.') : feedback === 'prediction_differed' ? t('The experiment differs from the prediction. Compare the event trace.') : feedback
  const saved = failure === 'uncertain' || failure === 'stale' || failure === 'conflict' || dirty && (!online || failure === 'rejected')
    ? t('Not saved to server') : saving || dirty ? t('Saving draft…') : t('Saved to server')
  const canAdvance = current.state.submitted && !dirty
  const canCheck = current.kind === 'procedure' ? !!answer.source : current.kind === 'code' ? !runnerDown && (current.phase === 'transfer' || job?.passed != null)
    : !current.options?.length || !!answer.choice

  function runTests(preview = false) {
    if (runnerDown || pendingJob) return
    void perform('tests', {}, async snapshot => {
      const started = await scenarioRequest<CodeJob>(`/runs/${snapshot.id}/${preview ? 'code-preview' : 'code-tests'}`, { method: 'POST', headers: versionHeaders(snapshot.version) })
      setJob(started)
      if (!preview) accept(await scenarioRequest<ScenarioRun>(`/runs/${snapshot.id}`))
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
        else if (current.phase === 'transfer' && updated.testVersion !== 'di-preview-v1') {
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
  const graph = !run.completed && current.kind === 'graph'
  const training = current.phase === 'learning'
  const ready = training ? !dirty && current.state.experimentMask === 3
    : ['deliver', 'write', 'ack'].every(signal => answer.edges?.filter(edge => edge.endsWith(':' + signal)).length === 1)
  const incident = graph ? incidentBrief(run, answer) : undefined
  const graphAction = <Button variant={canAdvance ? 'default' : 'outline'}
    disabled={busy || blocked || !online || (!canAdvance && (!canCheck || !ready))}
    onClick={() => void perform(canAdvance ? 'next' : 'submit')}>
    {busy && <Spinner data-icon="inline-start" />}
    {canAdvance ? t(run.step === run.stepCount - 1 ? 'Finish practice' : 'Next step')
      : training ? t('Check answer') : ru ? 'Сдать на оценку' : 'Submit for grading'}
  </Button>
  if (!run.completed && current.kind === 'lab' && !canAdvance && !failure && guard.state !== 'blocked') {
    return createPortal(<div className="practice-lab-full" inert={busy}>
      <Suspense fallback={<LoadingState label={t('Loading exercise:')} layout="detail" />}>
        <PracticeLab attempt={{source:answer.source,disabled:blocked||busy||!online,
          change:source=>edit({source}),submit:()=>void perform('submit')}} />
      </Suspense>
    </div>,document.body)
  }
  return <article data-editor={current.kind==='code' && !run.completed || undefined} className={`scenario-workspace scenario-${run.layout}${graph ? ' flow-mode' : ''}`}>
    <header className="scenario-workspace-header">
      <BackLinks origin={origin} />
      <SaveIndicator icon={<Save size={15} />} text={saved} />
      <h1>{run.title}</h1>
      {graph || current.kind === 'procedure' ? <Badge className="col-span-full" variant="outline">
        {ru ? 'Шаг' : 'Step'} {run.step + 1}/{run.stepCount} · {training ? (ru ? 'Тренировка' : 'Training') : (ru ? 'Зачёт' : 'Assessment')}
      </Badge> : <>
      <div className="practice-stages">
        <Badge variant={current.phase === 'learning' ? 'default' : 'outline'}>
          {ru ? 'Тренировка без оценки' : 'Ungraded training'} · {Math.min(run.step + 1, run.stepCount - 1)}/{run.stepCount - 1}
        </Badge>
        <Badge variant={current.phase === 'transfer' ? 'default' : 'outline'}>
          {ru ? 'Проверка на оценку' : 'Graded assessment'} · {current.state.submitted && current.phase === 'transfer' ? 1 : 0}/1
        </Badge>
      </div>
      <QuizProgress count={run.stepCount} current={run.step} label={t('Exercise progress')} className="scenario-progress" /></>}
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
    {run.completed ? <PracticeCompletion run={run} feedback={displayFeedback} origin={origin} /> : <>
      {runner.checking ? <LoadingState label={t('Checking the C# test runner…')} />
        : runnerDown && <Notice message={runnerUnavailable} reload={checkRunner} />}
      <div className="scenario-layout">
      <div className="scenario-step-heading"><h2 ref={stepTitle} tabIndex={-1}>{incident?.title ?? current.title}</h2>{!graph && <p className="scenario-phase">{t(current.phase === 'transfer' ? 'New case · changes practice estimate' : 'Learning · no estimate change')}</p>}<p>{incident?.trace ?? current.prompt}</p></div>
      <div className="scenario-work-area">
        <PolicyEditor kind={current.kind} ru={ru} source={answer.source} disabled={locked||busy||!online} edit={source=>edit({source})}/>
        {current.kind === 'procedure' && <ProcedureBoard options={current.options} ru={ru} source={answer.source} disabled={locked || busy || !online} edit={source=>edit({source})}/>}
        {!graph && current.kind !== 'procedure' && current.options?.length > 0 && <fieldset className="scenario-choices" disabled={locked || busy}><legend className="sr-only">{t('Choose an action')}</legend>{current.options.map((option, i) => <label key={option.id} className={answer.choice === option.id ? 'is-selected' : ''}><input type="radio" name="scenario-choice" value={option.id} checked={answer.choice === option.id} onChange={() => edit({ ...answer, choice: option.id })} /><span>{i + 1}</span><strong>{option.text}</strong></label>)}</fieldset>}
        {graph && <ScenarioGraph incident={incident} key={current.id} current={current} answer={answer} onChange={edit} disabled={locked || busy}
          online={online} dirty={dirty} action={graphAction}
          review={canAdvance && <section role="status"><h3>{t(current.state.correct ? 'Answer checked' : 'Review the result')}</h3>
            <ReviewDetails run={run} /><p>{displayFeedback}</p></section>} experiment={(failure, prediction) => perform('experiment', { failure, prediction })} />}
        {current.kind === 'code' && <>
          <div className="scenario-code-toolbar"><strong>Solution.cs</strong><span>C# · .NET 10</span></div>
          <Suspense fallback={<LoadingState label={t('Loading editor…')} layout="editor" />}>
            <CodeEditor key={current.id} value={answer.source ?? ''} onChange={source => {
              setJob(null)
              edit({ ...answer, source })
            }} disabled={locked || busy || (pendingJob && failure !== 'tests')} label={t('C# solution editor')} />
          </Suspense>
          <div className="scenario-test-actions">
            {!canAdvance && <Button variant="outline" onClick={() => runTests(current.phase === 'transfer')} disabled={runnerDown || busy || pendingJob || locked || !online || failure === 'tests'}><Play size={18} />{t('Compile and run tests')}</Button>}
            {pendingJob && <Button variant="secondary" onClick={cancelTest}>{t('Cancel tests')}</Button>}
          </div>
          {job && <section className="scenario-test-result" aria-live="polite">
            <strong>{job.output?.startsWith('compile_error') ? stageFailures.compile_error[ru ? 0 : 1] : t(job.state === 'Queued' ? 'Tests queued' : job.state === 'Running' ? 'Compiling and running tests…' : job.passed === true ? 'Behavioral tests passed' : job.passed === false ? 'Behavioral tests failed' : 'Tests did not complete')}</strong>
            {job.testVersion === 'di-preview-v1' && <p>{ru ? 'Пробный запуск · без оценки' : 'Trial run · not graded'}</p>}
            {job.output?.startsWith('compile_error') ? <pre>{job.output.split('\n').slice(1).join('\n') || stageFailures.compile_error[ru ? 0 : 1]}</pre>
              : job.output && job.output !== 'behavior_verified' && !run.failureReason && <pre>{stageFailures[job.output]?.[ru ? 0 : 1] ?? job.output}</pre>}
          </section>}
        </>}
        {!graph && current.state.trace && <ol className="scenario-trace" aria-label={t('Event trace')}>{current.state.trace.map((event, i) => <li key={`${event}-${i}`} className={event === 'effect_duplicated' || event === 'effect_missing' || event === 'invalid_connections' ? 'is-error' : ''}><span>{i + 1}</span>{t(traceText[event] ?? event)}</li>)}</ol>}
      </div>
      </div>
      {!dirty && displayFeedback && !(graph && (canAdvance || feedback?.startsWith('prediction_'))) && <FeedbackPanel className={`scenario-feedback ${current.state.correct === false ? 'is-incorrect' : ''}`}>
        <h3>{current.state.submitted ? <>{current.state.correct ? <Check size={20} /> : <X size={20} />}{t(current.state.correct ? 'Answer checked' : 'Review the result')}</> : t('Feedback')}</h3>
        <ReviewDetails run={run} />
        <pre>{displayFeedback}</pre>
        {current.phase === 'transfer' && current.state.help > 0 && <p>{t(current.state.help === 1 ? 'Hint used' : 'Reference viewed')}</p>}
      </FeedbackPanel>}
      {failure === 'experiments' && <Notice message="Run both failure experiments before checking the model." />}
      {failure === 'staleTests' && <Notice message="Run tests again for this version of the code." />}
      {failure === 'tests' && <Notice message="Could not verify the test result. Reload saved practice to check it." reload={() => window.location.reload()} />}
      {failure === 'rejected' && <Notice message="The server rejected this action. Check your answer and try again." />}
      <footer className="scenario-actions">
        {current.kind !== 'procedure' && (!graph || (!locked && training)) && <div>
          <Button variant="ghost" disabled={busy || locked || !online} onClick={() => void perform('hint')}><CircleHelp size={18} />{t('Hint')}</Button>
          <Button variant="ghost" disabled={busy || locked || !online} onClick={() => void perform('reference')}><CircleHelp size={18} />{t('Show reference')}</Button>
        </div>}
        {!graph && <Button disabled={busy || blocked || !online || pendingJob || failure === 'tests' || (!canAdvance && !canCheck)}
          onClick={() => {
            const starter = panels[current.kind]?.starter ?? { 'asp-policy': starterPipelineOrder, 'deadline-policy': starterDeadline, 'rollout-policy': starterRollout, 'volume-policy': starterVolume, 'release-policy': starterRelease, 'trace-policy': starterTrace, 'ticket-policy': starterTicket, 'price-policy': starterPrice, 'http-policy': starterPolicy }[current.kind]
            if (starter && !answer.source && !canAdvance) edit({source:starter})
            if (current.kind === 'code' && current.phase === 'transfer' && !canAdvance) runTests()
            else void perform(canAdvance ? 'next' : 'submit')
          }}>
          {busy && <Spinner data-icon="inline-start" />}{canAdvance ? t(run.step === run.stepCount - 1 ? 'Finish practice' : 'Next step') : (current.kind === 'code'||current.kind==='http-policy') && current.phase === 'transfer' ? (ru ? 'Сдать на оценку' : 'Submit for grading') : t(current.phase === 'transfer' ? 'Submit new case' : 'Check answer')}
        </Button>}
      </footer>
    </>}
  </article>
}
