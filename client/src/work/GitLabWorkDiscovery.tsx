import { PendingIndicator } from '../components/ui/loading'

import { useCallback, useLayoutEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { ArrowUpRight, CircleAlert, FolderGit2, GitFork, RefreshCw, Search, Settings } from 'lucide-react'
import { useAccount } from '../auth/AccountContext'
import { request } from '../api'
import { t, useLocale } from '../i18n'
import { enRu } from './ConsoleFeedbackV2'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { Input } from '../components/ui/input'
import { useLiveProject } from './useLiveProject'
import './work-discovery.css'
import { roleLabels, type Project } from './company-api'

type Repo = { id: number; name: string; path: string; remote: string }
type Discovered = { id: string; name: string; repositories: Repo[] }
type Discovery = { connected: boolean; incomplete: boolean; projects: Discovered[] }
const settings = '/work?section=integrations&integration=gitlab'

function useGitLabDirectory(company: string) {
  const actor = useAccount()
  const endpoint = '/api/v1/organizations/' + company + '/gitlab/project-discovery'
  const load = useCallback(async () => {
    const payload = await request<Discovery>(endpoint, { cache: 'no-store' }, true)
    if (!Array.isArray(payload.projects)) throw new Error('Invalid GitLab discovery')
    return payload
  }, [endpoint])
  return useLiveProject(load, actor.id + ':' + endpoint)
}
function GitLabStatus({ state, verify = false }: { state: ReturnType<typeof useGitLabDirectory>; verify?: boolean }) {
  const data = state.data
  const connected = !state.checking && !state.error && data?.connected
  return <div className="v2-git-status" aria-live="polite">
    {state.checking ? <PendingIndicator label={t('Checking GitLab repository access…')} />
      : state.error ? <span className="work-git-note"><CircleAlert size={15} aria-hidden="true" />{t('Could not check GitLab repository access.')}</span>
      : data?.incomplete ? <span className="work-git-note"><CircleAlert size={15} aria-hidden="true" />{t('Some GitLab access checks could not be completed.')}</span>
      : connected && !verify && <span className="work-git-note"><GitFork size={14} aria-hidden="true" />GitLab</span>}
    <div className="work-git-actions">
      {!state.checking && (state.error || connected
        ? <Button variant="outline" size="sm" onClick={state.reload}>
          <RefreshCw data-icon="inline-start" aria-hidden="true" />{t(state.error ? 'Try again' : 'Refresh GitLab access')}
        </Button>
        : data && <Link to={settings}>{t('Connect GitLab')}</Link>)}
      {verify && <Link to={settings}>{enRu('Verify my GitLab connection and permissions','Проверить моё подключение и права в GitLab')}</Link>}
    </div>
  </div>
}
export function ProjectsDirectoryV2({ company, projects }: { company: string; projects: Project[] }) {
  const locale = useLocale(), state = useGitLabDirectory(company)
  const [s, search] = useState(''), [filter, setFilter] = useState('all')
  // Keep only this account's directory summary during a refresh. The live hook
  // drops stale results on failure or scope change; detail views verify separately.
  const result = state.data?.connected && !state.error ? state.data : undefined
  const discovery = !state.checking || state.background ? result : undefined
  const list = useRef<HTMLUListElement>(null)
  const known = useRef(new Set<string>())
  useLayoutEffect(() => {
    const next = new Set(result?.projects.map(p => p.id))
    // Explicit refresh hides verified details, but identical results are not new.
    if (!discovery) list.current?.querySelectorAll("[data-git-arrival]").forEach(row => row.removeAttribute("data-git-arrival"))
    // Only mark nodes mounted by this discovery response, not future filter matches.
    for (const row of list.current?.querySelectorAll<HTMLElement>('[data-git-project]') ?? []) {
      const id = row.dataset.gitProject!
      if (next.has(id) && !known.current.has(id)) row.dataset.gitArrival = 'true'
    }
    known.current = next
  }, [discovery, result])
  const partial = filter !== 'role' && (state.checking || state.error || state.data?.incomplete || !state.data?.connected)
  const direct = new Map(projects.map(p => [p.id, p]))
  const byId = new Map(discovery?.projects.map(p => [p.id, p]))
  const rows = [
    ...Array.from(direct.values(), p => ({ id:p.id, name:p.name, summary:p.summary, role:p.role, git:byId.get(p.id), direct:true })),
    ...Array.from(byId.values()).filter(p => !direct.has(p.id)).map(p => ({ id:p.id, name:p.name, summary:'', role:null, git:p, direct:false })),
  ].sort((a,b) => Number(b.direct) - Number(a.direct) || a.name.localeCompare(b.name,locale))
  const shown = rows.filter(r => (filter==='all' || (filter==='git' ? !!r.git : !!r.role)) && (r.name+' '+r.summary).toLocaleLowerCase().includes(s.trim().toLocaleLowerCase()))
  return <div className="v2-directory">
    <div className="v2-directory-tools spp-enter">
      <label className="v2-search"><Search size={16}/><Input type="search" aria-label={t('Search projects')} placeholder={t('Search projects')} value={s} onChange={e=>search(e.target.value)}/></label>
      <label className="v2-native-select"><span className="sr-only">{t('Project access')}</span><select value={filter} onChange={e=>setFilter(e.target.value)}><option value="all">{t('All access types')}</option><option value="role">{t('Assigned to me')}</option><option value="git">GitLab</option></select></label>
      {(!partial || shown.length > 0) && <span className="v2-row-count">{partial ? enRu('Shown', 'Показано') : t('Projects')}: {shown.length}</span>}
    </div>
    <div className="v2-dir-heading" aria-hidden="true"><span>{t('Project')}</span><span>{t('Project access')}</span><span>{t('Repositories')}</span></div>
    {shown.length ? <ul className="v2-project-rows" ref={list}>{shown.map((r,i)=><li key={r.id} data-git-project={r.git?.id} data-direct={r.direct} aria-busy={state.checking && !!r.git || undefined}>
      <div className="v2-proj-info"><div className={'v2-avatar-tile tile-'+(i%3)} aria-hidden="true">{r.name.slice(0,1).toUpperCase()}</div><div>
      <Link className="v2-row-title" aria-disabled={!r.direct && state.checking || undefined} onClick={event=>{if(!r.direct && state.checking)event.preventDefault()}} to={'/work?' + new URLSearchParams({project:r.id,section:r.direct?'overview':'repositories'})}>{r.name}</Link>
      {r.summary && <p title={r.summary}>{r.summary}</p>}</div></div>
      <div className="v2-role-badges">{r.role && <Badge variant="secondary">{t(roleLabels[r.role])}</Badge>}{r.git && <Badge className="v2-git-badge" variant="outline"><GitFork size={12}/>GitLab</Badge>}{r.direct && !r.role && <Badge variant="outline">{t('Organization')}</Badge>}</div>
      <div className="v2-repo-count">{r.git ? <><FolderGit2 size={15}/>{r.git.repositories.length}<span className="sr-only">{t('Repositories visible through GitLab')}</span></> : <span>{t('Not verified')}</span>}</div>
    </li>)}</ul> : <div className="v2-empty"><FolderGit2 size={23}/>{!partial ? <p>{t(s || filter!=='all' ? 'No projects match these filters.' : 'No projects assigned.')}</p>
      : state.checking || state.error ? null : <p>{state.data?.incomplete
        ? enRu('No projects verified yet.', 'Пока нет подтверждённых проектов.')
        : enRu('GitLab is not connected.', 'GitLab не подключён.')}</p>}{(s || filter!=='all') && <Button variant="outline" size="sm" onClick={()=>{search('');setFilter('all')}}>{t('Clear filters')}</Button>}</div>}
    <GitLabStatus state={state}/>
  </div>
}
export function GitLabWorkDiscovery({ company, project, detail = false, settingsUrl }: {
  company: string; project: string; detail?: boolean; settingsUrl?: string
}) {
  const state = useGitLabDirectory(company), found = !state.checking && !state.error ? state.data?.projects.find(p=>p.id===project) : undefined
  return <section className="v2-directory v2-repo-list">
    <header>
      <h2><FolderGit2 size={19} aria-hidden="true" />{detail && found ? found.name : t('Repositories visible through GitLab')}</h2>
      {settingsUrl && <Link to={settingsUrl}><Settings size={15} aria-hidden="true" />{enRu('Project settings','Настройки проекта')}</Link>}
    </header>
    {found?.repositories.length ? <ul>{found.repositories.map(r=><li key={r.remote}><GitFork size={15}/><strong>{r.name}</strong><a href={r.remote.replace(/\.git$/,'')} target="_blank" rel="noreferrer">{r.path}<ArrowUpRight size={14}/></a></li>)}</ul>
    : !state.checking && !state.error && state.data?.connected && <p>{state.data.incomplete
      ? enRu('No repositories verified yet.', 'Пока нет подтверждённых репозиториев.')
      : t('No GitLab repositories are visible to this account in this project.')}</p>}
    <GitLabStatus state={state} verify />
  </section>
}

