import type { ScenarioAnswer, ScenarioRun } from './scenarios'

export type PendingCommand = { version: number; body: string; action: string }
type Recovery = {
  version: number
  definition: string
  step: string
  answer: ScenarioAnswer
  pending?: PendingCommand
  expires: number
}
const prefix = 'sensei:practice-draft:v1:'
const lifetime = 30 * 60_000
const keyFor = (owner: string, run: string) => prefix + JSON.stringify([owner, run])

export function sameAnswer(a: ScenarioAnswer, b: ScenarioAnswer) {
  // The API materializes optional .NET record properties omitted by source-only editors.
  // Compare semantic defaults; never erase a real change, even an empty source or reordered edge.
  return (a.choice ?? null) === (b.choice ?? null) && (a.source ?? null) === (b.source ?? null) &&
    (a.ackAfterWrite ?? false) === (b.ackAfterWrite ?? false) &&
    (a.deduplicate ?? false) === (b.deduplicate ?? false) && JSON.stringify(a.edges ?? null) === JSON.stringify(b.edges ?? null)
}

// Only unacknowledged input lives here, in this tab. Never cache a run, feedback, or profile.
// The caller must load the authorized server snapshot before inspecting any local draft.
export function recoverDraft(owner: string, run: ScenarioRun) {
  try {
    const key = keyFor(owner, run.id)
    const raw = sessionStorage.getItem(key)
    if (!raw) return
    const record: Recovery = JSON.parse(raw)
    if (run.completed || !record.answer || !(record.expires > Date.now()) ||
      record.definition !== run.definitionHash || record.step !== run.current.id ||
      run.current.phase === 'transfer' && (run.current.state.submitted || run.current.state.answer.jobId)) {
      sessionStorage.removeItem(key)
      return
    }
    if (record.version !== run.version) {
      if (sameAnswer(record.answer, run.current.state.answer)) {
        sessionStorage.removeItem(key)
        return
      }
      // Never overwrite a newer server answer, even if the user switched tabs during autosave.
      return { answer: record.answer, conflict: true }
    }
    return { answer: record.answer, pending: record.pending, conflict: false }
  } catch { return }
}

export function storeDraft(owner: string, run: ScenarioRun, answer: ScenarioAnswer, pending?: PendingCommand) {
  try {
    const key = keyFor(owner, run.id)
    if (!pending && sameAnswer(answer, run.current.state.answer)) sessionStorage.removeItem(key)
    else {
      const record: Recovery = {
        version: run.version, definition: run.definitionHash, step: run.current.id,
        answer, pending, expires: Date.now() + lifetime,
      }
      sessionStorage.setItem(key, JSON.stringify(record))
    }
    return true
  } catch { return false }
}

export function purgeDrafts(owner: string) {
  try {
    for (const key of Object.keys(sessionStorage)) {
      if (!key.startsWith(prefix)) continue
      try {
        const [account] = JSON.parse(key.slice(prefix.length))
        if (account !== owner || !(JSON.parse(sessionStorage.getItem(key)!).expires > Date.now())) sessionStorage.removeItem(key)
      } catch { sessionStorage.removeItem(key) }
    }
  } catch { /* Browser storage disabled. The navigation guard remains active. */ }
}
