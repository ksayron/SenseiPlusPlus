import { useCallback, type RefObject } from 'react'
import { request } from '../api'
import { useAccount } from '../auth/AccountContext'
import { useLiveProject } from './useLiveProject'

export type Repository = { instanceId: string; id: number; name: string; remote: string; path: string }
export type Issue = { iid: number; title: string; url: string; assignees: string[]; updatedAt?: string }
type Discovery = {
  connected: boolean
  incomplete: boolean
  projects: { id: string; name: string; repositories: Repository[] }[]
  initialIssues?: Issue[] | null
}

// Only pending requests in this mounted Work session can be shared. Never retain a grant
// for a later navigation or use the directory as authorization to read protected data.
type Flight = { controller: AbortController; result: Promise<Discovery>; readers: number }
const pending = new Map<string,Flight>()
function discard(key: string) {
  pending.get(key)?.controller.abort()
  pending.delete(key)
}
function clear() { for (const key of pending.keys()) discard(key) }
if (typeof window !== 'undefined') {
  window.addEventListener('sensei-owner-change', clear)
  window.addEventListener('sensei-session-expired', clear)
  if (import.meta.hot) import.meta.hot.dispose(() => {
    clear()
    window.removeEventListener('sensei-owner-change', clear)
    window.removeEventListener('sensei-session-expired', clear)
  })
}

function read(key: string, url: string, signal: AbortSignal) {
  let flight = pending.get(key)
  if (!flight) {
    const controller = new AbortController()
    const result = request<Discovery>(url, { cache:'no-store', signal:controller.signal }, true)
      .then(data => {
        controller.signal.throwIfAborted()
        if (!Array.isArray(data.projects)) throw Error('Invalid GitLab discovery')
        return data
      }).finally(() => {
        if (pending.get(key)?.controller === controller) pending.delete(key)
      })
    flight = { controller, result, readers:0 }
    pending.set(key,flight)
  }
  const current = flight
  current.readers++
  signal.addEventListener('abort', () => {
    current.readers--
    // Effect cleanup and the next setup can run back-to-back (focus/visibility or StrictMode).
    queueMicrotask(() => {
      if (!current.readers && pending.get(key) === current) discard(key)
    })
  }, { once:true })
  return current.result
}

export function useGitLabDirectory(company: string, project?: string, initial?: RefObject<boolean>) {
  const actor = useAccount()
  const url = '/api/v1/organizations/' + company + '/gitlab/project-discovery' +
    (project ? '?' + new URLSearchParams({project}) : '')
  const key = JSON.stringify([actor.id, url])
  const load = useCallback((signal:AbortSignal) => {
    const suffix = initial?.current ? '&firstIssues=true' : ''
    return read(key+suffix, url+suffix, signal)
  }, [key, url, initial])
  const state = useLiveProject(load,key)
  const reload = useCallback(() => {
    discard(key)
    discard(key+'&firstIssues=true')
    state.reload()
  }, [key,state.reload])
  return {...state,reload}
}
