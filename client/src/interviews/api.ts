import { request, securityToken } from '../api'

export type Mode = 'Text' | 'Voice' | 'Human'
export type Status = 'Active' | 'Paused' | 'ReviewPending' | 'ReviewFailed' | 'Completed' | 'Cancelled'
export interface Question { id: string; parentId: string | null; position: number; topic: string; prompt: string; answer: string; assisted: boolean; assessmentPending: boolean; rubric: string | null; explanation: string | null }
export interface Turn { id: string; questionId: string | null; speaker: 'Candidate' | 'Interviewer' | 'Assistant' | 'Help' | 'Observation'; text: string; createdAt: string }
export interface Feedback { questionId: string; score: number | null; summary: string; evidence: string; nextStep: string; followup: string | null; model: string }
export interface Interview { ownerIsInterviewer?: boolean; id: string; mode: Mode; targetKind: 'Role' | 'Topics' | 'Vacancy'; target: string; level: string; language: 'en' | 'ru'; planVersion: string; status: Status; createdAt: string; version: number; activeQuestionId: string | null; followupRound: boolean; failure: string | null; coverage: string; questions: Question[]; turns: Turn[]; feedback: Feedback[] }
export interface Summary { id: string; mode: Mode; target: string; language: string; status: Status; createdAt: string; version: number }
export interface Runtimes { languageModel: boolean; transcription: boolean; speech: boolean; profile: string; detail: string }
export interface Setup { mode: Mode; targetKind: 'Role' | 'Topics' | 'Vacancy'; target: string; level: string; language: 'en' | 'ru' }
const root = '/api/v1/interviews'
const guestRoot = '/api/v1/interview-guest'
const version = (n: number) => `"${btoa(`v1:${n}`).replace(/=/g, '').replace(/\+/g, '-').replace(/\//g, '_')}"`
const post = (body: unknown, v?: number, token?: string): RequestInit => ({ method: 'POST', body: JSON.stringify(body), headers: { ...(v ? { 'If-Match': version(v) } : {}), ...(token ? { 'X-Interview-Guest': token } : {}) } })
export const interviews = {
  access: () => request<{ canConduct: boolean }>(`${root}/access`, undefined, true),
  list: () => request<{ items: Summary[] }>(root, undefined, true),
  recommendations: (id: string) => request<{ items: { topic: string; title: string; url: string }[] }>(`${root}/${id}/recommendations`, undefined, true),
  health: () => request<Runtimes>(`${root}/runtimes`, undefined, true),
  create: (setup: Setup) => request<Interview>(root, post(setup), true),
  get: (id: string, token?: string) => request<Interview>(`${token ? guestRoot : root}/${id}`, { headers: token ? { 'X-Interview-Guest': token } : {} }, !token),
  command: (s: Interview, action: string, questionId?: string, text = '', token?: string, operationId = crypto.randomUUID()) => request<Interview>(`${token ? guestRoot : root}/${s.id}/${action}`, post({ operationId, questionId, text }, s.version, token), !token),
  invite: (s: Interview) => request<{ sessionId: string; invitation: string; expiresAt: string }>(`${root}/${s.id}/invite`, post({}, s.version), true),
  revoke: (s: Interview) => request<void>(`${root}/${s.id}/revoke`, post({}, s.version), true),
  remove: (s: Interview | Summary) => request<void>(`${root}/${s.id}`, { method: 'DELETE', headers: { 'If-Match': version(s.version) } }, true),
  join: (id: string, invitation: string) => request<{ sessionId: string; token: string; expiresAt: string }>(`${guestRoot}/join`, post({ sessionId: id, invitation })),
  async audio(s: Interview, questionId: string, wav: Blob, token?: string, operationId = crypto.randomUUID(), signal?: AbortSignal): Promise<Interview> {
    const response = await fetch(`/media/v1/interviews/${s.id}/audio`, { method: 'POST', credentials: 'include', cache: 'no-store', headers: {
      'Content-Type': 'audio/wav', 'X-CSRF-Token': await securityToken(), 'X-Interview-Question': questionId, 'X-Operation-Id': operationId,
      ...(token ? { 'X-Interview-Guest': token } : {}),
    }, body: wav, signal })
    if (!response.ok) throw new Error((await response.json().catch(() => ({})) as { detail?: string; title?: string }).detail ?? `Speech request failed (${response.status}). Retry or type your answer.`)
    return response.json() as Promise<Interview>
  },
  async speak(s: Interview, questionId: string, signal?: AbortSignal): Promise<Blob> {
    const response = await fetch(`${root}/${s.id}/speak`, { method: 'POST', credentials: 'include', headers: { 'Content-Type': 'application/json', 'X-CSRF-Token': await securityToken() }, body: JSON.stringify({ questionId }), signal })
    if (!response.ok) throw new Error('Speech synthesis is unavailable. You can read the question and retry.')
    return response.blob()
  },
}
