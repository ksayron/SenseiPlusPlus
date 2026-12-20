import * as api from './api'
import type { ExternalContextSnapshot, ExternalContextSource } from './api'

export interface TaskSelection {
  sources: ExternalContextSource[]
  snapshot?: ExternalContextSnapshot
  note: string
}

export function tooLarge({ sources, note }: TaskSelection) {
  return sources.length > 20 || sources.some(s => s.text.length > 24000) ||
    sources.reduce((sum, s) => sum + s.text.length, note.trim().length) > 120000
}

// Selection is local. The explicit review/HOTFIX action captures exactly the
// resolved versions; a stale hash must fail rather than silently changing input.
export async function captureTask(task: TaskSelection, root: string, selection: unknown) {
  if (task.snapshot) return task.snapshot.id
  if (!task.sources.length) return undefined
  if (tooLarge(task)) throw new api.AgentError('external_context_too_large')
  const sources = task.sources.map(({ reference, hash }) => ({ reference, expectedHash: hash }))
  const snapshot = await api.run<ExternalContextSnapshot>('work.context.capture', { root, selection, capture: { sources } })
  if (!snapshot?.id) throw new api.AgentError('external_context_unavailable')
  return snapshot.id
}
