import { Dialog } from '@base-ui/react/dialog'
import { Tooltip } from '@base-ui/react/tooltip'
import { ToastProvider } from './ToastProvider'
import { Loading } from './Loading'
import { useNotify } from './useNotify'
import { VerifiedQuestionnaire } from './VerifiedQuestionnaire'
import { VerificationSummary } from '@sensei/quiz-ui'
import { SourceBlock } from './SourceBlock'
import { ContextHelp } from './ContextHelp'
import { useConfirmation } from './useConfirmation'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { createRoot } from 'react-dom/client'
import { ChevronRight, FileCode2, FolderGit2, History, LogIn, LogOut, Moon, Play, RefreshCw, Save, Settings2, ChevronLeft, Sun, X } from 'lucide-react'
import { AnswerField, FeedbackPanel, QuizProgress, QuizWorkspace, SaveIndicator } from '@sensei/quiz-ui'
import { captureTask, tooLarge, type TaskSelection } from './taskSelection'
import '@fontsource/dm-mono/latin-400.css'
import '@sensei/quiz-ui/workspace.css'
import en from './i18n/en.json'
import ru from './i18n/ru.json'
import * as api from './api'
import type { Preview, Profile, Quiz, AgentState, WorkTarget } from './api'
import './style.css'
import './workspace.css'
import './reader.css'
import { ExternalContextPicker } from './ExternalContextPicker'
import { ReviewFiles } from './ReviewFiles'
import { ReportPanel } from './ReportPanel'
import { CodeReviewPanel } from './CodeReviewPanel'
import { ReviewWait } from './ReviewTrace'
import { HotfixPanel } from './HotfixPanel'
import type { ReviewRun, HotfixDraft } from './api'

type Message = keyof typeof en
type WorkModelProvider = 'gateway' | 'codex_cli'
const modelErrors: Record<string, Message> = {
  codex_cli_not_found: 'Codex CLI was not found. Install it and reopen the agent.',
  codex_cli_sign_in_required: 'Sign in to Codex CLI, then check again.',
  codex_cli_timeout: 'Codex CLI did not respond in time.',
  codex_cli_quota_exceeded: 'Your Codex quota is unavailable. Check your Codex account.',
  codex_cli_restrictions_unavailable: "This Codex CLI can’t verify restricted access. Update Codex or choose another provider.",
  codex_cli_failed: 'Codex CLI could not complete the request. Check its connection and try again.',
  work_cli_not_allowed: 'Your company has not approved Codex CLI for this repository.',
}
export default function App() {
  const notify = useNotify()
  const [locale, setLocale] = useState<'en' | 'ru'>(() => localStorage.getItem('sensei-agent:locale') === 'ru' || !localStorage.getItem('sensei-agent:locale') && navigator.language.startsWith('ru') ? 'ru' : 'en')
  const [dark, setDark] = useState(() => localStorage.getItem('sensei-agent:dark') === 'true')
  const t = useCallback((key: Message) => locale === 'ru' ? ru[key] : en[key], [locale])
  const [mode, setMode] = useState<'Personal' | 'Work'>(() => (api.pendingMode() ?? new URLSearchParams(location.search).get('account') ?? localStorage.getItem('sensei-agent:mode')) === 'Personal' ? 'Personal' : 'Work')
  const [neutral, setNeutral] = useState(false)
  const qualify = useCallback((method: string) => mode === 'Work' ? 'work.' + method : method, [mode])
  const [reviewStartedAt, setReviewStartedAt] = useState<number>()
  const [reviewRun, setReviewRun] = useState<ReviewRun | null>(null), [reviewRuns, setReviewRuns] = useState<ReviewRun[]>([])
  const [hotfix, setHotfix] = useState<HotfixDraft | null>(null), [hotfixes, setHotfixes] = useState<HotfixDraft[]>([])
  const reviewRef = useRef<ReviewRun | null>(null); reviewRef.current = reviewRun
  const [target, setTarget] = useState<WorkTarget | null>(null)
  const [cliStatus, setCliStatus] = useState<{ key: string; checkedTarget: WorkTarget; error: Message | null } | null>(null)
  const [cliCheck, setCliCheck] = useState(0)
  const [root, setRoot] = useState(''), rootRef = useRef('')
  const [profile, setProfile] = useState<Profile>({ signedIn: false })
  const provider: WorkModelProvider = profile.preferredWorkModel === 'codex_cli' ? 'codex_cli' : 'gateway'
  const [sessions, setSessions] = useState<Quiz[]>([])
  const [session, setSession] = useState<Quiz | null>(null), saved = useRef<Quiz | null>(null)
  const [selectedContext, setSelectedContext] = useState<{ key: string; task: TaskSelection } | null>(null)
  const contextKey = [root, mode, profile.issuer, profile.ownerId, profile.organizationId, target?.repository.projectId, target?.repository.repositoryId, target?.model.recipientRevision].join('|')
  const activeContext = selectedContext?.key === contextKey ? selectedContext.task : { sources: [], note: '' }
  const [preview, setPreview] = useState<Preview | null>(null)
  const [active, setActive] = useState(0)
  const [answers, setAnswers] = useState<Record<string, string>>({}), draft = useRef<Record<string, string>>({})
  const [saving, setSaving] = useState(false), [busy, setBusy] = useState('')
  const [error, setError] = useState(''), [notice, setNotice] = useState(''), [conflict, setConflict] = useState(false)
  const [ready, setReady] = useState(false), [settings, setSettings] = useState(false)
  const [server, setServer] = useState('https://localhost:5173'), [allowHttp, setAllowHttp] = useState(false)
  const queue = useRef<Promise<void>>(Promise.resolve()), mounted = useRef(true)
  const dirty = !!session && !session.completedAt && session.questions.some(q => answers[q.id] !== q.answer)
  const dirtyRef = useRef(dirty); dirtyRef.current = dirty
  const [observing, setObserving] = useState(false)
  const reportDirty = useRef(false), reviewDirty = useRef(false), hotfixDirty = useRef(false)
  const markReviewDirty = useCallback((v: boolean) => { reviewDirty.current = v }, [])
  const markHotfixDirty = useCallback((v: boolean) => { hotfixDirty.current = v }, [])
  const unsavedAuxiliary = () => reportDirty.current || reviewDirty.current || hotfixDirty.current
  const markReportDirty = useCallback((value: boolean) => { reportDirty.current = value }, [])
  const scope = JSON.stringify([mode, root, profile.signedIn, profile.issuer, profile.ownerId, profile.organizationId,
    session?.id, session?.revision, reviewRun?.id, reviewRun?.revision, hotfix?.id, hotfix?.revision, activeContext.snapshot?.id])
  const { ask, dialog } = useConfirmation(t, mode, profile, scope)
  const selectedModel = provider === 'codex_cli' ? target?.cliModel : target?.model
  const projectId = target?.repository.projectId, repositoryId = target?.repository.repositoryId
  const cliRevision = target?.cliModel?.enabled ? target.cliModel.recipientRevision : undefined
  const cliKey = JSON.stringify([root, profile.issuer, profile.ownerId, profile.organizationId, projectId, repositoryId, cliRevision, cliCheck])
  const cliError = cliStatus?.key === cliKey && cliStatus.checkedTarget === target ? cliStatus.error : undefined
  const selection = target && selectedModel ? { projectId: target.repository.projectId, repositoryId: target.repository.repositoryId,
    recipientRevision: selectedModel.recipientRevision, ...(provider === 'codex_cli' ? { provider } : {}) } : undefined
  useEffect(() => {
    if (mode !== 'Work' || !profile.signedIn || provider !== 'codex_cli' || !target || !projectId || !repositoryId || cliRevision === undefined) return
    let active = true
    api.query<{ ready: boolean }>('work.model.status', { root, selection: { projectId, repositoryId, recipientRevision: cliRevision, provider } })
      .then(result => { if (active) setCliStatus({ key: cliKey, checkedTarget: target, error: result.ready ? null : 'Could not verify Codex CLI. Check again.' }) })
      .catch((e: unknown) => { if (active) setCliStatus({ key: cliKey, checkedTarget: target, error: e instanceof api.AgentError ? (e.code === 'work_model_recipient_changed' ? 'The company model changed. Preview the code and confirm the current recipient again.' : modelErrors[e.code]) ?? 'Could not verify Codex CLI. Check again.' : 'Could not verify Codex CLI. Check again.' }) })
    return () => { active = false }
  }, [mode, profile.signedIn, provider, target, projectId, repositoryId, cliRevision, cliKey, root])
  const generationBlock: Message | null = busy ? 'Wait for the current operation to finish.'
    : mode === 'Work' && tooLarge(activeContext) ? 'Select up to 20 sources, 24,000 characters each and 120,000 in total.'
    : preview && !preview.sourceText.trim() ? 'No permitted content. Adjust the file selection or stage supported source files.'
    : !profile.signedIn ? mode === 'Work' ? 'Sign in to review code.' : 'Sign in to generate questions.'
    : mode === 'Work' && !target ? preview?.workTargets?.length
      ? 'Select a project and repository to review code.'
      : 'No authorized repository matches this remote. In the Sensei web app, open Work → Integrations → GitLab, renew your GitLab connection if required, and check permissions. Then preview staged code again.'
    : mode === 'Work' && provider === 'codex_cli'
      ? !selectedModel?.enabled ? 'Your company has not approved Codex CLI for this repository.'
        : cliError === undefined ? 'Checking Codex CLI…' : cliError
    : mode === 'Work' && !selectedModel?.enabled
      ? 'The company model is unavailable. Ask the company manager to check the model connection, then preview the code again.'
    : null

  useEffect(() => { document.documentElement.lang = locale; localStorage.setItem('sensei-agent:locale', locale) }, [locale])
  useEffect(() => { document.documentElement.dataset.theme = dark ? 'dark' : 'light'; localStorage.setItem('sensei-agent:dark', String(dark)) }, [dark])
  useEffect(() => {
    const warn = (event: BeforeUnloadEvent) => { if (document.querySelector("[data-observing]") || dirtyRef.current || reportDirty.current || reviewDirty.current || hotfixDirty.current) event.preventDefault() }
    window.addEventListener('beforeunload', warn)
    return () => { mounted.current = false; window.removeEventListener('beforeunload', warn) }
  }, [])
  const apply = useCallback((next: Quiz | null, replace: boolean) => {
    saved.current = next; setSession(next)
    if (replace) {
      const text = Object.fromEntries(next?.questions.map(q => [q.id, q.answer]) ?? [])
      draft.current = text; setAnswers(text)
      setActive(Math.max(0, next?.questions.findIndex(q => !q.feedback && !q.answer.trim()) ?? 0)); setConflict(false)
    }
    if (next) sessionStorage.setItem('sensei-agent:selected:' + mode, next.id)
    else sessionStorage.removeItem('sensei-agent:selected:' + mode)
  }, [mode])
  const refresh = useCallback(async () => {
    const state = await api.query<AgentState>('state')
    const route = new URLSearchParams(location.search)
    const activeMode = route.has('session') ? route.get('account') ?? state.activeAccount : state.activeAccount
    setNeutral(activeMode === null)
    if (activeMode === null) { setProfile({ signedIn: false }); setSessions([]); setReviewRuns([]); setHotfixes([]); return [] }
    if ((activeMode === 'Work' || activeMode === 'Personal') && activeMode !== mode) { setMode(activeMode); return [] }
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
    if (mounted.current) { if (code === 'account_changed') { setReady(false); setProfile({ signedIn: false }); setNeutral(true) }; setError(code); if (code === 'code_check_revision_changed') setConflict(true); if (['stage_changed_preview_again', 'preview_exception_changed', 'invalid_preview_selection'].includes(code)) { setPreview(null); setTarget(null) } }
  }, [])
  const [reportRecovery, setReportRecovery] = useState('')
  const restoreOperation = useCallback(async (id: string) => {
    const op = await api.resume(id)
    if (op.method === 'auth.login.auto' || op.method === 'auth.logout.active') return
    if (op.method.startsWith('work.') !== (mode === 'Work')) throw new api.AgentError('code_check_account_mismatch')
    const result = op.result as Quiz | null
    if (Array.isArray(result?.questions)) {
      const previous = saved.current
      if (!result.verification && result.completedAt && previous?.id === result.id && result.questions.some(q => q.answer !== draft.current[q.id])) {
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
      const route = new URLSearchParams(location.search)
      const legacyPin = route.has('session') ? route.get('account') : null
      const activeMode = legacyPin ?? connection.state.activeAccount
      if ((activeMode === 'Work' || activeMode === 'Personal') && activeMode !== mode) { setMode(activeMode); return }
      if (activeMode === undefined && mode === 'Work' && !connection.state.workSupported) { setMode('Personal'); return }
      if (activeMode === null) { setNeutral(true); setSettings(true); setProfile({ signedIn: false }); setReady(true) }
      localStorage.setItem('sensei-agent:mode', mode)
      setProfile((mode === 'Work' ? connection.state.workProfile : connection.state.profile) ?? { signedIn: false })
      const pending = api.pendingOperation()
      if (pending) {
        try { await restoreOperation(pending) }
        catch (e) { failure(e) }
      }
      const list = await refresh()
      if (activeMode === null) { setReady(true); return }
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
    const text = { ...draft.current }
    if (current.questions.every(q => q.answer === text[q.id])) return
    setSaving(true)
    try {
      const next = await api.run<Quiz>(qualify('quiz.answers'), { id: current.id, revision: current.revision, answers: text })
      apply(next, false)
    } finally { if (mounted.current) setSaving(false) }
  }, [apply, qualify])
  useEffect(() => {
    if (!dirty || conflict || busy) return
    const timeout = setTimeout(() => {
      queue.current = queue.current.then(() => api.pendingOperation() ? undefined : save()).catch(failure)
    }, 650)
    return () => clearTimeout(timeout)
  }, [answers, dirty, conflict, busy, save, failure])
  async function flush() { await queue.current; if (api.pendingOperation()) throw new api.AgentError('operation_unresolved'); if (conflict) throw new api.AgentError('code_check_revision_changed'); await save() }
  function discard(title: string, proceed: (ensureCurrent: () => void) => Promise<void>) {
    if (busy) return
    if (!unsavedAuxiliary()) return proceed(() => {})
    ask({ title, action: 'Discard changes', description: 'Unsaved changes to this review or report will be lost.', proceed })
  }
  function perform(method: string, params: object = {}) {
    if (busy) return
    if (method === 'quiz.preview' || method === 'quiz.retake' || method === 'auth.logout') {
      const title = t(method === 'auth.logout' ? 'Sign out' : method === 'quiz.retake' ? 'Retake questionnaire' : 'Preview staged code')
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
      if ((method === 'review.start' || method === 'hotfix.start') && 'selection' in params) {
        const contextId = await captureTask(activeContext, root, params.selection)
        const contextNote = method === 'review.start' ? activeContext.note.trim() || undefined : undefined
        params = { ...params, contextId, contextNote }
      }
      if (method === 'review.start') {
        const run = await api.run<ReviewRun>('work.review.start', params); startedReview = run
        setReviewRun(run); setHotfix(null); setPreview(null); setTarget(null); sessionStorage.setItem('sensei-agent:review', run.id); sessionStorage.removeItem('sensei-agent:hotfix')
        setReviewRun(await api.run<ReviewRun>('work.review.run', { id: run.id, revision: run.revision, prepareQuestions: true }))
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
        if (!('review' in params)) setSelectedContext(null)
        if ('review' in params && target) setTarget(next.workTargets?.find(x => x.repository.projectId === target.repository.projectId && x.repository.repositoryId === target.repository.repositoryId && x.model.recipientRevision === target.model.recipientRevision) ?? null)
        apply(null, true)
      } else if (method !== 'save') {
        const result = await api.run<Quiz>(method === 'auth.login' ? 'auth.login.auto' : method === 'auth.logout' ? 'auth.logout.active' : qualify(method), params)
        if (result?.questions) { apply(result, true); setPreview(null); setTarget(null) }
        if (method === 'quiz.test' || method === 'model.test') notify('success', t('Model connection succeeded.'))
        if (method === 'model.preference') notify('success', t('Model preference saved.'))
        if (method === 'auth.login') setSettings(false)
        if (method === 'auth.logout') { setSettings(true); apply(null, true); setPreview(null); setReviewRun(null); setHotfix(null); sessionStorage.removeItem('sensei-agent:review'); sessionStorage.removeItem('sensei-agent:hotfix') }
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
      if (e instanceof api.AgentError && e.code === 'cancelled' && !api.pendingOperation()) { setNotice('Operation cancelled.'); return }
      if (['quiz.test', 'model.test', 'model.preference', 'quiz.grade', 'quiz.retake', 'hotfix.start'].includes(method))
        notify('error', t((e instanceof api.AgentError ? messages[e.code] : undefined) ?? 'The action failed. Saved answers remain available. Reconnect or retry the action.'))
      failure(e)
    } finally { setBusy('') }
  }
  function select(item: Quiz | null) {
    if (observing) return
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
    if (observing) return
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
    openrouter_invalid_quiz: 'The local agent could not create the questionnaire. Retry question generation.',
    state_busy: 'The local agent is busy. Check the latest status before trying again.',
    retake_not_available: 'Only results below 75% qualify for a retake.',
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
    account_changed: 'account_changed',
    external_context_changed_during_capture: 'A GitLab source changed. Remove it and select it again to review the updated text.',
    external_context_contains_credentials: 'A source or note contains credentials. Remove them before starting.',
    invalid_context_note: 'Check the reviewer note and try again.',
    external_context_too_large: 'Select up to 20 sources, 24,000 characters each and 120,000 in total.',
    external_context_unavailable: 'Could not load task context. Check GitLab connection and source access, then retry.',
    stage_is_empty: 'No staged source files. Stage a change in Git, then preview it.',
    answer_every_question_first: 'Answer every question before requesting feedback.', codex_cli_not_found: 'Codex CLI was not found. Install it and sign in, then try again.',
    cancelled: 'The action was cancelled. Saved answers remain available.', operation_in_progress: 'Another action is running. Wait for it or cancel it.',
    operation_unknown: 'The operation is no longer available. Inspect saved checks before starting it again.',
    operation_expired: 'The saved action result expired. Check the session history before repeating the action.',
    operation_unresolved: 'The action may have completed. Check its status before continuing.',
    operation_wait_timeout: 'The action is taking longer than expected. Check its status without sending it again.',
    operation_history_full: 'This agent session is full. Check saved results and restart the local agent.',
    ...modelErrors, codex_invalid_response: 'The model request did not complete. Saved answers remain available; retry explicitly.',
  }
  const pending = !busy && !saving && api.pendingOperation()
  const missing = pending && (error === 'operation_unknown' || error === 'operation_expired')
  const shownError = pending && !missing && !['launch_required', 'operation_wait_timeout', 'code_check_account_mismatch', 'account_changed'].includes(error) ? 'operation_unresolved' : error
  const errorView = shownError === 'cancelled' ? <p role="status">{t('Operation cancelled.')}</p> : shownError && <div className="error-banner" role="alert"><p>{t(messages[shownError] ?? 'The action failed. Saved answers remain available. Reconnect or retry the action.')}</p>{shownError !== 'state_busy' && <details><summary>{t('Error details')}</summary><code>{error || shownError}</code></details>}<div className="actions">
    {conflict ? <><button onClick={() => void copyAnswers()}>{t('Copy answers')}</button><button onClick={() => void loadSaved()}>{t('Load saved answers')}</button></> : <button disabled={!!busy} onClick={() => void (ready ? recover() : initialize())}>{t(pending ? 'Check previous action' : ready ? 'Recover operation' : 'Reconnect')}</button>}
    {missing && ready && <button onClick={() => acknowledgeMissing(pending)}>{t('Stop checking')}</button>}
  </div></div>
  const question = session?.questions[active]
  const unanswered = session?.questions.flatMap((q, i) => answers[q.id]?.trim() ? [] : [i + 1]) ?? []
  const assessed = session?.questions.flatMap(q => q.score == null ? [] : [q.score]) ?? []
  const verifiedResult = session?.verification?.result
  const mean = verifiedResult ? verifiedResult.adjusted : assessed.length ? assessed.reduce((sum, score) => sum + score, 0) / assessed.length : null
  const gradeHint = conflict ? t('This check changed in another window. Copy the current answers before loading the saved version.')
    : busy ? t('Wait for the current operation to finish.')
    : unanswered.length ? t('Answer the remaining questions before grading.') + ' ' + t('Unanswered') + ': ' + unanswered.join(', ') : ''
  function navigateQuestion(index: number) {
    setActive(index)
    requestAnimationFrame(() => document.getElementById('active-question')?.focus())
  }
  const quizLines = useMemo(() => session?.sourcePreview?.sourceText.split('\n') ?? [], [session?.sourcePreview?.sourceText])
  const stateText = saving ? 'Saving locally…' : dirty ? 'Unsaved changes' : 'Saved locally'
  const busyLabel: Message = busy === 'review' || busy === 'review.start' ? 'Reviewing staged code…' : busy === 'hotfix' || busy === 'hotfix.start' ? 'Preparing report…' : busy === 'quiz.generate' ? 'Generating questions…' : busy === 'quiz.grade' ? 'Grading saved answers…' : busy === 'quiz.sync' ? 'Synchronizing result…' : busy === 'connect' || busy === 'recover' ? 'Reconnecting to the operation…' : 'Working…'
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
  function jump(id: string) { const section = document.getElementById(id); if(section){ if (section instanceof HTMLDetailsElement) section.open = true; section.focus({ preventScroll:true });section.scrollIntoView({block:'start'})} }
  return <div className="agent-app">{dialog}{busy === 'review.start' && !reviewRun && <ReviewWait startedAt={reviewStartedAt} t={t} />}
    <button className="skip-agent" onClick={() => jump(ready ? 'agent-workspace' : 'agent-startup')}>{t('Skip to workspace')}</button><header className="app-header"><a className="brand" href="#" onClick={e => { e.preventDefault(); if (!busy) void select(null) }} aria-label="Sensei++"><span className="brand-symbol" aria-hidden="true" /><strong>Sensei<span>++</span></strong></a><span className="header-product">{t('Local agent')}</span><div className="header-controls">
      <label className="sr-only" htmlFor="locale">{t('Language')}</label><select id="locale" value={locale} onChange={e => setLocale(e.target.value as 'en' | 'ru')}><option value="en">EN</option><option value="ru">RU</option></select>
      <button className="icon-button" aria-label={t('Appearance')} title={t(dark ? 'Light' : 'Dark')} onClick={() => setDark(!dark)}>{dark ? <Sun /> : <Moon />}</button>
      {!neutral && <button className="icon-button" disabled={observing} aria-label={t(settings ? 'Close settings' : 'Settings')} aria-expanded={settings} onClick={() => setSettings(!settings)}><Settings2 /></button>}
    </div></header>
    {!ready ? <main className="startup" id="agent-startup" tabIndex={-1}><h1>{t('Code checks')}</h1>{busy && <Loading label={t('Loading local session…')} />}{errorView}<p>{t('Start the agent from a Git repository.')}</p><code>sensei-agent ui</code></main> : <>
      <div className="repo-bar"><FolderGit2 size={20} /><span className="repo-path">{root}</span><span className="account">{profile.signedIn ? `${profile.displayName ?? ''} · ${t(mode === 'Work' ? 'Work account' : 'Personal account')}` : t('Not signed in')}</span></div>
      <Dialog.Root open={settings || neutral} onOpenChange={open => { if (!neutral) setSettings(open) }}>
        <Dialog.Portal>
          <Dialog.Backdrop className="settings-shade" />
          <Dialog.Popup className="settings-drawer">
            <div className="section-toolbar"><Dialog.Title>{t('Settings')}</Dialog.Title>
              {!neutral && <Dialog.Close aria-label={t('Close settings')}><X size={18} /></Dialog.Close>}
            </div>
            <section className="settings-panel" aria-label={t('Settings')}>
        <div><h2>{profile.signedIn ? t(mode === 'Work' ? 'Work connection' : 'Personal connection') : t('Sign in')}</h2>{profile.signedIn ? <><p>{profile.issuer}</p><button disabled={!!busy || dirty} onClick={() => void perform('auth.logout')}><LogOut size={17} />{t('Sign out')}</button></> : <form onSubmit={e => { e.preventDefault(); void perform('auth.login', { server, allowInsecureLoopback: allowHttp }) }}><label htmlFor="server">{t('Sensei++ server')}</label><input id="server" type="url" required value={server} onChange={e => setServer(e.target.value)} /><label className="check-label"><input type="checkbox" checked={allowHttp} onChange={e => setAllowHttp(e.target.checked)} />{t('Allow HTTP for a local server')}</label><button className="primary" disabled={!!busy}><LogIn size={17} />{t('Sign in')}</button></form>}</div>
        {profile.signedIn && <div><h2>{t('Model connection')}</h2>{mode === 'Work' ? <div className="work-model-settings">
          <label htmlFor="work-model-provider">{t('Model provider')}</label>
          <ContextHelp label={t('About the Work model')}>{t('Work checks use a model provider allowed by your company. Access and recipient are checked before sending code.')} {t('Staged code, selected context and answers go through Codex CLI to your Codex account. The CLI runs on this device; the model does not.')}</ContextHelp>
          <select id="work-model-provider" value={provider} disabled={!!busy} onChange={e => { setCliCheck(c => c + 1); void perform('model.preference', { provider: e.target.value }) }}>
            <option value="gateway">{t('Company gateway')}</option><option value="codex_cli">{t('Codex CLI')}</option>
          </select>
          {provider === 'codex_cli' && cliRevision !== undefined && <div className="actions">
            <button disabled={!!busy || cliError === undefined} onClick={() => setCliCheck(c => c + 1)}>{t('Check CLI sign-in')}</button>
            <button disabled={!!busy || cliError !== null || !selection} onClick={() => void perform('model.test', { root, selection })}>{t('Send test prompt')}</button>
            <ContextHelp label={t('About the test prompt')}>{t('The test uses a sample prompt, not your code, and may use Codex quota.')}</ContextHelp>
          </div>}
        </div> : <><ContextHelp label={t('About the local Codex connection')}>{t('Codex CLI uses its existing login and settings.')}</ContextHelp><p>{t('Testing sends a request to the model.')}</p><button disabled={!!busy} onClick={() => void perform('quiz.test')}>{t('Test Codex CLI')}</button></>}</div>}
            </section>
            {errorView}
            {busy && <Loading label={t(busyLabel)} modal={['quiz.generate', 'quiz.grade', 'quiz.retake'].includes(busy)}>{api.pendingOperation() && <button onClick={() => void api.cancel().catch(failure)}><X size={16} />{t('Cancel operation')}</button>}</Loading>}
          </Dialog.Popup>
        </Dialog.Portal>
      </Dialog.Root>
      {!neutral && <div className="app-body"><aside inert={observing} className="history-panel" aria-label={t('Session history')}><div className="history-heading"><History size={18} /><h2>{t('Session history')}</h2></div><button className="new-check" disabled={!!busy || conflict} onClick={() => void select(null)}><FileCode2 size={18} />{t('New check')}</button>
        {!sessions.length && (mode !== 'Work' || !reviewRuns.length && !hotfixes.length) && <p className="empty-history">{t('No saved checks.')}</p>}
        <nav>{mode === 'Work' && <>{reviewRuns.map(r => <button key={r.id} className={`session-item ${reviewRun?.id === r.id ? 'selected' : ''}`} disabled={!!busy} onClick={() => void openReview(r, 'review')}><strong>{t('Technical review')}</strong><span>{r.binding.repository.name} · {new Date(r.createdAt).toLocaleDateString(locale)}</span></button>)}{hotfixes.map(d => <button key={d.id} className={`session-item ${hotfix?.id === d.id ? 'selected' : ''}`} disabled={!!busy} onClick={() => void openReview(d, 'hotfix')}><strong>{t('HOTFIX / unchecked')}</strong><span>{d.presentation.title || new Date(d.createdAt).toLocaleDateString(locale)}</span></button>)}</>}{sessions.map(item => <button key={item.id} className={`session-item ${session?.id === item.id ? 'selected' : ''}`} aria-current={session?.id === item.id ? 'page' : undefined} disabled={!!busy || conflict} onClick={() => void select(item)}><strong>{item.title}</strong><span>{new Date(item.createdAt).toLocaleDateString(locale === 'ru' ? 'ru-RU' : 'en-US')} · {t(item.receipt ? 'Synced' : item.completedAt ? mode === 'Work' ? 'Saved locally' : 'Not synced' : 'In progress')}</span></button>)}</nav>
      </aside><main id="agent-workspace" tabIndex={-1} className="workspace-main"><div className="page-heading"><h1>{session?.title ?? t('Code checks')}</h1>{session && !session.verification && (saving ? <Loading label={t(stateText)} /> : <SaveIndicator icon={<Save size={16} />} text={t(stateText)} />)}</div>
        <nav className="stage-rail" aria-label={t('Review workflow')}><ol>{steps.map((step,index)=><li key={step.target}><button type="button" aria-current={activeStep === step.target ? 'step' : undefined} disabled={!step.available} onClick={()=>jump(step.target)}><span className="stage-number" aria-hidden="true">{index+1}</span>{t(step.label)}</button></li>)}</ol></nav>
        {!settings && errorView}{notice && <p className="notice" role="status">{t(notice as Message)}</p>}
        {!settings && busy && !['review.start', 'review', 'report', 'quiz.preview'].includes(busy) && <Loading label={t(busyLabel)} modal={['quiz.generate', 'quiz.grade', 'quiz.retake'].includes(busy)}>{(api.pendingOperation() || ['quiz.generate', 'quiz.grade', 'quiz.retake', 'quiz.sync', 'quiz.test', 'auth.login'].includes(busy)) && <button onClick={() => void api.cancel().catch(failure)}><X size={16} />{t('Cancel operation')}</button>}</Loading>}
        {busy === 'quiz.preview' && <section className="stage-panel" id="agent-source" tabIndex={-1} aria-busy="true"><Loading label={t('Preview staged code')} shape="workspace" /></section>}
        {busy !== 'quiz.preview' && !session && !preview && !reviewRun && !hotfix && <section className="new-session" id="agent-source" tabIndex={-1}><div className="source-emblem"><FileCode2 size={40} /></div><h2>{t('Staged changes')}</h2><button className="primary" disabled={!!busy || mode === 'Work' && !profile.signedIn} onClick={() => void perform('quiz.preview', { root })}><Play size={18} />{t('Preview staged code')}</button>{!profile.signedIn && <button onClick={() => setSettings(true)}><LogIn size={18} />{t('Sign in')}</button>}</section>}
        {busy !== 'quiz.preview' && preview && !session && <section className="stage-panel" id="agent-source" tabIndex={-1}>
          <div className="section-toolbar"><h2>{t('Source preview')}</h2><span>{t('Files')}: {preview.files.length}</span></div>
          <ReviewFiles preview={preview} t={t} busy={!!busy} qualify={qualify} failure={failure} change={review => void perform('quiz.preview', { root, review })} />
          <div className="processing-note"><div className="recipient-summary"><h3>{t('Source processing')}</h3>{mode === 'Work' ? <>
          <label htmlFor="work-repository">{t('Project and repository')}</label>
          <select id="work-repository" value={target ? target.repository.projectId + ':' + target.repository.repositoryId : ''} disabled={!!busy} onChange={e => setTarget(preview.workTargets?.find(x => x.repository.projectId + ':' + x.repository.repositoryId === e.target.value) ?? null)}><option value="">{t('Select a repository')}</option>{preview.workTargets?.map(x => <option key={x.repository.projectId + ':' + x.repository.repositoryId} value={x.repository.projectId + ':' + x.repository.repositoryId}>{x.repository.projectName} / {x.repository.name}{x.matchedRemotes?.length ? ' — ' + x.matchedRemotes.join(', ') : ''}</option>)}</select>
          {target && <div className="recipient-details"><strong>{selectedModel?.model || t(provider === 'codex_cli' ? 'Codex CLI' : 'Company gateway')}</strong>
            {selectedModel?.enabled && <span>{provider === 'codex_cli' ? t('Codex via your signed-in account') : selectedModel.endpoint}</span>}
            <button type="button" className="icon-button" title={t('Model connection')} aria-label={t('Model connection')} onClick={() => setSettings(true)}><Settings2 size={16} /></button></div>}</> : <ContextHelp label={t('About the local Codex connection')}>{t('The preview is sent through Codex CLI to the configured model when questions are generated.')}</ContextHelp>}</div>
          {mode === 'Work' && target && <ExternalContextPicker key={contextKey} root={root} target={target} blocked={!!busy} task={activeContext} onChange={task => setSelectedContext({ key: contextKey, task })} activity={value => setBusy(value ? 'context' : '')} t={t} />}
          </div>
          {generationBlock && <p id="generation-block-reason" className="generation-block" role="status">{t(generationBlock)}</p>}
          <div className="actions">
          <button className="primary" disabled={generationBlock !== null} aria-describedby={generationBlock ? 'generation-block-reason' : undefined} onClick={() => void perform(mode === 'Work' ? 'review.start' : 'quiz.generate', { root, fingerprint: preview.fingerprint, review: preview.review, ...(mode === 'Work' ? { selection } : {}) })}>{t(mode === 'Work' ? 'Run code review' : 'Generate questions')}<ChevronRight size={18} /></button>
          {mode === 'Work' && <button disabled={!!busy || !profile.signedIn || !target || tooLarge(activeContext)} onClick={() => void perform('hotfix.start', { root, fingerprint: preview.fingerprint, review: preview.review, selection: target && { projectId: target.repository.projectId, repositoryId: target.repository.repositoryId, recipientRevision: target.model.recipientRevision } })}>{t('Prepare unchecked HOTFIX')}</button>}{!profile.signedIn && <button onClick={() => setSettings(true)}>{t('Sign in')}</button>}
          <button disabled={!!busy} onClick={() => void perform('quiz.preview', { root })}><RefreshCw size={16} />{t('Preview staged code')}</button></div></section>}
        {reviewRun && mode === 'Work' && <><details id="agent-review" tabIndex={-1} open={!session}><summary hidden={!session}>{t('Technical review')}</summary><CodeReviewPanel ask={ask} key={reviewRun.id} run={reviewRun} t={t} changed={setReviewRun} questionnaire={next => { apply(next, true); setPreview(null); void refresh() }} activity={value => setBusy(value ? 'review' : '')} dirty={markReviewDirty} blocked={!!busy && busy !== 'review'} starting={busy === 'review.start' ? reviewStartedAt : undefined} hasQuestionnaire={!!session} /></details></>}
        {hotfix && mode === 'Work' && <div id="agent-report" tabIndex={-1}><HotfixPanel key={hotfix.id} draft={hotfix} profile={profile} t={t} changed={setHotfix} activity={value => setBusy(value ? 'hotfix' : '')} dirty={markHotfixDirty} /></div>}
        {session?.verification && !session.completedAt && <VerifiedQuestionnaire key={session.id + '-' + session.verification.round}
          quiz={session} activity={setObserving} t={t} lines={quizLines} busy={!!busy} update={next => apply(next, true)}
          grade={() => void perform('quiz.grade', { id: session.id })} />}
        {session && question && <>
          {verifiedResult && <VerificationSummary result={verifiedResult} t={t} />}
          {session.work && <p className="work-context">{session.work.repository.projectName} / {session.work.repository.name} · {session.work.model.model} · {session.work.model.endpoint}</p>}
          <div id="agent-quiz" tabIndex={-1}>
            <div className="quiz-tally"><strong>{t('Answered')} · {session.questions.length-unanswered.length} / {session.questions.length}</strong>
              {unanswered.length>0 && <button type="button" disabled={!!busy} onClick={()=>navigateQuestion(unanswered[0]-1)}>{t('First unanswered')} · {unanswered[0]}</button>}
            </div>
            <QuizProgress count={session.questions.length} current={active} label={t('Choose a question')} answered={session.questions.map(q => !!answers[q.id]?.trim())} onSelect={navigateQuestion} /></div>
          <QuizWorkspace context={<SourceBlock key={question.id} lines={quizLines} reference={question.codeReference} t={t} />}>
            <div className="question-heading">{question.followsUpQuestionId && <p>{t(verifiedResult ? verifiedResult.observations[active]?.kind === 'Clarification' ? 'Clarification' : 'Fresh case' : 'Fresh case after answer help')}</p>}<span>{t('Question')} {active + 1} / {session.questions.length}</span><h2 id="active-question" tabIndex={-1} key={question.id}>{question.prompt}</h2></div>
            <AnswerField id="quiz-answer" label={t('Your answer')} value={answers[question.id] ?? ''} onChange={text => edit(question.id, text)} disabled={!!session.completedAt || !!question.feedback || !!busy} />
            <div className="question-nav">
              <button disabled={!active} onClick={() => navigateQuestion(active - 1)}><ChevronLeft size={16} />{t('Previous question')}</button>
              <button disabled={active + 1 >= session.questions.length} onClick={() => navigateQuestion(active + 1)}>{t('Next question')}<ChevronRight size={16} /></button>
            </div>
            {question.feedback && <FeedbackPanel><div className="section-toolbar"><h3>{t('AI feedback')}</h3><strong>{question.score === null ? t('Unassessed') : `${Math.round(question.score * 100)}%`}</strong></div><p className="feedback-text">{question.feedback}</p>{question.rubric && <details><summary>{t('Expected reasoning')}</summary><p className="feedback-text">{question.rubric}</p></details>}</FeedbackPanel>}
          </QuizWorkspace>
          {!session.completedAt ? <footer className="quiz-footer">
            {!!unanswered.length && <span id="quiz-unanswered">{t('Unanswered')}: {unanswered.join(', ')}</span>}
            <div className="actions">
              <button disabled={!!busy || conflict || !dirty || saving} onClick={() => void perform('save')}><Save size={17} />{t('Save answers')}</button>
              <Tooltip.Root disabled={!gradeHint}>
                <Tooltip.Trigger render={<span className="grade-trigger" tabIndex={gradeHint ? 0 : undefined} aria-label={gradeHint || undefined} />} delay={160}>
                  <button className="primary" disabled={!!gradeHint} aria-describedby={unanswered.length ? 'quiz-unanswered' : undefined} onClick={() => void perform('quiz.grade', { id: session.id })}>{t('Get AI feedback')}<ChevronRight size={18} /></button>
                </Tooltip.Trigger>
                <Tooltip.Portal><Tooltip.Positioner side="top" sideOffset={6} className="context-help-position"><Tooltip.Popup role="tooltip" className="context-help-popup">{gradeHint}</Tooltip.Popup></Tooltip.Positioner></Tooltip.Portal>
              </Tooltip.Root>
            </div>
          </footer> : <footer className="quiz-footer">
            {mode === 'Personal' && <span>{t(session.receipt ? 'Synced' : 'Not synced')}</span>}
            {!verifiedResult && mean !== null && <strong>{t('Score')}: {Math.floor(mean * 100)}%</strong>}
            <div className="actions">
              {resultUrl && <a className="button-link" href={resultUrl} target="_blank" rel="noreferrer">{t('Open result on Sensei++')}</a>}
              {(mean !== null && mean < .75 || verifiedResult?.observations.some(x => x.ai || x.switch || x.pastes || x.interrupted)) && <button disabled={!!busy} onClick={() => void perform('quiz.retake', { id: session.id })}><RefreshCw size={17} />{t(verifiedResult ? 'Retake with new questions' : 'Retake questionnaire')}</button>}
            </div>
          </footer>}
          {session.completedAt && <div id="agent-report" tabIndex={-1}><ReportPanel key={session.id} recovery={reportRecovery} session={session} profile={profile} qualify={qualify} t={t} dirty={markReportDirty} activity={value => setBusy(value ? 'report' : '')} changed={async () => { await refresh(); apply(await api.query<Quiz>(qualify('quiz.get'), { id: session.id }), false) }} /></div>}
        </>}
      </main></div>}
    </>}
  </div>
}
createRoot(document.getElementById('root')!).render(<ToastProvider><App /></ToastProvider>)
