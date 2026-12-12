import { LoadingState, PendingIndicator, Spinner } from '../components/ui/loading'
import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { Link, useLocation, useNavigate, useParams } from 'react-router-dom'
import { ArrowLeft, Check, Copy, Pause, Play, RefreshCw, Video, X } from 'lucide-react'
import { Button } from '../components/ui/button'
import { LanguagePicker } from '../i18n/LanguagePicker'
import { useLocale } from '../i18n'
import { interviews, type Interview, type Mode, type Runtimes, type Setup, type Summary } from './api'
import { ApiError } from '../api'
import { SpeechTurns } from './SpeechTurns'
import { InterviewRoom, InterviewVideo } from './room'
import './interviews.css'

function useCopy() { const locale = useLocale(); return useCallback((en: string, ru: string) => locale === 'ru' ? ru : en, [locale]) }
const message = (e: unknown) => e instanceof Error ? e.message : 'The interview request failed. Retry.'
const active = (s: Interview) => s.status === 'Active' || s.status === 'Paused'

export function InterviewsPage({ work = false }: { work?: boolean }) {
  const tr = useCopy(); const navigate = useNavigate(); const location = useLocation()
  const id = location.pathname.split('/')[2]
  const [history, setHistory] = useState<Summary[]>([]); const [health, setHealth] = useState<Runtimes | null>(null)
  const [error, setError] = useState(''); const [busy, setBusy] = useState(false); const [creating, setCreating] = useState(false)
  const [setup, setSetup] = useState<Setup>({ mode: work ? 'Human' : 'Text', targetKind: 'Role', target: 'C# / .NET backend developer', level: 'junior', language: 'en' })
  const refresh = useCallback(async () => { try { const [h, r] = await Promise.all([interviews.list(), interviews.health()]); setHistory(h.items); setHealth(r); setError('') } catch (e) { setError(message(e)) } }, [])
  useEffect(() => { if (!id) void refresh() }, [id, refresh])
  async function create(event: FormEvent) { event.preventDefault(); setBusy(true); setError(''); try { const s = await interviews.create(setup); setCreating(false); navigate(`/interviews/${s.id}`) } catch (e) { setError(message(e)) } finally { setBusy(false) } }
  if (id) return <InterviewSessionPage key={id} id={id} />
  const labels: Record<Mode, string> = { Text: tr('Written practice', 'Письменная тренировка'), Voice: tr('AI voice interview', 'Голосовое интервью с ИИ'), Human: tr('Interview with a person', 'Интервью с человеком') }
  return <section className="interviews-workspace" aria-label={work ? tr('Candidate interviews', 'Собеседования с кандидатами') : tr('Interview practice', 'Тренировка собеседований')}>
    <div className="interview-intro">{!work && <p>{tr('Practise interviews in writing, with AI, or with another person. Results do not change your topic estimates.', 'Тренируйтесь письменно, с ИИ или с другим человеком. Результаты не меняют оценки по темам.')}</p>}
      <Button onClick={() => setCreating(!creating)}>{creating ? tr('Close setup', 'Закрыть настройку') : tr('Prepare an interview', 'Подготовить интервью')}</Button></div>
    {error && <p className="form-error" role="alert">{error} <Button variant="ghost" onClick={() => void refresh()}>{tr('Retry', 'Повторить')}</Button></p>}
    {creating && <form className="interview-setup" onSubmit={event => void create(event)}>
      <h2>{tr('Interview setup', 'Настройка собеседования')}</h2>
      {!work && <fieldset><legend>{tr('Interview format', 'Формат интервью')}</legend><div className="interview-formats">{(['Text', 'Voice', 'Human'] as const).map(mode => <label key={mode}><input type="radio" name="mode" checked={setup.mode === mode} onChange={() => setSetup({ ...setup, mode })} /><strong>{labels[mode]}</strong><span>{mode === 'Text' ? tr('Write, then review', 'Ответы письменно и разбор') : mode === 'Voice' ? tr('Speak with an AI interviewer', 'Разговор с ИИ-интервьюером') : tr('An invited interviewer receives AI suggestions', 'Приглашённый интервьюер получает подсказки ИИ')}</span></label>)}</div></fieldset>}
      <div className="interview-fields"><label>{tr('Prepare for', 'Подготовка к')}<select aria-label={tr('Prepare for', 'Подготовка к')} value={setup.targetKind} onChange={e => setSetup({ ...setup, targetKind: e.target.value as Setup['targetKind'] })}><option value="Role">{tr('Role and technology stack', 'Роль и стек технологий')}</option><option value="Topics">{tr('Selected topics', 'Выбранные темы')}</option><option value="Vacancy">{tr('A job description', 'Конкретная вакансия')}</option></select></label>
        <label>{tr('Experience level', 'Уровень')}<select aria-label={tr('Experience level', 'Уровень')} value={setup.level} onChange={e => setSetup({ ...setup, level: e.target.value })}><option value="junior">Junior</option><option value="middle">Middle</option><option value="senior">Senior</option></select></label>
        <label>{tr('Interview language', 'Язык интервью')}<select aria-label={tr('Interview language', 'Язык интервью')} value={setup.language} onChange={e => setSetup({ ...setup, language: e.target.value as Setup['language'] })}><option value="en">English</option><option value="ru">Русский</option></select></label></div>
      <label>{setup.targetKind === 'Vacancy' ? tr('Paste the job description', 'Вставьте описание вакансии') : tr('Role, stack, or topics', 'Роль, стек или темы')}<textarea required maxLength={12000} rows={setup.targetKind === 'Vacancy' ? 7 : 3} value={setup.target} onChange={e => setSetup({ ...setup, target: e.target.value })} /></label>
      <p className="interview-note">{tr('The initial question pack covers C#/.NET, async, collections, dependency injection, SQL, HTTP APIs, and testing. Unsupported targets are explained before starting.', 'Начальный набор охватывает C#/.NET, async, коллекции, DI, SQL, HTTP API и тестирование. О неподдерживаемой цели сообщим до начала.')}</p>
      <p className="interview-note">{tr('Local models process speech. Your transcript and feedback are saved; audio and video are not stored.', 'Речь обрабатывается локальными моделями. Стенограмма и разбор сохраняются, аудио и видео — нет.')}</p>
      <Button type="submit" disabled={busy} aria-busy={busy}>{busy && <Spinner data-icon="inline-start" />}{tr('Start interview', 'Начать интервью')}</Button>
    </form>}
    <section className="interview-history"><div className="interview-section-heading"><h2>{tr('Your interviews', 'Ваши интервью')}</h2><Button variant="ghost" onClick={() => void refresh()}><RefreshCw size={16} />{tr('Refresh', 'Обновить')}</Button></div>
      {!health && !error && <LoadingState label={tr("Loading interviews…", "Загрузка интервью…")} />}
      {health && !history.length && !error && !work && <div className="interview-empty"><h3>{tr('A place to practise before the real meeting', 'Место для тренировки перед настоящей встречей')}</h3><p>{tr('Choose a target and a format. You can ask for a pause or a hint when you need one.', 'Выберите цель и формат. При необходимости можно попросить паузу или подсказку.')}</p></div>}
      {health && !history.length && !error && work && <div className="interview-empty"><h3>{tr('No interviews yet', 'Собеседований пока нет')}</h3></div>}
      <ul>{history.map(s => <li key={s.id}><Link to={`/interviews/${s.id}`}><strong>{s.target.length > 100 ? `${s.target.slice(0, 100)}…` : s.target}</strong><span>{labels[s.mode]} · {s.language.toUpperCase()} · {new Date(s.createdAt).toLocaleDateString()}</span></Link><span className="interview-status">{statusLabel(s.status, tr)}</span></li>)}</ul>
    </section>
    <details className="interview-runtime"><summary>{tr('Local interview services', 'Локальные службы интервью')}</summary><p>{health ? `${tr('Language model', 'Языковая модель')}: ${health.languageModel ? tr('ready', 'готова') : tr('unavailable', 'недоступна')} · ${tr('Speech recognition', 'Распознавание')}: ${health.transcription ? tr('ready', 'готово') : tr('unavailable', 'недоступно')} · ${tr('Voice', 'Озвучивание')}: ${health.speech ? tr('ready', 'готово') : tr('unavailable', 'недоступно')}` : error ? null : <PendingIndicator label={tr('Checking availability…', 'Проверка доступности…')} />}</p><p>{work ? tr('If AI assistance is unavailable, check the local model services and refresh. The interview can continue without AI guidance.', 'Если помощь ИИ недоступна, проверьте запуск локальных моделей и обновите статус. Интервью можно продолжить без подсказок ИИ.') : tr('If a model is unavailable, check the local model services and refresh. Written drafts can still be saved.', 'Если модель недоступна, проверьте запуск локальных моделей и обновите статус. Письменные черновики можно сохранять.')}</p></details>
  </section>
}

function statusLabel(status: string, tr: (en: string, ru: string) => string) {
  const names: Record<string, string> = { Active: tr('In progress', 'Идёт интервью'), Paused: tr('Paused', 'Пауза'), ReviewPending: tr('Preparing review', 'Готовится разбор'), ReviewFailed: tr('Review needs retry', 'Повторите разбор'), Completed: tr('Completed', 'Завершено'), Cancelled: tr('Cancelled', 'Отменено') }
  return names[status] ?? status
}

function InterviewSessionPage({ id, token, ended: onEnded }: { id: string; token?: string; ended?: () => void }) {
  const tr = useCopy(); const navigate = useNavigate(); const guest = !!token
  const [session, setSession] = useState<Interview | null>(null); const [error, setError] = useState(''); const [busy, setBusy] = useState(false)
  const [drafts, setDrafts] = useState<Record<string, string>>({}); const [invite, setInvite] = useState(''); const [note, setNote] = useState('')
  const [confirmDelete, setConfirmDelete] = useState(false); const [confirmEnd, setConfirmEnd] = useState(false)
  const [voiceBusy, setVoiceBusy] = useState(false)
  const latest = useRef(session); const room = useRef<InterviewRoom | null>(null)
  useEffect(() => { latest.current = session }, [session])
  const accept = useCallback((s: Interview) => { if (latest.current && latest.current.version > s.version) return; latest.current = s; setSession(s); setDrafts(current => { const next = { ...current }; for (const q of s.questions) if (!(q.id in next)) next[q.id] = s.mode === 'Text' ? q.answer : ''; return next }) }, [])
  const refresh = useCallback(async () => { try { const s = await interviews.get(id, token); accept(s) } catch (e) { setError(message(e)); if (token && e instanceof ApiError && [401, 403, 404].includes(e.status)) onEnded?.() } }, [id, token, accept, onEnded])
  useEffect(() => { void refresh(); const timer = setInterval(() => void refresh(), 2500); return () => clearInterval(timer) }, [refresh])
  async function command(action: string, questionId?: string, text = '') {
    if (!latest.current) return
    setBusy(true); setError('')
    try { const s = await interviews.command(latest.current, action, questionId, text, token); accept(s); return s }
    catch (e) { setError(message(e)); await refresh() } finally { setBusy(false) }
  }
  async function submit() {
    if (!latest.current) return
    setBusy(true); setError('')
    try {
      let s = latest.current
      for (const q of s.questions) if ((drafts[q.id] ?? q.answer) !== q.answer) s = await interviews.command(s, 'draft', q.id, drafts[q.id] ?? q.answer)
      accept(await interviews.command(s, s.followupRound ? 'complete' : 'submit'))
    } catch (e) { setError(message(e)); await refresh() } finally { setBusy(false) }
  }
  async function inviteGuest() { if (!latest.current) return; setBusy(true); try { const r = await interviews.invite(latest.current); const url = new URL(`${latest.current.ownerIsInterviewer ? '/candidate-interview-room/' : '/interview-room/'}${id}`, location.origin); url.hash = new URLSearchParams({ invite: r.invitation }).toString(); setInvite(url.href); await refresh() } catch (e) { setError(message(e)) } finally { setBusy(false) } }
  if (!session) return (error ? <p role="alert">{error}</p> : <LoadingState label={tr('Loading interview…', 'Загрузка интервью…')} layout="detail" />)
  const q = session.questions.find(q => q.id === session.activeQuestionId)
  const complete = session.status === 'Completed'; const oral = session.mode !== 'Text'
  const work = !!session.ownerIsInterviewer; const interviewer = work ? !guest : guest
  return <section className="interviews-workspace interview-session">
    {!guest && <Link className="interview-back" to="/interviews"><ArrowLeft size={16} />{tr('All interviews', 'Все интервью')}</Link>}
    <div className="interview-session-heading"><h2>{interviewer ? tr('Interviewer room', 'Комната интервьюера') : guest ? tr('Candidate room', 'Комната кандидата') : tr('Your practice session', 'Ваше тренировочное интервью')}</h2><span className="interview-status" role="status">{statusLabel(session.status, tr)}</span></div>
    <p className="interview-target">{session.target}</p><p className="interview-note">{session.coverage} · {session.language.toUpperCase()}</p>
    {error && <p className="form-error" role="alert">{error}<Button variant="ghost" onClick={() => { setError(''); void refresh() }}>{tr('Reload', 'Обновить')}</Button></p>}
    {session.failure && <p className="interview-warning" role="alert">{tr('AI assistance is unavailable. Start the local model services and retry. Your saved answers are intact.', 'ИИ-помощь недоступна. Запустите локальные модели и повторите. Сохранённые ответы не потеряны.')} {q && active(session) && !guest && <Button onClick={() => void command('assess', q.id)} disabled={busy}>{tr('Retry assessment', 'Повторить оценку')}</Button>}</p>}
    {session.status === 'ReviewPending' && <p className="interview-processing" role="status"><Spinner />{tr('Reviewing saved answers. You can leave this page and return; the review continues locally.', 'Сохранённые ответы проверяются. Можно уйти со страницы и вернуться: разбор продолжается локально.')}</p>}
    {session.status === 'ReviewFailed' && !guest && <Button disabled={busy} onClick={() => void command('retry')}>{tr('Retry saved review', 'Повторить сохранённый разбор')}</Button>}
    {active(session) && <>
      {!guest && <div className="interview-actions"><Button variant="outline" disabled={busy} onClick={() => void command(session.status === 'Paused' ? 'resume' : 'pause')}>{session.status === 'Paused' ? <Play size={16} /> : <Pause size={16} />}{session.status === 'Paused' ? tr('Resume', 'Продолжить') : work ? tr('Pause interview', 'Приостановить интервью') : tr('Request a pause', 'Попросить паузу')}</Button><Button variant="ghost" disabled={busy} onClick={() => setConfirmEnd(true)}><X size={16} />{tr('End interview', 'Закончить интервью')}</Button></div>}
      {session.mode === 'Human' && !guest && <section className="interview-invitation"><h3>{work ? tr('Invite a candidate', 'Пригласить кандидата') : tr('Invite your interviewer', 'Пригласите интервьюера')}</h3><p>{work ? tr('The candidate can join without an account. Invitations last 15 minutes; access ends with the interview or after two hours. Saved results are available only to you.', 'Кандидат может войти без аккаунта. Приглашение действует 15 минут; доступ заканчивается вместе с интервью или через два часа. Сохранённые результаты доступны только интервьюеру.') : tr('A friend can join without an account. Open the invitation in a private browser window for the one-PC demo. Invitations last 15 minutes; joined access ends with the session or after two hours.', 'Друг может войти без аккаунта. Для демонстрации на одном ПК откройте приглашение в приватном окне. Приглашение действует 15 минут; доступ заканчивается вместе с интервью или через два часа.')}</p><div className="interview-actions"><Button disabled={busy} onClick={() => void inviteGuest()}>{tr('Create invitation', 'Создать приглашение')}</Button><Button variant="outline" disabled={busy} onClick={async () => { try { await interviews.revoke(session); setInvite(''); await refresh() } catch (e) { setError(message(e)) } }}>{tr('Revoke guest access', 'Отозвать доступ')}</Button></div>{invite && <div className="interview-copy"><input aria-label={tr('Invitation link', 'Ссылка приглашения')} readOnly value={invite} /><Button variant="outline" aria-label={tr('Copy invitation', 'Копировать приглашение')} onClick={() => void navigator.clipboard.writeText(invite).catch(() => setError(tr('Select and copy the invitation link.', 'Выделите и скопируйте ссылку.')))}><Copy size={16} /></Button></div>}</section>}
      {oral && <CallControls session={session} token={token} accept={accept} refresh={refresh} onError={setError} roomRef={room} busy={busy} onBlocked={setVoiceBusy} />}
      {session.mode === 'Text' && !guest && <div className="interview-exam">{session.questions.map((item, index) => <section className="interview-question" key={item.id}><h3>{index + 1}. {item.prompt}</h3>{item.parentId && <span className="interview-note">{tr('Follow-up question', 'Уточняющий вопрос')}</span>}<label htmlFor={`answer-${item.id}`}>{tr('Your answer', 'Ваш ответ')}</label><textarea id={`answer-${item.id}`} rows={5} maxLength={8000} value={drafts[item.id] ?? item.answer} disabled={busy || session.status !== 'Active'} onChange={e => setDrafts({ ...drafts, [item.id]: e.target.value })} /><div className="interview-actions"><Button variant="outline" disabled={busy || session.status !== 'Active'} onClick={() => void command('draft', item.id, drafts[item.id] ?? item.answer)}>{tr('Save draft', 'Сохранить черновик')}</Button><Button variant="ghost" disabled={busy} onClick={() => void command('help', item.id)}>{tr('Request a hint', 'Попросить подсказку')}</Button><Button variant="ghost" disabled={busy || session.status !== 'Active'} onClick={async () => { const s = await command('skip', item.id); if (s) setDrafts(d => ({ ...d, [item.id]: s.questions.find(q => q.id === item.id)?.answer ?? '' })) }}>{tr('Skip question', 'Пропустить вопрос')}</Button></div>{item.assisted && <p className="interview-note">{tr('Help requested; this is marked in your review.', 'Запрошена помощь; это отмечено в разборе.')}</p>}</section>)}<Button disabled={busy || session.status !== 'Active'} onClick={() => void submit()}>{session.followupRound ? tr('Finish and review', 'Завершить и разобрать') : tr('Submit answers', 'Отправить ответы')}</Button></div>}
      {oral && q && <section className="interview-question"><h3>{q.prompt}</h3>{q.assessmentPending && <p role="status">{tr('AI is considering the answer…', 'ИИ анализирует ответ…')}</p>}
        {!interviewer && <><label>{tr('Or type your answer', 'Или напишите ответ')}<textarea rows={4} maxLength={4000} value={drafts[q.id] ?? ''} onChange={e => setDrafts({ ...drafts, [q.id]: e.target.value })} disabled={session.status !== 'Active'} /></label><div className="interview-actions"><Button disabled={busy || voiceBusy || q.assessmentPending || session.status !== 'Active' || !drafts[q.id]?.trim()} onClick={async () => { const sent = q.id; const s = await command('turn', sent, drafts[sent]); if (s) setDrafts(d => ({ ...d, [sent]: '' })) }}>{tr('Send answer', 'Отправить ответ')}</Button><Button variant="outline" disabled={busy} onClick={() => void command('help', q.id)}>{tr('Request a hint', 'Попросить подсказку')}</Button>{!guest && <Button variant="ghost" disabled={busy || voiceBusy || session.status !== 'Active'} onClick={() => void command('skip', q.id)}>{tr('Skip', 'Пропустить')}</Button>}</div></>}
        {interviewer && <><h4>{tr('What to listen for', 'На что обратить внимание')}</h4><p>{q.rubric}</p><h4>{tr('Plain explanation', 'Простое пояснение')}</h4><p>{q.explanation}</p>{session.feedback.filter(f => f.questionId === q.id).map(f => <div className="interview-guidance" key={f.questionId}><h4>{tr('Live AI guidance', 'Живые подсказки ИИ')}</h4><p>{f.summary}</p>{f.evidence && <blockquote>{f.evidence}</blockquote>}{f.followup && <p><strong>{tr('Suggested follow-up:', 'Вариант уточнения:')}</strong> {f.followup}</p>}<p>{f.nextStep}</p></div>)}</>}
      </section>}
      {interviewer && <section className="interview-guide"><h3>{tr('Question guide', 'План вопросов')}</h3><ol>{session.questions.map(item => <li key={item.id}><Button variant={item.id === q?.id ? 'secondary' : 'ghost'} disabled={busy || voiceBusy || session.status !== 'Active'} onClick={() => void command('next', item.id)}>{item.prompt}{item.answer && <Check size={16} />}</Button></li>)}</ol><label>{tr('Your observation for the final review', 'Ваше наблюдение для итогового разбора')}<textarea maxLength={4000} rows={3} value={note} onChange={e => setNote(e.target.value)} /></label><Button disabled={busy || !note.trim()} onClick={async () => { const s = await command('observation', q?.id, note); if (s) setNote('') }}>{tr('Save observation', 'Сохранить наблюдение')}</Button><p className="interview-note">{tr('Record specific observations about the answers. AI suggestions are optional.', 'Записывайте конкретные замечания по ответам. Подсказки ИИ можно использовать по желанию.')}</p></section>}
      {oral && !guest && <Button disabled={busy || voiceBusy || session.status !== 'Active'} onClick={() => void command('complete', undefined, 'skip-unanswered')}>{tr('Finish interview; mark remaining questions skipped', 'Завершить интервью; отметить остальные вопросы пропущенными')}</Button>}
    </>}
    {complete && !guest && <section className="interview-review"><h3>{tr('Your review', 'Ваш разбор')}</h3><p>{work ? tr('AI feedback on the candidate’s answers. Saved results are visible only to you.', 'Разбор ИИ по ответам кандидата. Сохранённые результаты доступны только интервьюеру.') : tr('Practice feedback only. Your knowledge scores have not changed.', 'Это разбор тренировки. Оценки знаний не изменились.')}</p>{session.questions.map(item => { const f = session.feedback.find(f => f.questionId === item.id); return <section className="interview-question" key={item.id}><h4>{item.prompt}</h4><p className="interview-answer">{item.answer}</p>{item.assisted && <p className="interview-note">{tr('Answered with requested help', 'Ответ с запрошенной помощью')}</p>}{f && <><strong>{f.score === null ? tr('Not assessed', 'Не оценено') : `${tr('Technical criteria', 'Технические критерии')}: ${f.score}/3`}</strong><p>{f.summary}</p>{f.evidence && <blockquote>{f.evidence}</blockquote>}<p>{f.nextStep}</p><p className="interview-note">{tr('AI assessment', 'Оценка ИИ')} · {f.model}</p></>}<details><summary>{tr('Assessment criteria', 'Критерии оценки')}</summary><p>{item.rubric}</p></details></section> })}<h4>{tr('Communication and requested support', 'Общение и запрошенная поддержка')}</h4><p>{work ? tr('Review the candidate’s answers and support requests in the transcript.', 'Ответы кандидата и запросы помощи сохранены в стенограмме.') : tr('Review your answers and requests for clarification in the transcript. Interviewer comments are shown separately.', 'Посмотрите ответы и уточнения в стенограмме. Комментарии интервьюера показаны отдельно.')}</p><CommunicationReview session={session} />{!work && <InterviewRecommendations id={id} />}</section>}
    {!!session.turns.length && <details className="interview-transcript" open={complete}><summary>{tr('Transcript and support requests', 'Стенограмма и запросы помощи')}</summary><ol>{session.turns.map(turn => <li key={turn.id}><strong>{speakerLabel(turn.speaker, tr)}</strong><time>{new Date(turn.createdAt).toLocaleTimeString()}</time><p>{turn.text}</p></li>)}</ol></details>}
    {!guest && <div className="interview-delete">{confirmDelete ? <><p>{tr('Delete this transcript, feedback, and guest access permanently?', 'Удалить стенограмму, разбор и гостевой доступ безвозвратно?')}</p><Button variant="outline" onClick={async () => { try { await interviews.remove(session); navigate('/interviews') } catch (e) { setError(message(e)); await refresh() } }}>{tr('Delete this interview', 'Удалить интервью')}</Button><Button variant="ghost" onClick={() => setConfirmDelete(false)}>{tr('Keep it', 'Оставить')}</Button></> : <Button variant="ghost" onClick={() => setConfirmDelete(true)}>{tr('Delete saved interview', 'Удалить сохранённое интервью')}</Button>}</div>}
    {confirmEnd && <div className="interview-confirm" role="alert"><p>{tr('End without a final assessment? Your existing transcript stays in your history.', 'Закончить без итоговой оценки? Существующая стенограмма останется в истории.')}</p><Button variant="outline" onClick={() => { setConfirmEnd(false); void command('cancel') }}>{tr('End without assessment', 'Закончить без оценки')}</Button><Button variant="ghost" onClick={() => setConfirmEnd(false)}>{work ? tr('Continue interview', 'Продолжить интервью') : tr('Keep practising', 'Продолжить тренировку')}</Button></div>}
  </section>
}

function CommunicationReview({ session }: { session: Interview }) {
  const tr = useCopy()
  const support = session.turns.filter(t => t.speaker === 'Help')
  const observations = session.turns.filter(t => t.speaker === 'Observation')
  return <div className="interview-communication"><p>{support.length
    ? session.ownerIsInterviewer ? tr(`Candidate support requests: ${support.length}.`, `Запросы помощи кандидата: ${support.length}.`) : tr(`You made ${support.length} explicit support request(s). Asking for time or clarification is a skill you can practise.`, `Вы явно запросили поддержку ${support.length} раз. Просьбу о времени или уточнении можно тренировать.`)
    : tr('No requests for help were recorded.', 'Запросов помощи не зафиксировано.')}</p>
    {support.length > 0 && !session.ownerIsInterviewer && <p>{tr('Next practice: after asking for a pause or hint, briefly restate the question and your next reasoning step before continuing.', 'Следующая тренировка: после паузы или подсказки кратко повторите вопрос и следующий шаг рассуждения, затем продолжайте.')}</p>}
    {observations.length > 0 && <><h4>{session.ownerIsInterviewer ? tr('Interviewer observations', 'Наблюдения интервьюера') : tr('Your interviewer’s observations', 'Наблюдения вашего интервьюера')}</h4>{observations.map(t => <blockquote key={t.id}>{t.text}</blockquote>)}</>}
    <p className="interview-note">{tr('Support counts come from your transcript. Human observations are personal feedback. Neither is an emotion or personality assessment.', 'Число запросов рассчитано по стенограмме. Наблюдения человека — его личная обратная связь. Это не оценка эмоций или личности.')}</p>
  </div>
}
function InterviewRecommendations({ id }: { id: string }) {
  const tr = useCopy(); const [links, setLinks] = useState<{ topic: string; title: string; url: string }[]>([])
  useEffect(() => { let alive = true; void interviews.recommendations(id).then(r => { if (alive) setLinks(r.items ?? []) }).catch(() => {}); return () => { alive = false } }, [id])
  return <div className="interview-recommendations"><h4>{tr('What to practise next', 'Что потренировать дальше')}</h4>{links.length ? <ul>{links.map(l => <li key={l.url}><Link to={l.url}>{l.title}</Link></li>)}</ul> : <p>{tr('Use the study actions above to choose a topic in the library.', 'Выберите тему в библиотеке по рекомендациям к ответам выше.')}</p>}<Link to="/learn/topics">{tr('Open the topic library', 'Открыть библиотеку тем')}</Link></div>
}

function speakerLabel(speaker: string, tr: (en: string, ru: string) => string) { return ({ Candidate: tr('Candidate', 'Кандидат'), Interviewer: tr('Interviewer', 'Интервьюер'), Assistant: tr('AI interviewer', 'ИИ-интервьюер'), Help: tr('Requested support', 'Запрошенная поддержка'), Observation: tr('Human observation', 'Наблюдение человека') } as Record<string, string>)[speaker] ?? speaker }

export function GuestInterviewPage({ candidate = false }: { candidate?: boolean }) {
  const { id = '' } = useParams(); const tr = useCopy(); const key = `sensei:interview-guest:${id}`
  const [invitation] = useState(() => new URLSearchParams(location.hash.slice(1)).get('invite') ?? '')
  const [token, setToken] = useState(() => { if (invitation) return ''; try { return sessionStorage.getItem(key) ?? '' } catch { return '' } })
  const [error, setError] = useState(''); const [busy, setBusy] = useState(false); const [ended, setEnded] = useState(false)
  const end = useCallback(() => { setEnded(true); try { sessionStorage.removeItem(key) } catch { /* Keep credentials in memory only. */ } }, [key])
  async function join() { setBusy(true); try { const r = await interviews.join(id, invitation); setToken(r.token); try { sessionStorage.setItem(key, r.token) } catch { /* Keep credentials in memory only. */ } history.replaceState(null, '', location.pathname); setError('') } catch (e) { setError(message(e)) } finally { setBusy(false) } }
  return <main className="interview-guest-shell"><div className="interview-guest-top"><Link to="/">Sensei++</Link><LanguagePicker /></div>
    {ended ? <section><h1>{candidate ? tr('Candidate access has ended', 'Доступ кандидата завершён') : tr('Your interviewer access has ended', 'Доступ интервьюера завершён')}</h1><p>{candidate ? tr('Saved results are available only to the interviewer. Ask the interviewer for a new invitation if the session is still active.', 'Сохранённые результаты доступны только интервьюеру. Если интервью ещё активно, попросите у интервьюера новое приглашение.') : tr('Only the candidate can open the saved transcript and feedback. Ask for a new invitation if the interview is still active.', 'Только кандидат может открыть сохранённую стенограмму и разбор. Если интервью ещё активно, попросите новое приглашение.')}</p></section> : token ? <InterviewSessionPage key={id} id={id} token={token} ended={end} /> : <section className="interview-join"><h1>{candidate ? tr('Join the interview', 'Подключиться к собеседованию') : tr('Help a friend practise', 'Помогите другу потренироваться')}</h1><p>{candidate ? tr('Join without an account to answer the interviewer’s questions.', 'Войти можно без аккаунта, чтобы ответить на вопросы интервьюера.') : tr('Join without an account. Questions, explanations, and AI suggestions are provided to help you conduct the interview.', 'Войти можно без аккаунта. Для проведения интервью доступны вопросы, пояснения и подсказки ИИ.')}</p><p>{candidate ? tr('Speech is processed locally. The interviewer retains the transcript and AI feedback; audio and video are not saved. Candidate access ends with the interview.', 'Речь обрабатывается локально. Стенограмма и разбор ИИ сохраняются у интервьюера; аудио и видео не сохраняются. Доступ кандидата заканчивается вместе с интервью.') : tr('Speech is processed locally. The candidate retains the transcript and feedback; recordings are not saved. Your access ends with the interview.', 'Речь обрабатывается локально. Стенограмма и разбор сохраняются у кандидата; записи не сохраняются. Ваш доступ заканчивается вместе с интервью.')}</p>{error && <p role="alert" className="form-error">{error}</p>}<Button disabled={busy || !invitation} onClick={() => void join()}>{busy ? tr('Joining…', 'Подключение…') : candidate ? tr('Join as candidate', 'Войти как кандидат') : tr('Join as interviewer', 'Войти как интервьюер')}</Button>{!invitation && <p>{candidate ? tr('Open a fresh invitation from the interviewer.', 'Откройте новое приглашение от интервьюера.') : tr('Open a fresh invitation from the candidate.', 'Откройте новое приглашение от кандидата.')}</p>}</section>}
  </main>
}

function CallControls({ session, token, accept, refresh, onError, roomRef, busy, onBlocked }: { session: Interview; token?: string; accept: (s: Interview) => void; refresh: () => Promise<void>; onError: (message: string) => void; roomRef: React.RefObject<InterviewRoom | null>; busy: boolean; onBlocked: (blocked: boolean) => void }) {
  const tr = useCopy()
  const localVideo = useRef<HTMLVideoElement>(null)
  const remoteVideo = useRef<HTMLVideoElement>(null)
  const video = useRef<InterviewVideo | null>(null)
  const [connected, setConnected] = useState(false)
  const [camera, setCamera] = useState(false)
  const [muted, setMuted] = useState(false)
  const [remoteMuted, setRemoteMuted] = useState(true)
  const [automatic, setAutomatic] = useState(false)
  const [epoch, setEpoch] = useState(0)
  const pending = session.mode === 'Voice' && session.questions.some(q => q.assessmentPending)
  useEffect(() => {
    if (session.status !== 'Active' || session.failure) setAutomatic(false)
  }, [session.status, session.failure])
  useEffect(() => () => {
    video.current?.stop(true)
    roomRef.current?.close()
  }, [roomRef])
  function endCapture() {
    setEpoch(value => value + 1)
    setMuted(false)
  }
  async function connect() {
    try {
      roomRef.current?.close(); const room = new InterviewRoom(); roomRef.current = room
      room.onChanged = () => void refresh(); room.onClosed = () => { setConnected(false); video.current?.stop(); setCamera(false); endCapture(); void refresh() }
      await room.connect(session.id, token); setConnected(true)
    } catch (e) { setConnected(false); onError(message(e)) }
  }
  async function enableCamera() { if (!roomRef.current || !localVideo.current || !remoteVideo.current) { onError(tr('Connect the room before enabling devices.', 'Подключите комнату перед включением устройств.')); return } try { video.current?.stop(); const peer = new InterviewVideo(roomRef.current, localVideo.current, remoteVideo.current); video.current = peer; await peer.start(); setCamera(true); setMuted(false) } catch (e) { setCamera(false); onError(message(e)) } }
  return <section className="interview-call"><h3>{session.mode === 'Human' ? tr('Video room', 'Видеокомната') : tr('Speak with the interviewer', 'Разговор с интервьюером')}</h3>
    {session.mode === 'Human' && <><div className="interview-videos"><figure><video ref={localVideo} autoPlay playsInline muted /><figcaption>{tr('You', 'Вы')}</figcaption></figure><figure><video ref={remoteVideo} autoPlay playsInline muted={remoteMuted} /><figcaption>{tr('Other participant', 'Собеседник')}</figcaption></figure></div><div className="interview-actions"><Button variant="outline" onClick={() => void connect()} disabled={connected}>{connected ? tr('Room connected', 'Комната подключена') : tr('Connect to room', 'Подключиться к комнате')}</Button><Button variant="outline" onClick={() => void enableCamera()} disabled={!connected || camera}><Video size={16} />{tr('Enable camera and microphone', 'Включить камеру и микрофон')}</Button>{!token && <Button disabled={!camera} onClick={() => void video.current?.call().catch(e => onError(message(e)))}>{session.ownerIsInterviewer ? tr('Call candidate', 'Позвонить кандидату') : tr('Call interviewer', 'Позвонить интервьюеру')}</Button>}<Button variant="ghost" disabled={!camera} onClick={() => { video.current?.mute(!muted); setMuted(!muted) }}>{muted ? tr('Unmute call microphone', 'Включить микрофон звонка') : tr('Mute call microphone', 'Выключить микрофон звонка')}</Button><Button variant="ghost" disabled={!camera} onClick={() => setRemoteMuted(!remoteMuted)}>{remoteMuted ? tr('Enable call sound', 'Включить звук звонка') : tr('Mute call sound', 'Выключить звук звонка')}</Button></div><Button variant="outline" disabled={!camera} onClick={() => { video.current?.stop(true); setCamera(false); endCapture() }}>{tr('Hang up', 'Завершить звонок')}</Button><p className="interview-note">{session.ownerIsInterviewer ? tr('Both participants connect and enable their devices; then the interviewer starts the call. Call sound starts muted.', 'Оба участника подключают комнату и включают устройства, затем интервьюер начинает звонок. Звук звонка сначала выключен.') : tr('Both participants connect and enable their devices; then the candidate starts the call. Sound starts muted to avoid echo on one PC.', 'Оба участника подключают комнату и включают устройства, затем кандидат начинает звонок. Звук сначала выключен, чтобы избежать эха на одном ПК.')}</p></>}
    <SpeechTurns key={JSON.stringify([session.id, session.activeQuestionId, session.status, pending, muted, epoch, !!token])} session={session} token={token} busy={busy} muted={muted} automatic={automatic} setAutomatic={setAutomatic} onBlocked={onBlocked} accept={accept} refresh={refresh} />
  </section>
}
