export interface ExternalResourceRef { provider: string; instanceId: string; containerId: string; kind: string; resourceId: string }
export interface ExternalContextSource { reference: ExternalResourceRef; url: string; title: string; author: string; revision: string; fetchedAt: string; text: string; hash: string; limitations: string[] }
export interface ExternalContextSnapshot { id: string; ownerId: string; organizationId: string; projectId: string; repositoryId: string; approvedAt: string; sources: ExternalContextSource[] }
export interface ExternalContextProvider { provider: string; instanceId: string; instance: string; kinds: string[] }
export interface Profile { signedIn: boolean; issuer?: string; ownerId?: string; displayName?: string; organizationId?: string; work?: boolean }
export interface WorkTarget { repository: { organizationId: string; projectId: string; projectName: string; repositoryId: string; name: string; remote: string }; model: { endpoint: string; model: string; recipientRevision: number; enabled: boolean }; rulesRevision: number; matchedRemotes?: string[] | null }
export interface AgentState { profile: Profile; workSupported?: boolean; workProfile?: Profile }
export interface ReviewOptions { stageRevision: string; selectedFiles?: string[] | null; approvedOccurrences?: string[] | null }
export interface ReviewOccurrence { id: string; line: number; kind: string; approved: boolean }
export interface ReviewFile { path: string; included: boolean; reason: string | null; occurrences: ReviewOccurrence[] }
export interface Preview { entries?: ReviewFile[]; review?: ReviewOptions; complete?: boolean; payloadDigest?: string; root: string; fingerprint: string; files: string[]; sourceText: string; workTargets?: WorkTarget[] | null; workRemotes?: { name: string; identities: string[]; hasUnsupportedAddress: boolean }[] | null }
export interface Question { followsUpQuestionId?: string | null; assistanceUsed?: boolean | null; answerAware?: boolean | null; id: string; conceptId: string; prompt: string; codeReference: string; answer: string; rubric: string | null; score: number | null; feedback: string | null }
export interface Quiz { pendingAssisted?: boolean; reviewRunId?: string | null; work?: { repository: WorkTarget['repository']; model: WorkTarget['model'] } | null; id: string; title: string; fingerprint: string; model: string; sourcePreview: Preview | null; questions: Question[]; assisted: boolean; revision: number; createdAt: string; completedAt: string | null; receipt: { id: string; digest: string; path: string } | null }
export interface Resolution { findingId: string; state: string; explanation: string }
export interface ReviewFinding { id: string; path: string; sourceLine: number; severity: string; kind: string; confidence: string; message: string; reason: string; suggestedAction: string; limitations: string[]; patch?: { title: string; edits: { path: string; sourceLine: number; before: string; after: string }[] } | null }
export interface ReviewRun { stage?: string | null; progress?: number; id: string; root: string; source: Preview; binding: { externalContext?: ExternalContextSnapshot | null; repository: WorkTarget['repository']; model: WorkTarget['model']; rules: { requests: { id: string; path: string; reason: string; state: string; unavailableReason: string | null }[]; limitations: string[] } }; state: string; revision: number; createdAt: string; completedAt: string | null; error: string | null; findings: ReviewFinding[] | null; resolutions: Resolution[] | null; limitations: string[] | null; quizId: string | null; frozen: boolean }
export interface HotfixDraft { delivery?: { state: string; confirmedAt: string | null; error: string | null } | null; id: string; root: string; source: Preview; binding?: { repository: WorkTarget['repository'] }; presentation: { title: string; summary: string }; revision: number; createdAt: string; attempted: boolean; receipt: { path: string } | null }
export interface Operation { id: string; method: string; state: 'running' | 'completed' | 'failed' | 'cancelled'; result: unknown; error: string | null }
export class AgentError extends Error { constructor(public code: string) { super(code) } }
const tokenKey = 'sensei-agent:session', pendingKey = 'sensei-agent:operation'
let token = sessionStorage.getItem(tokenKey) ?? ''

async function request<T>(path: string, body?: unknown): Promise<T> {
  let response: Response
  try { response = await fetch('/api/v1/' + path, { method: body === undefined ? 'GET' : 'POST', credentials: 'omit', headers: { 'Content-Type': 'application/json', 'X-Sensei-Session': token }, body: body === undefined ? undefined : JSON.stringify(body) }) }
  catch { throw new AgentError('host_unavailable') }
  if (!response.ok) {
    const error = await response.json().catch(() => null) as { error?: string } | null
    throw new AgentError(error?.error ?? (response.status === 401 ? 'launch_required' : response.status === 404 ? 'operation_unknown' : 'request_failed'))
  }
  return response.json() as Promise<T>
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
export function forgetOperation() { sessionStorage.removeItem(pendingKey) }
export async function resume<T>(id: string): Promise<T> {
  let operation = await request<Operation>('operations/' + id)
  while (operation.state === 'running') {
    await new Promise(resolve => setTimeout(resolve, 450))
    operation = await request<Operation>('operations/' + id)
  }
  if (pendingOperation() === id) forgetOperation()
  if (operation.error) throw new AgentError(operation.error)
  return operation.result as T
}
export async function run<T>(method: string, params: object = {}): Promise<T> {
  if (pendingOperation()) throw new AgentError('operation_unresolved')
  const id = crypto.randomUUID()
  sessionStorage.setItem(pendingKey, id)
  try { await request<Operation>('operations', { id, method, params }) }
  catch (error) {
    // A lost response may mean the operation was accepted. Inspect it before another mutation.
    if (!(error instanceof AgentError) || error.code !== 'host_unavailable') forgetOperation()
    throw error
  }
  return resume<T>(id)
}
export async function cancel() {
  const id = pendingOperation()
  if (id) await request('operations/' + id + '/cancel', {})
}
