import type { Target, Entry, Procedure } from './procedure'
import { request } from '../../client/src/api'
import type { AccessInput, Audit, Concept, Dashboard, Definition, Draft, DraftSummary, Pack, Relation, StaffSession, Usage, User, Validation } from './contracts'
const base = '/api/v1/admin'
const get = <T>(path: string) => request<T>(base + path, undefined, true)
const send = <T>(path: string, method: string, body?: unknown, token?: string) => request<T>(base + path, {
  method, ...(body === undefined ? {} : { body: JSON.stringify(body) }), ...(token ? { headers: { 'If-Match': `"${token}"` } } : {}),
}, true)
async function all<T>(path: string): Promise<T[]> {
  const items: T[] = []; let cursor: string | null = null
  do {
    const query = new URLSearchParams({ limit: '100', ...(cursor ? { cursor } : {}) })
    const page: { items: T[]; nextCursor: string | null } = await get(`${path}${path.includes('?') ? '&' : '?'}${query}`)
    items.push(...page.items); cursor = page.nextCursor
  } while (cursor)
  return items
}
export const admin = {
  procedures: () => get<{entries:Entry[];targets:Target[]}>('/practice'),
  saveProcedure: (body:Procedure,original?:Entry) => send<Entry>(original?'/practice/'+original.id:'/practice', original?'PUT':'POST', body, original?.versionToken),
  publishProcedure: (row:Entry) => send<Entry>('/practice/'+row.id+'/publish','POST',undefined,row.versionToken),
  session: () => get<StaffSession>('/session'),
  topics: () => all<Concept>('/topics'),
  saveTopic: (topic: Omit<Concept, 'id' | 'isActive' | 'createdAt' | 'versionToken'>, original?: Concept) => send<Concept>(original ? `/topics/${original.id}` : '/topics', original ? 'PUT' : 'POST', topic, original?.versionToken),
  availability: (topic: Concept, active: boolean) => send<Concept>(`/topics/${topic.id}/availability`, 'POST', { active }, topic.versionToken),
  topicUsage: (id: string) => get<Usage>(`/topics/${id}/usage`),
  relations: () => get<Relation[]>('/relations'),
  addRelation: (relation: Omit<Relation, 'id'>) => send<Relation>('/relations', 'POST', relation),
  removeRelation: (id: string) => send<void>(`/relations/${id}`, 'DELETE'),
  drafts: () => all<DraftSummary>('/drafts'),
  draft: (id: string) => get<Draft>(`/drafts/${id}`),
  createDraft: (definition: Definition) => send<Draft>('/drafts', 'POST', { definition }),
  saveDraft: (draft: Draft, definition: Definition) => send<Draft>(`/drafts/${draft.id}`, 'PUT', { definition }, draft.versionToken),
  deleteDraft: (draft: DraftSummary | Draft) => send<void>(`/drafts/${draft.id}`, 'DELETE', undefined, draft.versionToken),
  validate: (id: string) => get<Validation>(`/drafts/${id}/validation`),
  publish: (draft: Draft, digest: string, notes: string) => send<Draft>(`/drafts/${draft.id}/publish`, 'POST', { digest, notes }, draft.versionToken),
  packs: () => all<Pack>('/packs'),
  definition: (id: string) => get<Definition>(`/packs/${id}/definition`),
  revise: (id: string) => send<Draft>(`/packs/${id}/revisions`, 'POST'),
  withdraw: (pack: Pack) => send<Pack>(`/packs/${pack.id}/withdraw`, 'POST', undefined, pack.versionToken),
  packUsage: (id: string) => get<Usage>(`/packs/${id}/usage`),
  users: (search = '') => all<User>(`/users?search=${encodeURIComponent(search)}`),
  access: (user: User, input: AccessInput) => send<User>(`/users/${user.id}/access`, 'PUT', input, user.versionToken),
  analytics: (from: string, to: string, topic = '') => get<Dashboard>(`/analytics?${new URLSearchParams({ from, to, ...(topic ? { topic } : {}) })}`),
  audit: (search = '', targetId = '') => all<Audit>(`/audit?${new URLSearchParams({ search, ...(targetId ? { targetId } : {}) })}`),
}
