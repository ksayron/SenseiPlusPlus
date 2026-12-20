export interface ExternalResourceRef { provider: string; instanceId: string; containerId: string; kind: string; resourceId: string }
export interface ExternalContextSource { reference: ExternalResourceRef; url: string; title: string; author: string; revision: string; fetchedAt: string; text: string; hash: string; limitations: string[] }
export interface ExternalContextSnapshot { id: string; ownerId: string; organizationId: string; projectId: string; repositoryId: string; approvedAt: string; sources: ExternalContextSource[] }
export interface ExternalContextProvider { provider: string; instanceId: string; instance: string; kinds: string[] }
export interface Profile { signedIn: boolean; issuer?: string; ownerId?: string; displayName?: string; organizationId?: string; work?: boolean; preferredWorkModel?: 'gateway' | 'codex_cli' | null }
export interface WorkTarget { repository: { organizationId: string; projectId: string; projectName: string; repositoryId: string; name: string; remote: string }; model: { endpoint: string; model: string; recipientRevision: number; enabled: boolean }; cliModel?: WorkTarget['model'] | null; rulesRevision: number; matchedRemotes?: string[] | null }
export interface AgentState { activeAccount?: 'Work' | 'Personal' | null; profile: Profile; workSupported?: boolean; workProfile?: Profile }
export interface ReviewOptions { stageRevision: string; selectedFiles?: string[] | null; approvedOccurrences?: string[] | null }
export interface ReviewOccurrence { id: string; line: number; kind: string; approved: boolean }
export interface ReviewFile { path: string; included: boolean; reason: string | null; occurrences: ReviewOccurrence[] }
export interface Preview { entries?: ReviewFile[]; review?: ReviewOptions; complete?: boolean; payloadDigest?: string; root: string; fingerprint: string; files: string[]; sourceText: string; workTargets?: WorkTarget[] | null; workRemotes?: { name: string; identities: string[]; hasUnsupportedAddress: boolean }[] | null }
export interface Question { followsUpQuestionId?: string | null; assistanceUsed?: boolean | null; answerAware?: boolean | null; id: string; conceptId: string; prompt: string; codeReference: string; answer: string; rubric: string | null; score: number | null; feedback: string | null }
export interface Quiz { verification?: { attempt: number; round: number; locked: boolean; exceptions: string[]; deductions: boolean; result: import('@sensei/quiz-ui').VerificationResult | null } | null; pendingAssisted?: boolean; reviewRunId?: string | null; work?: { repository: WorkTarget['repository']; model: WorkTarget['model'] } | null; id: string; title: string; fingerprint: string; model: string; sourcePreview: Preview | null; questions: Question[]; assisted: boolean; revision: number; createdAt: string; completedAt: string | null; receipt: { id: string; digest: string; path: string } | null }
export interface Resolution { findingId: string; state: string; explanation: string }
export interface ReviewFinding { id: string; path: string; sourceLine: number; severity: string; kind: string; confidence: string; message: string; reason: string; suggestedAction: string; limitations: string[]; patch?: { title: string; edits: { path: string; sourceLine: number; before: string; after: string }[] } | null }
export interface ReviewRun { stage?: string | null; progress?: number; id: string; root: string; source: Preview; binding: { contextNote?: string | null; externalContext?: ExternalContextSnapshot | null; repository: WorkTarget['repository']; model: WorkTarget['model']; rules: { requests: { id: string; path: string; reason: string; state: string; unavailableReason: string | null }[]; limitations: string[] } }; state: string; revision: number; createdAt: string; completedAt: string | null; error: string | null; findings: ReviewFinding[] | null; resolutions: Resolution[] | null; limitations: string[] | null; quizId: string | null; frozen: boolean }
export interface HotfixDraft { delivery?: { state: string; confirmedAt: string | null; error: string | null } | null; id: string; root: string; source: Preview; binding?: { repository: WorkTarget['repository'] }; presentation: { title: string; summary: string }; revision: number; createdAt: string; attempted: boolean; receipt: { path: string } | null }
export interface Operation { id: string; method: string; state: 'running' | 'completed' | 'failed' | 'cancelled'; result: unknown; error: string | null }
export class AgentError extends Error { constructor(public code: string, public status?: number) { super(code) } }
const tokenKey = 'sensei-agent:session', pendingKey = 'sensei-agent:operation'
let token = sessionStorage.getItem(tokenKey) ?? ''

async function request<T>(path: string, body?: unknown, timeout = 30_000): Promise<T> {
  let response: Response
  try { response = await fetch('/api/v1/' + path, { signal: AbortSignal.timeout(timeout), method: body === undefined ? 'GET' : 'POST', credentials: 'omit', headers: { 'Content-Type': 'application/json', 'X-Sensei-Session': token }, body: body === undefined ? undefined : JSON.stringify(body) }) }
  catch { throw new AgentError('host_unavailable') }
  if (!response.ok) {
    const error = await response.json().catch(() => null) as { error?: string } | null
    const fallback = response.status === 401 ? 'launch_required'
      : path.startsWith('operations/') && response.status === 403 ? 'code_check_account_mismatch'
      : path.startsWith('operations/') && response.status === 404 ? 'operation_unknown'
      : path.startsWith('operations/') && response.status === 410 ? 'operation_expired' : 'request_failed'
    throw new AgentError(error?.error ?? fallback, response.status)
  }
  try { return await response.json() as T }
  catch { throw new AgentError('host_unavailable') }
}
export async function connect() {
  const code = new URLSearchParams(location.hash.slice(1)).get('launch')
  // Remove the launch capability before any rendering or outbound navigation.
  if (code) {
    history.replaceState(null, '', location.pathname + location.search)
    const bootstrap = await request<{ token: string }>('bootstrap', { code })
    token = bootstrap.token; sessionStorage.setItem(tokenKey, token)
  }
  if (!token) throw new AgentError('launch_required')
  return request<{ root: string; state: AgentState }>('session')
}
export const query = <T>(method: string, params: object = {}) => request<T>('query', { method, params })
export function pendingOperation(): string | null { return sessionStorage.getItem(pendingKey) }
// The operation endpoint can report a generic exception while the saved review
// carries the precise, user-facing failure. Never suppress an unresolved receipt.
export function hasReviewFailure(previous: ReviewRun, saved: ReviewRun, error: unknown) {
  return !pendingOperation() && error instanceof AgentError &&
    saved.id === previous.id && saved.revision > previous.revision && !!saved.error &&
    (saved.state === 'Failed' || saved.state === 'Cancelled' || saved.state === 'Partial' || saved.stage === 'QuestionsFailed' || saved.stage === 'QuestionsCancelled') &&
    (saved.error === error.code || error.code === 'agent_operation_failed' || error.code === 'invalid_request')
}
export function forgetOperation(id: string) {
  if (pendingOperation() === id) {
    sessionStorage.removeItem(pendingKey)
    sessionStorage.removeItem(pendingKey + ':mode')
  }
}
export function pendingMode() {
  const mode = pendingOperation() && sessionStorage.getItem(pendingKey + ':mode')
  return mode === 'Personal' || mode === 'Work' ? mode : null
}

// One status check may outlive a model request, but never leaves the UI polling forever.
// A missing, truncated or mismatched reply is not evidence that the mutation failed.
export async function resume(id: string): Promise<Operation> {
  const deadline = Date.now() + 180_000
  let delay = 450
  while (Date.now() < deadline) {
    let op: Operation
    try { op = await request<Operation>('operations/' + encodeURIComponent(id), undefined, 12_000) }
    catch (e) {
      if (!(e instanceof AgentError) || e.code !== 'state_busy') throw e
      await new Promise(resolve => setTimeout(resolve, delay))
      delay = Math.min(delay + 150, 1800)
      continue // Retry only this status GET, never the mutation.
    }
    if (op?.id !== id || typeof op.method !== 'string' || pendingOperation() !== id)
      throw new AgentError('operation_unresolved')
    if (op.state === 'running') {
      await new Promise(resolve => setTimeout(resolve, delay))
      delay = Math.min(delay + 150, 1800)
      continue
    }
    if (!['completed', 'failed', 'cancelled'].includes(op.state) || !('result' in op) || !('error' in op))
      throw new AgentError('operation_unresolved')
    forgetOperation(id)
    if (op.state !== 'completed' || op.error) throw new AgentError(op.error ?? 'request_failed')
    return op
  }
  throw new AgentError('operation_wait_timeout')
}
export async function run<T>(method: string, params: object = {}): Promise<T> {
  if (pendingOperation()) throw new AgentError('operation_unresolved')
  const id = crypto.randomUUID()
  sessionStorage.setItem(pendingKey + ':mode', method.startsWith('work.') ? 'Work' : 'Personal')
  sessionStorage.setItem(pendingKey, id)
  try { await request<Operation>('operations', { id, method, params }) }
  catch (error) {
    // Only explicit pre-admission refusals are safe to forget. A lost response, 5xx,
    // or interrupted body must be recovered by GET, never by re-posting the command.
    if (error instanceof AgentError && [400, 401, 403, 413, 429].includes(error.status ?? 0)) {
      forgetOperation(id)
      throw error
    }
  }
  return (await resume(id)).result as T
}
export async function cancel() {
  const id = pendingOperation()
  if (id) await request('operations/' + id + '/cancel', {})
}
