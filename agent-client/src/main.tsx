import { ContextHelp } from './ContextHelp'
import { useConfirmation } from './useConfirmation'
import { useCallback, useEffect, useRef, useState } from 'react'
import { createRoot } from 'react-dom/client'
import { ChevronRight, FileCode2, FolderGit2, History, LogIn, LogOut, Moon, Play, RefreshCw, Save, Settings2, ShieldCheck, Sun, X } from 'lucide-react'
import { AnswerField, FeedbackPanel, QuizProgress, QuizWorkspace, SaveIndicator } from '@sensei/quiz-ui'
import { CodeEditor } from '@sensei/quiz-ui/code-editor'
import '@fontsource/dm-mono/latin-400.css'
import '@sensei/quiz-ui/workspace.css'
import en from './i18n/en.json'
import ru from './i18n/ru.json'
import * as api from './api'
import type { Preview, Profile, Quiz, AgentState, WorkTarget } from './api'
import './style.css'
import './workspace.css'
import { ExternalContextPicker } from './ExternalContextPicker'
import type { ExternalContextSnapshot } from './api'
import { ReviewFiles } from './ReviewFiles'
import { ReportPanel } from './ReportPanel'
import { CodeReviewPanel } from './CodeReviewPanel'
import { ReviewWait } from './ReviewTrace'
import { HotfixPanel } from './HotfixPanel'
import type { ReviewRun, HotfixDraft } from './api'

type Message = keyof typeof en
export default function App() {
  const [locale, setLocale] = useState<'en' | 'ru'>(() => localStorage.getItem('sensei-agent:locale') === 'ru' || !localStorage.getItem('sensei-agent:locale') && navigator.language.startsWith('ru') ? 'ru' : 'en')
  const [dark, setDark] = useState(() => localStorage.getItem('sensei-agent:dark') === 'true')
  const t = useCallback((key: Message) => locale === 'ru' ? ru[key] : en[key], [locale])
  const [mode, setMode] = useState<'Personal' | 'Work'>(() => (api.pendingMode() ?? new URLSearchParams(location.search).get('account') ?? localStorage.getItem('sensei-agent:mode')) === 'Personal' ? 'Personal' : 'Work')
  const qualify = useCallback((method: string) => mode === 'Work' ? 'work.' + method : method, [mode])
  const [reviewStartedAt, setReviewStartedAt] = useState<number>()
  const [reviewRun, setReviewRun] = useState<ReviewRun | null>(null), [reviewRuns, setReviewRuns] = useState<ReviewRun[]>([])
  const [hotfix, setHotfix] = useState<HotfixDraft | null>(null), [hotfixes, setHotfixes] = useState<HotfixDraft[]>([])
  const reviewRef = useRef<ReviewRun | null>(null); reviewRef.current = reviewRun
  const [target, setTarget] = useState<WorkTarget | null>(null)
  const [root, setRoot] = useState(''), rootRef = useRef('')
  const [profile, setProfile] = useState<Profile>({ signedIn: false })
  const [sessions, setSessions] = useState<Quiz[]>([])
  const [session, setSession] = useState<Quiz | null>(null), saved = useRef<Quiz | null>(null)
  const [selectedContext, setSelectedContext] = useState<{ key: string; snapshot: ExternalContextSnapshot | null } | null>(null)
  const contextKey = [root, mode, profile.issuer, profile.ownerId, target?.repository.projectId, target?.repository.repositoryId].join('|')
  const activeContext = selectedContext?.key === contextKey ? selectedContext.snapshot : null
  const [preview, setPreview] = useState<Preview | null>(null)
  const [active, setActive] = useState(0)
  const [answers, setAnswers] = useState<Record<string, string>>({}), draft = useRef<Record<string, string>>({})
  const [assisted, setAssisted] = useState(false), assistance = useRef(false)
  const [saving, setSaving] = useState(false), [busy, setBusy] = useState('')
  const [error, setError] = useState(''), [notice, setNotice] = useState(''), [conflict, setConflict] = useState(false)
  const [ready, setReady] = useState(false), [settings, setSettings] = useState(false)
  const [server, setServer] = useState('https://localhost:5173'), [allowHttp, setAllowHttp] = useState(false)
  const queue = useRef<Promise<void>>(Promise.resolve()), mounted = useRef(true)
  const dirty = !!session && !session.completedAt && ((session.pendingAssisted ?? session.assisted) !== assisted || session.questions.some(q => answers[q.id] !== q.answer))
  const dirtyRef = useRef(dirty); dirtyRef.current = dirty
  const reportDirty = useRef(false), reviewDirty = useRef(false), hotfixDirty = useRef(false)
  const markReviewDirty = useCallback((v: boolean) => { reviewDirty.current = v }, [])
  const markHotfixDirty = useCallback((v: boolean) => { hotfixDirty.current = v }, [])
  const unsavedAuxiliary = () => reportDirty.current || reviewDirty.current || hotfixDirty.current
  const markReportDirty = useCallback((value: boolean) => { reportDirty.current = value }, [])
  const scope = JSON.stringify([mode, root, profile.signedIn, profile.issuer, profile.ownerId, profile.organizationId,
    session?.id, session?.revision, reviewRun?.id, reviewRun?.revision, hotfix?.id, hotfix?.revision, activeContext?.id])
  const { ask, dialog } = useConfirmation(t, mode, profile, scope)
  const generationBlock: Message | null = busy ? 'Wait for the current operation to finish.'
    : preview && !preview.sourceText.trim() ? 'No permitted content. Adjust the file selection or stage supported source files.'
    : !profile.signedIn ? mode === 'Work' ? 'Sign in to review code.' : 'Sign in to generate questions.'
    : mode === 'Work' && !target ? preview?.workTargets?.length
      ? 'Select a project and repository to review code.'
      : 'No authorized repository matches this remote. In the Sensei web app, open Work → Integrations → GitLab, renew your GitLab connection if required, and check permissions. Then preview staged code again.'
    : mode === 'Work' && !target?.model.enabled
      ? 'The company model is unavailable. Ask the company manager to check the model connection, then preview the code again.'
    : null

  useEffect(() => { document.documentElement.lang = locale; localStorage.setItem('sensei-agent:locale', locale) }, [locale])
  useEffect(() => { document.documentElement.dataset.theme = dark ? 'dark' : 'light'; localStorage.setItem('sensei-agent:dark', String(dark)) }, [dark])
  useEffect(() => {
    const warn = (event: BeforeUnloadEvent) => { if (dirtyRef.current || reportDirty.current || reviewDirty.current || hotfixDirty.current) event.preventDefault() }
    window.addEventListener('beforeunload', warn)
    return () => { mounted.current = false; window.removeEventListener('beforeunload', warn) }
  }, [])
  const apply = useCallback((next: Quiz | null, replace: boolean) => {
    saved.current = next; setSession(next)
    if (replace) {
      const text = Object.fromEntries(next?.questions.map(q => [q.id, q.answer]) ?? [])
      draft.current = text; setAnswers(text); assistance.current = next?.pendingAssisted ?? next?.assisted ?? false; setAssisted(assistance.current)
      setActive(Math.max(0, next?.questions.findIndex(q => !q.feedback && !q.answer.trim()) ?? 0)); setConflict(false)
    }
    if (next) sessionStorage.setItem('sensei-agent:selected:' + mode, next.id)
    else sessionStorage.removeItem('sensei-agent:selected:' + mode)
  }, [mode])
  const refresh = useCallback(async () => {
    const state = await api.query<AgentState>('state')
    setProfile((mode === 'Work' ? state.workProfile : state.profile) ?? { signedIn: false })
    const list = await api.query<Quiz[]>(qualify('quiz.list'), { root: rootRef.current })
    setSessions(list)
    if (mode === 'Work') {
      const [reviews, drafts] = await Promise.all([api.query<ReviewRun[]>('work.review.list', { root: rootRef.current }), api.query<HotfixDraft[]>('work.hotfix.list', { root: rootRef.current })]).catch((error: unknown) => {
        // Older loopback hosts do not implement these fixed Work history queries.
        if (error instanceof api.AgentError && error.code === 'invalid_request') throw new api.AgentError('work_client_unavailable')
        throw error
      })
      setReviewRuns(reviews); setHotfixes(drafts)
      if (reviewRef.current) { const next = reviews.find(r => r.id === reviewRef.current?.id); if (next) setReviewRun(next) }
    }
    return list
  }, [mode, qualify])
  const failure = useCallback((e: unknown) => {
    const code = e instanceof api.AgentError ? e.code : 'request_failed'
    if (mounted.current) { setError(code); if (code === 'code_check_revision_changed') setConflict(true); if (['stage_changed_preview_again', 'preview_exception_changed', 'invalid_preview_selection'].includes(code)) { setPreview(null); setTarget(null) } }
  }, [])
  const [reportRecovery, setReportRecovery] = useState('')
  const restoreOperation = useCallback(async (id: string) => {
    const op = await api.resume(id)
    if (op.method.startsWith('work.') !== (mode === 'Work')) throw new api.AgentError('code_check_account_mismatch')
    const result = op.result as Quiz | null
    if (Array.isArray(result?.questions)) {
      const previous = saved.current
      if (result.completedAt && previous?.id === result.id && result.questions.some(q => q.answer !== draft.current[q.id])) {
        setConflict(true); setError('code_check_revision_changed')
      } else {
        apply(result, !!result.completedAt || previous?.id !== result.id || previous.questions.length !== result.questions.length)
      }
    } else if (op.method === qualify('review.start')) {
      const run = op.result as ReviewRun
      setReviewRun(run); setPreview(null); setTarget(null)
      sessionStorage.setItem('sensei-agent:review', run.id)
    } else if (op.method.startsWith('work.hotfix.') && op.method !== 'work.hotfix.preview') {
      const next = op.result as HotfixDraft
      setHotfix(next); setPreview(null); setTarget(null)
      sessionStorage.setItem('sensei-agent:hotfix', next.id)
    } else if (op.method.startsWith(qualify('report.')) && saved.current) {
      setReportRecovery(id)
      apply(await api.query<Quiz>(qualify('quiz.get'), { id: saved.current.id }), false)
    }
  }, [apply, mode, qualify])
  const initialize = useCallback(async () => {
    setBusy('connect'); setError('')
    try {
      const connection = await api.connect()
      rootRef.current = connection.root; setRoot(connection.root)
      if (mode === 'Work' && !connection.state.workSupported) { setMode('Personal'); return }
      localStorage.setItem('sensei-agent:mode', mode)
      setProfile((mode === 'Work' ? connection.state.workProfile : connection.state.profile) ?? { signedIn: false })
      const pending = api.pendingOperation()
      if (pending) {
        try { await restoreOperation(pending) }
        catch (e) { failure(e) }
      }
      const list = await refresh()
      const selected = new URLSearchParams(location.search).get('session') ?? sessionStorage.getItem('sensei-agent:selected:' + mode)
      if (!saved.current && selected && list.some(s => s.id === selected)) apply(await api.query<Quiz>(qualify('quiz.get'), { id: selected }), true)
      if (mode === 'Work' && !saved.current) {
        const review = sessionStorage.getItem('sensei-agent:review'), hotfixId = sessionStorage.getItem('sensei-agent:hotfix')
        if (review) setReviewRun(await api.query<ReviewRun>('work.review.get', { id: review }))
        else if (hotfixId) setHotfix(await api.query<HotfixDraft>('work.hotfix.get', { id: hotfixId }))
      }
      setReady(true)
    } catch (e) { failure(e) }
    finally { setBusy('') }
  }, [apply, failure, refresh, mode, qualify, restoreOperation])
  useEffect(() => { void initialize() }, [initialize])

  useEffect(() => {
    if (mode !== 'Work' || !session?.reviewRunId) return
    let alive = true
    api.query<ReviewRun>('work.review.get', { id: session.reviewRunId }).then(r => { if (alive) setReviewRun(r) }).catch(failure)
    return () => { alive = false }
  }, [mode, session?.reviewRunId, failure])

  const save = useCallback(async () => {
    const current = saved.current
    if (!current || current.completedAt) return
    const text = { ...draft.current }, usedHelp = assistance.current
    if (current.assisted === usedHelp && current.questions.every(q => q.answer === text[q.id])) return
    setSaving(true)
    try {
      const next = await api.run<Quiz>(qualify('quiz.answers'), { id: current.id, revision: current.revision, answers: text, assisted: usedHelp })
      apply(next, false)
    } finally { if (mounted.current) setSaving(false) }
  }, [apply, qualify])
  useEffect(() => {
    if (!dirty || conflict || busy) return
    const timeout = setTimeout(() => {
      queue.current = queue.current.then(() => api.pendingOperation() ? undefined : save()).catch(failure)
    }, 650)
    return () => clearTimeout(timeout)
  }, [answers, assisted, dirty, conflict, busy, save, failure])
  async function flush() { await queue.current; if (api.pendingOperation()) throw new api.AgentError('operation_unresolved'); if (conflict) throw new api.AgentError('code_check_revision_changed'); await save() }
  function discard(title: string, proceed: (ensureCurrent: () => void) => Promise<void>) {
    if (busy) return
    if (!unsavedAuxiliary()) return proceed(() => {})
    ask({ title, action: 'Discard changes', description: 'Unsaved changes to this review or report will be lost.', proceed })
  }
  function perform(method: string, params: object = {}) {
    if (busy) return
    if (method === 'quiz.preview' || method === 'quiz.reassess' || method === 'auth.logout') {
      const title = t(method === 'auth.logout' ? 'Sign out' : method === 'quiz.reassess' ? 'Reassess saved answers' : 'Preview staged code')
      return discard(title, ensure => execute(method, params, ensure))
    }
    return execute(method, params)
  }
  async function execute(method: string, params: object, ensureCurrent?: () => void) {
    if (method === 'review.start') setReviewStartedAt(Date.now())
    setBusy(method); setError(''); setNotice('')
    let startedReview: ReviewRun | null = null
    try {
      await flush()
      ensureCurrent?.()
      if (method === 'review.start') {
        const run = await api.run<ReviewRun>('work.review.start', params); startedReview = run
        setReviewRun(run); setHotfix(null); setPreview(null); setTarget(null); sessionStorage.setItem('sensei-agent:review', run.id); sessionStorage.removeItem('sensei-agent:hotfix')
        setReviewRun(await api.run<ReviewRun>('work.review.run', { id: run.id, revision: run.revision }))
        startedReview = null
      } else if (method === 'hotfix.start') {
        const next = await api.run<HotfixDraft>('work.hotfix.start', params)
        setHotfix(next); setReviewRun(null); setPreview(null); setTarget(null); sessionStorage.setItem('sensei-agent:hotfix', next.id); sessionStorage.removeItem('sensei-agent:review')
      } else if (method === 'quiz.preview') {
        // A failed refresh must invalidate the previous recipient, not discard a report draft.
        setPreview(null); setTarget(null)
        const next = await api.query<Preview>(qualify(method), params)
        ensureCurrent?.()
        setPreview(next); setReviewRun(null); setHotfix(null)
        sessionStorage.removeItem('sensei-agent:review'); sessionStorage.removeItem('sensei-agent:hotfix')
        if ('review' in params && target) setTarget(next.workTargets?.find(x => x.repository.projectId === target.repository.projectId && x.repository.repositoryId === target.repository.repositoryId && x.model.recipientRevision === target.model.recipientRevision) ?? null)
        apply(null, true)
      } else if (method !== 'save') {
        const result = await api.run<Quiz>(qualify(method), params)
        if (result?.questions) { apply(result, true); setPreview(null); setTarget(null) }
        if (method === 'quiz.test') setNotice('Model connection succeeded.')
        if (method === 'auth.logout') { apply(null, true); setPreview(null); setReviewRun(null); setHotfix(null); sessionStorage.removeItem('sensei-agent:review'); sessionStorage.removeItem('sensei-agent:hotfix') }
      }
      await refresh()
    } catch (e) {
      if (startedReview) {
        try {
          const saved = await api.query<ReviewRun>('work.review.get', { id: startedReview.id })
          if (saved?.id === startedReview.id && saved.revision >= startedReview.revision) {
            setReviewRun(saved)
            if (api.hasReviewFailure(startedReview, saved, e)) return
          }
        } catch { /* Keep the original operation error if recovery is unavailable. */ }
      }
      failure(e)
    } finally { setBusy('') }
  }
  function changeMode(next: 'Personal' | 'Work') {
    return discard(t(next === 'Work' ? 'Work account' : 'Personal account'), async ensure => {
      try {
        await flush()
        ensure()
        apply(null, true); setPreview(null); setTarget(null); setError(''); setReviewRun(null); setHotfix(null)
        setMode(next); localStorage.setItem('sensei-agent:mode', next)
      } catch (e) { failure(e) }
    })
  }
  function select(item: Quiz | null) {
    return discard(item?.title ?? t('New check'), async ensure => {
      setBusy('open'); setError('')
      try {
        await flush()
        const next = item ? await api.query<Quiz>(qualify('quiz.get'), { id: item.id }) : null
        if (item && (!next || next.id !== item.id || next.revision < item.revision)) throw new api.AgentError('confirmation_changed')
        ensure()
        apply(next, true); setPreview(null); setReviewRun(null); setHotfix(null)
        sessionStorage.removeItem('sensei-agent:review'); sessionStorage.removeItem('sensei-agent:hotfix')
      } catch (e) { failure(e) } finally { setBusy('') }
    })
  }
  function openReview(item: ReviewRun | HotfixDraft, kind: 'review' | 'hotfix') {
    const subject = kind === 'review' ? t('Technical review') : t('HOTFIX / unchecked')
    return discard(item.binding ? subject + ' · ' + item.binding.repository.name : subject, async ensure => {
      setBusy('open'); setError('')
      try {
        await flush()
        // Do not dispose the active editor until the target has actually loaded.
        const next = await api.query<ReviewRun | HotfixDraft>('work.' + kind + '.get', { id: item.id })
        if (!next || next.id !== item.id || next.revision < item.revision) throw new api.AgentError('confirmation_changed')
        ensure()
        apply(null, true); setPreview(null)
        setReviewRun(kind === 'review' ? next as ReviewRun : null)
        setHotfix(kind === 'hotfix' ? next as HotfixDraft : null)
        sessionStorage.removeItem('sensei-agent:' + (kind === 'review' ? 'hotfix' : 'review'))
        sessionStorage.setItem('sensei-agent:' + kind, item.id)
      } catch (e) { failure(e) } finally { setBusy('') }
    })
  }
  function edit(id: string, text: string) { draft.current = { ...draft.current, [id]: text }; setAnswers(draft.current); setNotice('') }
  async function recover() {
    setBusy('recover'); setError('')
    try {
      const pending = api.pendingOperation()
      if (pending) await restoreOperation(pending)
      await refresh()
      const id = reviewRef.current?.id
      if (id) setReviewRun(await api.query<ReviewRun>('work.review.get', { id }))
    } catch (e) { failure(e) }
    finally { setBusy('') }
  }
  function acknowledgeMissing(id: string) {
    ask({
      title: t('Stop checking the result?'), action: 'Stop checking', forgetReceipt: id,
      description: 'This does not cancel the action. It may have completed. Check saved results before repeating it.',
      proceed: () => {
        api.forgetOperation(id)
        if (dirtyRef.current) { setConflict(true); setError('operation_unknown') }
        else setError('')
      },
    })
  }
  async function copyAnswers() {
    try { await navigator.clipboard.writeText(session?.questions.map(q => q.prompt + '\n\n' + (draft.current[q.id] ?? '')).join('\n\n---\n\n') ?? ''); setNotice('Answers copied.') }
    catch { setError('request_failed') }
  }
  function loadSaved() {
    if (!session) return
    ask({
      title: t('Load saved answers'), subject: session.title, action: 'Replace answers',
      description: 'Replace the text in this window with saved answers? Copy any unsaved text first.',
      proceed: async ensure => {
        const next = await api.query<Quiz>(qualify('quiz.get'), { id: session.id })
        ensure()
        if (!next || next.id !== session.id || next.revision < session.revision) throw new api.AgentError('confirmation_changed')
        apply(next, true); setError('')
      },
    })
  }
  const messages: Record<string, Message> = {
    confirmation_changed: 'The account or check changed. Close this dialog and review the current selection.',
    work_sign_in_required: 'Sign in with a Work account.',
    work_repository_remote_unavailable: 'Local remotes could not be read. Preview the code again.',
    work_repository_remote_limit: 'This repository has more than 128 remotes. Repository matching is unavailable.',
    work_repository_selection_required: 'Select an authorized project and repository.',
    work_repository_remote_mismatch: 'The local remote does not match the selected company repository. Preview the code again.',
    work_model_recipient_changed: 'The company model changed. Preview the code and confirm the current recipient again.',
    work_model_connection_disabled_or_key_unavailable: 'The company model is unavailable. Ask the company manager to configure it.',
    work_access_denied_sign_in_or_check_assignments: 'Work access was denied. Check repository assignments and GitLab access.',
    work_model_access_unavailable: 'Could not load Work access. Check the Sensei++ server and retry.',
    work_model_key_rejected_contact_manager: 'The provider rejected the company key. Contact the company manager.',
    work_model_outcome_unknown_explicit_retry_required: 'The model response was not received. Inspect saved checks before retrying.',
    work_model_invalid_output: 'The company model returned an invalid response. Saved answers remain available.',
    work_client_unavailable: 'Restart the agent with the current build to enable Work connections.',
    launch_required: 'Launch the UI again from the CLI. The one-time link may have expired or already been used.',
    host_unavailable: 'The local agent is unavailable. Restart it and reconnect; saved answers remain on this device.',
    code_check_revision_changed: 'This check changed in another window. Copy the current answers before loading the saved version.',
    stage_changed_preview_again: 'The staged code changed. Preview it again before generating questions.',
    code_check_account_mismatch: 'Sign in to the account that owns this check.', sign_in_required: 'Sign in to the account that owns this check.',
    preview_has_no_content: 'No permitted content. Adjust the file selection or stage supported source files.',
    preview_exception_changed: 'The selected occurrence changed. Preview the code again.',
    invalid_preview_selection: 'The selected files changed. Preview the code again.',
    stage_is_empty: 'No staged source files. Stage a change in Git, then preview it.',
    answer_every_question_first: 'Answer every question before requesting feedback.', codex_cli_not_found: 'Codex CLI was not found. Install it and sign in, then try again.',
    cancelled: 'The action was cancelled. Saved answers remain available.', operation_in_progress: 'Another action is running. Wait for it or cancel it.',
    operation_unknown: 'The operation is no longer available. Inspect saved checks before starting it again.',
    operation_expired: 'The saved action result expired. Check the session history before repeating the action.',
    operation_unresolved: 'The action may have completed. Check its status before continuing.',
    operation_wait_timeout: 'The action is taking longer than expected. Check its status without sending it again.',
    operation_history_full: 'This agent session is full. Check saved results and restart the local agent.',
    codex_cli_failed: 'The model request did not complete. Saved answers remain available; retry explicitly.', codex_invalid_response: 'The model request did not complete. Saved answers remain available; retry explicitly.',
  }
  const pending = !busy && !saving && api.pendingOperation()
  const missing = pending && (error === 'operation_unknown' || error === 'operation_expired')
  const shownError = pending && !missing && !['launch_required', 'operation_wait_timeout', 'code_check_account_mismatch'].includes(error) ? 'operation_unresolved' : error
  const errorView = shownError && <div className="error-banner" role="alert"><p>{t(messages[shownError] ?? 'The action failed. Saved answers remain available. Reconnect or retry the action.')}</p><code>{error || shownError}</code><div className="actions">
    {conflict ? <><button onClick={() => void copyAnswers()}>{t('Copy answers')}</button><button onClick={() => void loadSaved()}>{t('Load saved answers')}</button></> : <button disabled={!!busy} onClick={() => void (ready ? recover() : initialize())}>{t(pending ? 'Check previous action' : ready ? 'Recover operation' : 'Reconnect')}</button>}
    {missing && ready && <button onClick={() => acknowledgeMissing(pending)}>{t('Stop checking')}</button>}
  </div></div>
  const question = session?.questions[active]
  const source = session?.sourcePreview ?? preview
  const stateText = saving ? 'Saving locally…' : dirty ? 'Unsaved changes' : 'Saved locally'
  const busyLabel: Message = busy === 'review' || busy === 'review.start' ? 'Reviewing staged code…' : busy === 'hotfix' || busy === 'hotfix.start' ? 'Preparing report…' : busy === 'quiz.generate' ? 'Generating questions…' : busy === 'quiz.grade' || busy === 'quiz.reassess' ? 'Grading saved answers…' : busy === 'quiz.sync' ? 'Synchronizing result…' : busy === 'connect' || busy === 'recover' ? 'Reconnecting to the operation…' : 'Working…'
  let resultUrl: string | null = null
  if (session?.receipt && profile.issuer) {
    try { const url = new URL(session.receipt.path, profile.issuer); if (url.origin === new URL(profile.issuer).origin && url.pathname.startsWith('/learn/code-checks')) resultUrl = url.href } catch { /* Invalid receipt destinations are not offered. */ }
  }
  // A stage jump only changes local focus/scroll. It never starts an operation or rewrites the bootstrap URL.
  const steps: { label: Message; target: string; available: boolean }[] = [
    { label: 'Staged changes', target: 'agent-source', available: !session && !reviewRun && !hotfix },
    ...(mode === 'Work' && !hotfix ? [{ label: 'Task context (optional)' as Message, target: 'agent-context', available: !!preview && !!target && !session && !reviewRun }] : []),
    ...(mode === 'Work' && !hotfix ? [{ label: 'Technical review' as Message, target: 'agent-review', available: !!reviewRun }] : []),
    ...(!hotfix ? [{ label: 'Questionnaire' as Message, target: 'agent-quiz', available: !!session }] : []),
    { label: hotfix ? 'HOTFIX / unchecked' : 'Report', target: 'agent-report', available: !!hotfix || !!session?.completedAt },
  ]
  const activeStep = hotfix || session?.completedAt ? 'agent-report' : session ? 'agent-quiz' : reviewRun || busy === 'review.start' ? 'agent-review' : 'agent-source'
  function jump(id: string) { const section = document.getElementById(id); if(section){section.focus({ preventScroll:true });section.scrollIntoView({block:'start'})} }
  return <div className="agent-app">{dialog}{busy === 'review.start' && !reviewRun && <ReviewWait startedAt={reviewStartedAt} t={t} />}
    <button className="skip-agent" onClick={() => jump(ready ? 'agent-workspace' : 'agent-startup')}>{t('Skip to workspace')}</button><header className="app-header"><a className="brand" href="#" onClick={e => { e.preventDefault(); if (!busy) void select(null) }} aria-label="Sensei++"><span className="brand-symbol" aria-hidden="true" /><strong>Sensei<span>++</span></strong></a><span className="header-product">{t('Local agent')}</span><div className="header-controls">
      <label className="sr-only" htmlFor="account-type">{t('Account type')}</label><select id="account-type" value={mode} disabled={!!busy || conflict || !!api.pendingOperation()} onChange={e => void changeMode(e.target.value as 'Personal' | 'Work')}><option value="Work">{t('Work account')}</option><option value="Personal">{t('Personal account')}</option></select>
      <label className="sr-only" htmlFor="locale">{t('Language')}</label><select id="locale" value={locale} onChange={e => setLocale(e.target.value as 'en' | 'ru')}><option value="en">EN</option><option value="ru">RU</option></select>
      <button className="icon-button" aria-label={t('Appearance')} title={t(dark ? 'Light' : 'Dark')} onClick={() => setDark(!dark)}>{dark ? <Sun /> : <Moon />}</button>
      <button className="icon-button" aria-label={t(settings ? 'Close settings' : 'Settings')} aria-expanded={settings} onClick={() => setSettings(!settings)}><Settings2 /></button>
    </div></header>
    {!ready ? <main className="startup" id="agent-startup" tabIndex={-1}><h1>{t('Code checks')}</h1>{busy && <p role="status">{t('Loading local session…')}</p>}{errorView}<p>{t('Start the agent from a Git repository.')}</p><code>sensei-agent ui</code></main> : <>
      <div className="repo-bar"><FolderGit2 size={20} /><span className="repo-path">{root}</span><span className="account">{profile.signedIn ? profile.displayName : t('Not signed in')}</span></div>
      {settings && <section className="settings-panel" aria-label={t('Settings')}>
        <div><h2>{t(mode === 'Work' ? 'Work connection' : 'Personal connection')}</h2>{profile.signedIn ? <><p>{profile.issuer}</p><button disabled={!!busy || dirty} onClick={() => void perform('auth.logout')}><LogOut size={17} />{t('Sign out')}</button></> : <form onSubmit={e => { e.preventDefault(); void perform('auth.login', { server, allowInsecureLoopback: allowHttp }) }}><label htmlFor="server">{t('Sensei++ server')}</label><input id="server" type="url" required value={server} onChange={e => setServer(e.target.value)} /><label className="check-label"><input type="checkbox" checked={allowHttp} onChange={e => setAllowHttp(e.target.checked)} />{t('Allow HTTP for a local server')}</label><p>{t(mode === 'Work' ? 'Authorize a Work account in the browser. Personal and Work connections are stored separately.' : 'Authorize a Personal account in the browser for own-project checks.')}</p><button className="primary" disabled={!!busy}><LogIn size={17} />{t(mode === 'Work' ? 'Sign in to Work' : 'Sign in to Personal')}</button></form>}</div>
        <div><h2>{t('Model connection')}</h2>{mode === 'Work' ? <p>{t('Work checks use the company model. Access and recipient are checked for the selected repository before sending code.')}</p> : <><ContextHelp label={t('About the local Codex connection')}>{t('Codex CLI uses its existing login and settings.')}</ContextHelp><p>{t('Testing sends a request to the model.')}</p><button disabled={!!busy} onClick={() => void perform('quiz.test')}>{t('Test Codex CLI')}</button></>}</div>
      </section>}
      <div className="app-body"><aside className="history-panel" aria-label={t('Session history')}><div className="history-heading"><History size={18} /><h2>{t('Session history')}</h2></div><button className="new-check" disabled={!!busy || conflict} onClick={() => void select(null)}><FileCode2 size={18} />{t('New check')}</button>
        {!sessions.length && (mode !== 'Work' || !reviewRuns.length && !hotfixes.length) && <p className="empty-history">{t('No saved checks.')}</p>}
        <nav>{mode === 'Work' && <>{reviewRuns.map(r => <button key={r.id} className={`session-item ${reviewRun?.id === r.id ? 'selected' : ''}`} disabled={!!busy} onClick={() => void openReview(r, 'review')}><strong>{t('Technical review')}</strong><span>{r.binding.repository.name} · {new Date(r.createdAt).toLocaleDateString(locale)}</span></button>)}{hotfixes.map(d => <button key={d.id} className={`session-item ${hotfix?.id === d.id ? 'selected' : ''}`} disabled={!!busy} onClick={() => void openReview(d, 'hotfix')}><strong>{t('HOTFIX / unchecked')}</strong><span>{d.presentation.title || new Date(d.createdAt).toLocaleDateString(locale)}</span></button>)}</>}{sessions.map(item => <button key={item.id} className={`session-item ${session?.id === item.id ? 'selected' : ''}`} aria-current={session?.id === item.id ? 'page' : undefined} disabled={!!busy || conflict} onClick={() => void select(item)}><strong>{item.title}</strong><span>{new Date(item.createdAt).toLocaleDateString(locale === 'ru' ? 'ru-RU' : 'en-US')} · {t(item.receipt ? 'Synced' : item.completedAt ? mode === 'Work' ? 'Saved locally' : 'Not synced' : 'In progress')}</span></button>)}</nav>
        <div className="storage-note"><ShieldCheck size={19} /><p>{t('Saved answers are protected on this Windows device.')}</p></div>
      </aside><main id="agent-workspace" tabIndex={-1} className="workspace-main"><div className="page-heading"><h1>{session?.title ?? t('Code checks')}</h1>{session && <SaveIndicator icon={<Save size={16} />} text={t(stateText)} />}</div>
        <nav className="stage-rail" aria-label={t('Review workflow')}><ol>{steps.map((step,index)=><li key={step.target}><button type="button" aria-current={activeStep === step.target ? 'step' : undefined} disabled={!step.available} onClick={()=>jump(step.target)}><span className="stage-number" aria-hidden="true">{index+1}</span>{t(step.label)}</button></li>)}</ol></nav>
        {errorView}{notice && <p className="notice" role="status">{t(notice as Message)}</p>}
        {busy && <div className="busy-banner" role="status"><span>{t(busyLabel)}</span>{(api.pendingOperation() || ['quiz.generate', 'quiz.grade', 'quiz.reassess', 'quiz.sync', 'quiz.test', 'auth.login'].includes(busy)) && <button onClick={() => void api.cancel().catch(failure)}><X size={16} />{t('Cancel operation')}</button>}</div>}
        {!session && !preview && !reviewRun && !hotfix && <section className="new-session" id="agent-source" tabIndex={-1}><div className="source-emblem"><FileCode2 size={40} /></div><h2>{t('Staged changes')}</h2><button className="primary" disabled={!!busy || mode === 'Work' && !profile.signedIn} onClick={() => void perform('quiz.preview', { root })}><Play size={18} />{t('Preview staged code')}</button>{!profile.signedIn && <button onClick={() => setSettings(true)}><LogIn size={18} />{t('Sign in')}</button>}</section>}
        {preview && !session && <section className="stage-panel" id="agent-source" tabIndex={-1}><div className="section-toolbar"><h2>{t('Source preview')}</h2><span>{t('Files')}: {preview.files.length}</span></div><ReviewFiles preview={preview} t={t} busy={!!busy} qualify={qualify} failure={failure} change={review => void perform('quiz.preview', { root, review })} />{!preview.entries && <ul className="file-list">{preview.files.map(file => <li key={file}><FileCode2 size={15} /><code>{file}</code></li>)}</ul>}<CodeEditor value={preview.sourceText} onChange={() => {}} disabled label={t('Source preview')} /><div className="processing-note"><h3>{t('Source processing')}</h3>{mode === 'Work' ? <>{preview.workRemotes && <><h3>{t('Local remotes')}</h3><ul className="remote-list">{preview.workRemotes?.map(remote => <li key={remote.name}><strong>{remote.name}</strong><span>{remote.identities.join(', ')}</span>{remote.hasUnsupportedAddress && <span>{t('Unsupported remote address')}</span>}{!preview.workTargets?.some(x => x.matchedRemotes?.includes(remote.name)) && <span>{t('No authorized match')}</span>}</li>)}</ul>{!preview.workRemotes?.length && <p>{t('No local remotes configured.')}</p>}</>}<label htmlFor="work-repository">{t('Project and repository')}</label><select id="work-repository" value={target ? target.repository.projectId + ':' + target.repository.repositoryId : ''} disabled={!!busy} onChange={e => setTarget(preview.workTargets?.find(x => x.repository.projectId + ':' + x.repository.repositoryId === e.target.value) ?? null)}><option value="">{t('Select a repository')}</option>{preview.workTargets?.map(x => <option key={x.repository.projectId + ':' + x.repository.repositoryId} value={x.repository.projectId + ':' + x.repository.repositoryId}>{x.repository.projectName} / {x.repository.name}{x.matchedRemotes?.length ? ' — ' + x.matchedRemotes.join(', ') : ''}</option>)}</select>{target && <ExternalContextPicker key={contextKey} root={root} target={target} approved={activeContext} onChange={snapshot => setSelectedContext({ key: contextKey, snapshot })} activity={value => setBusy(value ? 'context' : '')} t={t} />}{target && <dl className="recipient-details"><dt>{t('Model')}</dt><dd>{target.model.model}</dd><dt>{t('Recipient')}</dt><dd>{target.model.endpoint}</dd><dt>{t('Rules revision')}</dt><dd>{target.rulesRevision}</dd></dl>}<p>{t('Code and answers are sent directly from this device to the selected company model. Provider credentials stay in the agent.')}</p></> : <p>{t('The preview is sent through Codex CLI to the configured model when questions are generated.')}</p>}<p>{t('The full source preview stays in protected local history.')}</p></div>{generationBlock && <p id="generation-block-reason" className="generation-block" role="status">{t(generationBlock)}</p>}<div className="actions"><button className="primary" disabled={generationBlock !== null} aria-describedby={generationBlock ? 'generation-block-reason' : undefined} onClick={() => void perform(mode === 'Work' ? 'review.start' : 'quiz.generate', { root, contextId: mode === 'Work' ? activeContext?.id : undefined, fingerprint: preview.fingerprint, review: preview.review, ...(target && mode === 'Work' ? { selection: { projectId: target.repository.projectId, repositoryId: target.repository.repositoryId, recipientRevision: target.model.recipientRevision } } : {}) })}>{t(mode === 'Work' ? 'Run code review' : 'Generate questions')}<ChevronRight size={18} /></button>{mode === 'Work' && <button disabled={!!busy || !profile.signedIn || !target} onClick={() => void perform('hotfix.start', { root, contextId: activeContext?.id, fingerprint: preview.fingerprint, review: preview.review, selection: target && { projectId: target.repository.projectId, repositoryId: target.repository.repositoryId, recipientRevision: target.model.recipientRevision } })}>{t('Prepare unchecked HOTFIX')}</button>}{!profile.signedIn && <button onClick={() => setSettings(true)}>{t('Sign in')}</button>}<button disabled={!!busy} onClick={() => void perform('quiz.preview', { root })}><RefreshCw size={16} />{t('Preview staged code')}</button></div></section>}
        {reviewRun && mode === 'Work' && <><div id="agent-review" tabIndex={-1}><CodeReviewPanel ask={ask} key={reviewRun.id} run={reviewRun} t={t} changed={setReviewRun} questionnaire={next => { apply(next, true); setPreview(null); void refresh() }} activity={value => setBusy(value ? 'review' : '')} dirty={markReviewDirty} blocked={!!busy && busy !== 'review'} starting={busy === 'review.start' ? reviewStartedAt : undefined} hasQuestionnaire={!!session} /></div>{!session && <details className="source-details"><summary>{t('Original source preview')}</summary><ReviewFiles preview={reviewRun.source} t={t} /><CodeEditor value={reviewRun.source.sourceText} onChange={() => {}} disabled label={t('Original source preview')} /></details>}</>}
        {hotfix && mode === 'Work' && <div id="agent-report" tabIndex={-1}><HotfixPanel key={hotfix.id} draft={hotfix} profile={profile} t={t} changed={setHotfix} activity={value => setBusy(value ? 'hotfix' : '')} dirty={markHotfixDirty} /></div>}
        {session && question && <>
          {session.work && <p className="work-context">{session.work.repository.projectName} / {session.work.repository.name} · {session.work.model.model} · {session.work.model.endpoint}</p>}
          <div id="agent-quiz" tabIndex={-1}><QuizProgress count={session.questions.length} current={active} label={t('Choose a question')} answered={session.questions.map(q => !!answers[q.id]?.trim())} onSelect={index => { setActive(index); requestAnimationFrame(() => document.getElementById('active-question')?.focus()) }} /></div>
          <QuizWorkspace context={<>{!source && <h2>{t('Original source preview')}</h2>}{source ? <details open className="source-details"><summary>{t('Original source preview')}</summary><ContextHelp label={t('About the original preview')}>{t('Local source is read-only.')}</ContextHelp>{!source.entries && <div className="file-list">{source.files.map(file => <code key={file}>{file}</code>)}</div>}<ReviewFiles preview={source} t={t} /><CodeEditor value={source.sourceText} onChange={() => {}} disabled label={t('Original source preview')} /></details> : <p className="context-missing">{t('The full original preview is unavailable for this older check. Saved code references are shown below.')}</p>}<h3>{t('Saved code reference')}</h3><pre className="code-reference">{question.codeReference}</pre></>}>
            <div className="question-heading">{question.followsUpQuestionId && <p>{t('Fresh case after answer help')}</p>}<span>{t('Question')} {active + 1} / {session.questions.length}</span><h2 id="active-question" tabIndex={-1} key={question.id}>{question.prompt}</h2></div>
            <AnswerField id="quiz-answer" label={t('Your answer')} value={answers[question.id] ?? ''} onChange={text => edit(question.id, text)} disabled={!!session.completedAt || !!question.feedback || !!busy} />
            {question.feedback && <FeedbackPanel><div className="section-toolbar"><h3>{t('AI feedback')}</h3><strong>{question.score === null ? t('Unassessed') : `${Math.round(question.score * 100)}%`}</strong></div><p className="feedback-text">{question.feedback}</p>{question.rubric && <details><summary>{t('Expected reasoning')}</summary><p className="feedback-text">{question.rubric}</p></details>}</FeedbackPanel>}
          </QuizWorkspace>
          {!session.completedAt ? <footer className="quiz-footer"><label className="check-label"><input type="checkbox" checked={assisted} disabled={!!busy} onChange={e => { assistance.current = e.target.checked; setAssisted(e.target.checked) }} />{t('I used hints or AI when answering')}</label><p>{t('Answer grading also uses the configured model.')}</p><div className="actions"><button disabled={!!busy || conflict || !dirty || saving} onClick={() => void perform('save')}><Save size={17} />{t('Save answers')}</button><button className="primary" disabled={!!busy || conflict || session.questions.some(q => !answers[q.id]?.trim())} onClick={() => void perform('quiz.grade', { id: session.id })}>{t('Get AI feedback')}<ChevronRight size={18} /></button></div></footer> : <footer className="quiz-footer"><div className="result-state"><ShieldCheck size={18} />{t(mode === 'Work' ? 'Saved locally' : session.receipt ? 'Synced' : 'Not synced')}</div>{mode === 'Work' && <p>{t('The questionnaire is complete. Review the final report before sending it to the project lead.')}</p>}{mode === 'Personal' && !session.receipt && <p>{t('Sync sends questions, answers, linked code lines and results to the signed-in Sensei++ server.')} <strong>{profile.issuer}</strong></p>}<div className="actions">{resultUrl && <a className="button-link" href={resultUrl} target="_blank" rel="noreferrer">{t('Open result on Sensei++')}</a>}<button disabled={!!busy} onClick={() => void perform('quiz.reassess', { id: session.id })}><RefreshCw size={17} />{t('Reassess saved answers')}</button></div></footer>}
          {session.completedAt && <div id="agent-report" tabIndex={-1}><ReportPanel key={session.id} recovery={reportRecovery} session={session} profile={profile} qualify={qualify} t={t} dirty={markReportDirty} activity={value => setBusy(value ? 'report' : '')} changed={async () => { await refresh(); apply(await api.query<Quiz>(qualify('quiz.get'), { id: session.id }), false) }} /></div>}
        </>}
      </main></div>
    </>}
  </div>
}
createRoot(document.getElementById('root')!).render(<App />)
