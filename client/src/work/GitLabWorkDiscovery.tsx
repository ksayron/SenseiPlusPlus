
import { useCallback, useState } from 'react'
import { Link } from 'react-router-dom'
import { ArrowUpRight, CircleAlert, FolderGit2, GitFork, RefreshCw, Search } from 'lucide-react'
import { useAccount } from '../auth/AccountContext'
import { request } from '../api'
import { t, useLocale } from '../i18n'
import { enRu } from './ConsoleFeedbackV2'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { Input } from '../components/ui/input'
import { useLiveProject } from './useLiveProject'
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
function GitLabStatus({ state }: { state: ReturnType<typeof useGitLabDirectory> }) {
  const b = state.data
  return <div className="v2-git-status" aria-live="polite">
    {state.checking ? <span>{t('Checking GitLab repository access…')}</span> : state.error ? <><CircleAlert size={14}/><span>{t('Could not check GitLab repository access.')}</span><Button variant="ghost" size="sm" onClick={state.reload}>{t('Try again')}</Button></>
      : b && <>{!b.connected ? <Link to={settings}>{t('Connect GitLab')}</Link> : <><GitFork size={14}/><span>GitLab</span><Button variant="ghost" size="sm" onClick={state.reload}><RefreshCw size={13}/>{t('Refresh GitLab access')}</Button></>}
        {b.incomplete && <span>{t('Some GitLab access checks could not be completed.')}</span>}</>}
  </div>
}
export function ProjectsDirectoryV2({ company, projects }: { company: string; projects: Project[] }) {
  const locale = useLocale(), state = useGitLabDirectory(company)
  const [s, search] = useState(''), [filter, setFilter] = useState('all')
  const visible = !state.checking && !state.error ? state.data?.projects ?? [] : []
  const byId = new Map(visible.map(p => [p.id,p]))
  const rows = [
    ...projects.map(p => ({ id:p.id, name:p.name, summary:p.summary, role:p.role, git:byId.get(p.id), direct:true })),
    ...visible.filter(p => !projects.some(v => v.id === p.id)).map(p => ({ id:p.id, name:p.name, summary:'', role:null, git:p, direct:false })),
  ].sort((a,b) => a.name.localeCompare(b.name,locale))
  const shown = rows.filter(r => (filter==='all' || (filter==='git' ? !!r.git : !!r.role)) && (r.name+' '+r.summary).toLocaleLowerCase().includes(s.trim().toLocaleLowerCase()))
  return <div className="v2-directory">
    <div className="v2-directory-tools">
      <label className="v2-search"><Search size={16}/><Input type="search" aria-label={t('Search projects')} placeholder={t('Search projects')} value={s} onChange={e=>search(e.target.value)}/></label>
      <label className="v2-native-select"><span className="sr-only">{t('Project access')}</span><select value={filter} onChange={e=>setFilter(e.target.value)}><option value="all">{t('All access types')}</option><option value="role">{t('Assigned to me')}</option><option value="git">GitLab</option></select></label>
      <span className="v2-row-count">{t('Projects')}: {shown.length}</span>
    </div>
    <div className="v2-dir-heading" aria-hidden="true"><span>{t('Project')}</span><span>{t('Project access')}</span><span>{t('Repositories')}</span></div>
    {shown.length ? <ul className="v2-project-rows">{shown.map((r,i)=><li key={r.id}>
      <div className="v2-proj-info"><div className={'v2-avatar-tile tile-'+(i%3)} aria-hidden="true">{r.name.slice(0,1).toUpperCase()}</div><div>
      <Link className="v2-row-title" to={'/work?' + new URLSearchParams({project:r.id,section:r.direct?'overview':'repositories'})}>{r.name}</Link>
      {r.summary && <p title={r.summary}>{r.summary}</p>}</div></div>
      <div className="v2-role-badges">{r.role && <Badge variant="secondary">{t(roleLabels[r.role])}</Badge>}{r.git && <Badge variant="outline"><GitFork size={12}/>GitLab</Badge>}{r.direct && !r.role && <Badge variant="outline">{t('Organization')}</Badge>}</div>
      <div className="v2-repo-count">{r.git ? <><FolderGit2 size={15}/>{r.git.repositories.length}<span className="sr-only">{t('Repositories visible through GitLab')}</span></> : <span>{t('Not verified')}</span>}</div>
    </li>)}</ul> : <div className="v2-empty"><FolderGit2 size={23}/><p>{t(s || filter!=='all' ? 'No projects match these filters.' : 'No projects assigned.')}</p>{(s || filter!=='all') && <Button variant="outline" size="sm" onClick={()=>{search('');setFilter('all')}}>{t('Clear filters')}</Button>}</div>}
    <GitLabStatus state={state}/>
  </div>
}
export function GitLabWorkDiscovery({ company, project, detail = false }: { company: string; project: string; detail?: boolean }) {
  const state = useGitLabDirectory(company), found = !state.checking && !state.error ? state.data?.projects.find(p=>p.id===project) : undefined
  return <section className="v2-directory v2-repo-list"><header><FolderGit2 size={19}/><h2>{detail && found ? found.name : t('Repositories visible through GitLab')}</h2></header>
    
    {found ? <ul>{found.repositories.map(r=><li key={r.remote}><GitFork size={15}/><strong>{r.name}</strong><a href={r.remote.replace(/\.git$/,'')} target="_blank" rel="noreferrer">{r.path}<ArrowUpRight size={14}/></a></li>)}</ul>
    : !state.checking && !state.error && <p>{t('No GitLab repositories are visible to this account in this project.')}</p>}
    <GitLabStatus state={state}/><Link to={settings}>{enRu("Verify my GitLab connection and permissions","Проверить моё подключение и права в GitLab")}</Link></section>
}

