import { useCallback, useEffect, useState } from 'react'
import { request } from '../api'
import type { PageEnvelope } from '../types'
import type { Company, Project } from './company-api'

// Only read protected rows while the picker is open. Never reuse a result across
// selections or parent refreshes, even if the project's version did not change.
export function useProjectRows<T>(path: string | null, companyId: string, project: Project, manager: boolean) {
  const [revision, setRevision] = useState(0)
  const [result, setResult] = useState<{
    path: string; project: Project; revision: number; rows?: T[]; failed?: boolean
  }>()
  const retry = useCallback(() => setRevision(value => value + 1), [])
  useEffect(() => {
    setResult(undefined)
    if (!path) return
    const controller = new AbortController()
    const { signal } = controller
    const read = <R,>(url: string) => request<R>(url, { signal, cache: 'no-store' }, true)
    async function load(url: string) {
      const rows: T[] = []
      const seen = new Set<string>()
      const separator = url.includes('?') ? '&' : '?'
      let cursor: string | null = null
      do {
        const query = new URLSearchParams({ limit: '100', ...(cursor ? { cursor } : {}) })
        const page: PageEnvelope<T> = await read(url + separator + query)
        rows.push(...page.items)
        cursor = page.nextCursor
        if (cursor && seen.has(cursor)) throw new Error('Repeated project cursor')
        if (cursor) seen.add(cursor)
      } while (cursor)
      const [latest, company] = await Promise.all([
        read<Project>(`/api/v1/organizations/${companyId}/projects/${project.id}`),
        read<Company>('/api/v1/organizations/current'),
      ])
      if (latest.id !== project.id || latest.versionToken !== project.versionToken ||
        company.id !== companyId || company.isManager !== manager || (!company.isManager && latest.role !== 'Lead')) {
        throw new Error('Project access changed')
      }
      return rows
    }
    load(path).then(rows => {
      if (!signal.aborted) setResult({ path, project, revision, rows })
    }).catch(() => {
      if (!signal.aborted) setResult({ path, project, revision, failed: true })
    })
    return () => controller.abort()
  }, [path, companyId, project, manager, revision])
  const current = result && result.path === path && result.project === project && result.revision === revision ? result : undefined
  return { rows: current?.rows, failed: current?.failed, retry }
}
