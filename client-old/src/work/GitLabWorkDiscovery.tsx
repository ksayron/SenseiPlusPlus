import { useCallback } from 'react'
import { Link } from 'react-router-dom'
import { useAccount } from '../auth/AccountContext'
import { request } from '../api'
import { t } from '../i18n'
import { Button } from '../components/ui/button'
import { useLiveProject } from './useLiveProject'

type Repo = { id: number; name: string; path: string; remote: string }
type Discovery = { connected: boolean; incomplete: boolean; projects: { id: string; name: string; repositories: Repo[] }[] }

export function GitLabWorkDiscovery({ company, direct, project, detail = false }: {
  company: string; direct?: readonly string[]; project?: string; detail?: boolean
}) {
  const account = useAccount()
  const endpoint = '/api/v1/organizations/' + company + '/gitlab/project-discovery'
  const load = useCallback(async () => {
    const value = await request<Discovery>(endpoint, { cache: 'no-store' }, true)
    if (!Array.isArray(value.projects)) throw new Error('Invalid GitLab discovery response')
    return value
  }, [endpoint])
  const state = useLiveProject(load, account.id + ':' + endpoint)
  const data = !state.checking && !state.error ? state.data : undefined
  const found = project ? data?.projects.find(p => p.id === project) : undefined
  const others = data?.projects.filter(p => !direct?.includes(p.id)) ?? []
  return <section className="company-section" aria-labelledby="gitlab-work-discovery">
    <h2 id="gitlab-work-discovery">{detail && found ? found.name : t(project ? 'Repositories visible through GitLab' : 'Projects visible through GitLab')}</h2>
    {state.checking ? <p role="status">{t('Checking GitLab repository access…')}</p> : state.error ? <p role="alert">{t('Could not check GitLab repository access.')} <Button variant="ghost" onClick={state.reload}>{t('Try again')}</Button></p> : data && <>
      {detail && found && <p>{t('GitLab repository access does not grant a Sensei project role.')}</p>}
      {found ? <ul className="company-rows">{found.repositories.map(repo => <li key={repo.remote}><strong>{repo.name}</strong><a href={repo.remote.replace(/\.git$/, '')} target="_blank" rel="noreferrer">{repo.path}</a></li>)}</ul>
        : project ? <p>{t('No GitLab repositories are visible to this account in this project.')}</p>
        : others.length ? <ul className="work-project-list">{others.map(p => <li key={p.id}><h3><Link className="company-project-link" to={'/work?' + new URLSearchParams({ project: p.id, section: 'repositories' })}>{p.name}</Link></h3></li>)}</ul>
        : data.connected && !data.incomplete && <p>{t('No additional projects visible through GitLab.')}</p>}
      {!data.connected && <Link to="/work?section=integrations&integration=gitlab">{t('Connect GitLab')}</Link>}
      {data.incomplete && <p role="status">{t('Some GitLab access checks could not be completed.')}</p>}
      {data.connected && <Button variant="ghost" onClick={state.reload}>{t('Refresh GitLab access')}</Button>}
    </>}
  </section>
}
