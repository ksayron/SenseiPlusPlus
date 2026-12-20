import { useEffect, useRef, useState } from 'react'
import { useBlocker } from 'react-router-dom'
import { ApiError, getOwnerId } from '../api'
import { recoverDraft, sameAnswer, storeDraft, type PendingCommand } from './practiceDraft'
import { scenarioRequest, versionHeaders, type ScenarioAnswer, type ScenarioRun } from './scenarios'

type Failure = 'stale' | 'conflict' | 'uncertain' | 'experiments' | 'rejected' | 'unavailable' | 'tests' | 'staleTests' | ''

export function usePracticeCommands(initial: ScenarioRun, onAdvance: () => void) {
  const [owner] = useState(getOwnerId)
  const [recovery] = useState(() => recoverDraft(owner, initial))
  const [run, setRun] = useState(initial), snapshot = useRef(initial)
  const [answer, setAnswer] = useState(recovery?.answer ?? initial.current.state.answer)
  const draft = useRef(answer), pending = useRef<PendingCommand | undefined>(recovery?.pending)
  const [failure, fail] = useState<Failure>(recovery?.conflict ? 'conflict' : recovery?.pending ? 'uncertain' : '')
  const [busy, setBusy] = useState(false), [saving, setSaving] = useState(false)
  const [online, setOnline] = useState(navigator.onLine), [protectedLocally, setProtected] = useState(true)
  const running = useRef(false), savingNow = useRef<Promise<void> | null>(null), alive = useRef(true)
  const currentOwner = () => alive.current && owner === getOwnerId()
  const dirty = !sameAnswer(answer, run.current.state.answer)
  const blocked = failure === 'stale' || failure === 'uncertain' || failure === 'conflict'
  const locked = run.completed || blocked || run.current.phase === 'transfer' && (run.current.state.submitted || !!run.current.state.answer.jobId)
  const guard = useBlocker(!protectedLocally && (dirty || blocked || saving || busy))
  useEffect(() => {
    if (recovery?.conflict) return
    persist()
  }, [recovery])
  useEffect(() => {
    const update = () => setOnline(navigator.onLine)
    alive.current = true
    window.addEventListener('online', update)
    window.addEventListener('offline', update)
    return () => {
      alive.current = false
      window.removeEventListener('online', update)
      window.removeEventListener('offline', update)
    }
  }, [])
  useEffect(() => {
    if (guard.state === 'blocked' && (protectedLocally || (!dirty && !blocked && !saving && !busy))) guard.proceed()
  }, [guard, protectedLocally, dirty, blocked, saving, busy])
  useEffect(() => {
    if (protectedLocally) return
    const warn = (event: BeforeUnloadEvent) => { if (dirty || blocked || saving || busy) event.preventDefault() }
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [protectedLocally, dirty, blocked, saving, busy])

  function persist() {
    if (currentOwner()) setProtected(storeDraft(owner, snapshot.current, draft.current, pending.current))
  }
  function edit(next: ScenarioAnswer) {
    if (locked || running.current || !currentOwner()) return
    draft.current = next
    setAnswer(next)
    if (failure !== 'unavailable') fail('')
    persist()
  }
  function accept(next: ScenarioRun, replace = false) {
    if (!currentOwner() || next.id !== initial.id || next.version < snapshot.current.version) return
    snapshot.current = next
    setRun(next)
    if (replace) {
      draft.current = next.current.state.answer
      setAnswer(draft.current)
    }
    persist()
  }
  function reject(error: unknown) {
    if (!currentOwner()) return
    if (error instanceof ApiError && error.status < 500 && error.status !== 408) {
      pending.current = undefined
      if (error.status === 412) { fail('stale'); return }
      persist()
      fail(error.code === 'experiments_required' ? 'experiments'
        : error.code === 'code_test_source_changed' ? 'staleTests' : 'rejected')
    } else fail('uncertain')
  }
  // A transport failure does not tell us whether the server already committed the command.
  // Its receipt covers BOTH the original If-Match version and the complete operation body.
  async function send(op: PendingCommand): Promise<void> {
    if (!currentOwner()) return
    pending.current = op
    persist()
    const next = await scenarioRequest<ScenarioRun>(`/runs/${initial.id}/commands`, {
      method: 'POST', headers: versionHeaders(op.version), body: op.body,
    })
    if (!currentOwner()) return
    pending.current = undefined
    accept(next, op.action === 'next')
    if (op.action === 'next') onAdvance()
    if (op.action === 'submit' && next.current.kind === 'lab' && next.current.state.submitted && !next.completed)
      await command('next')
  }
  const command = (action: string, extra: Record<string, unknown> = {}) => send({
    action, version: snapshot.current.version,
    body: JSON.stringify({ operationId: crypto.randomUUID(), action, ...extra }),
  })
  async function save() {
    if (savingNow.current) await savingNow.current
    if (!currentOwner() || pending.current || sameAnswer(draft.current, snapshot.current.current.state.answer)) return
    setSaving(true)
    const saved = snapshot.current.current.state.answer
    // A test result belongs to the exact source that was compiled, not the editor tab.
    const jobId = draft.current.source === saved.source ? saved.jobId : null
    savingNow.current = command('save', { answer: { ...draft.current, jobId } })
    try { await savingNow.current }
    finally { savingNow.current = null; if (currentOwner()) setSaving(false) }
  }
  useEffect(() => {
    if (!dirty || !online || locked || busy || saving || failure === 'rejected') return
    const timer = setTimeout(() => { void save().catch(reject) }, 650)
    return () => clearTimeout(timer)
  }, [answer, dirty, online, locked, busy, saving, failure])

  async function perform(action: string, extra: Record<string, unknown> = {}, test?: (run: ScenarioRun) => Promise<void>) {
    if (running.current || !currentOwner() || !online) return
    if (action !== 'retry' && blocked) return
    running.current = true
    setBusy(true)
    fail('')
    try {
      if (action === 'retry') {
        if (pending.current) await send(pending.current)
        return
      }
      await save()
      if (!currentOwner() || pending.current) return
      if (test) {
        try { await test(snapshot.current) }
        catch (e) {
          if (currentOwner()) fail(e instanceof ApiError && e.status === 412 ? 'stale'
            : e instanceof ApiError && e.code === 'runner_unavailable' ? 'unavailable' : 'tests')
        }
      } else await command(action, extra)
    } catch (e) { reject(e) }
    finally { running.current = false; if (currentOwner()) setBusy(false) }
  }
  function resolveConflict(useLocal: boolean) {
    if (failure !== 'conflict' || !currentOwner()) return
    pending.current = undefined
    if (!useLocal) {
      draft.current = run.current.state.answer
      setAnswer(draft.current)
    }
    persist()
    fail('')
  }
  return { run, answer, dirty, failure, busy, saving, online, locked, blocked, guard, edit, perform, accept, fail, resolveConflict }
}
