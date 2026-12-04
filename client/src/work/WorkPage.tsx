import { useAccount } from '../auth/AccountContext'
import { request } from '../api'
import { useLoad } from '../learning/useLoad'
import { all } from '../learning/api'
import { t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import './work.css'

type Company = { id: string; name: string; isManager: boolean }
type Project = { id: string; name: string; summary: string; role: 'Lead' | 'Developer' | 'Observer' | null }
const roleLabels = { Lead: 'Project lead', Developer: 'Developer', Observer: 'Observer' }

export function WorkPage() {
  useLocale()
  const account = useAccount()
  const state = useLoad(async () => {
    const company = await request<Company>('/api/v1/organizations/current', undefined, true)
    const projects = await all<Project>(`organizations/${company.id}/projects`)
    return { company, projects }
  }, account.id)
  if (state.error) return <section className="work-page"><p role="alert">{t('Could not load company projects.')}</p><Button variant="secondary" onClick={state.reload}>{t('Try again')}</Button></section>
  if (!state.data) return <p role="status">{t('Loading projects…')}</p>
  const { company, projects } = state.data
  return <div className="work-page">
    <section className="work-company"><h2>{company.name}</h2>{company.isManager && <p>{t('Organization manager')}</p>}</section>
    <section className="work-projects" aria-labelledby="work-projects-title">
      <h2 id="work-projects-title">{t('Projects')}</h2>
      {projects.length ? <ul className="work-project-list">{projects.map(project => <li key={project.id}>
        <div><h3>{project.name}</h3>{project.summary && <p>{project.summary}</p>}</div>
        {project.role && <span className="work-project-role">{t(roleLabels[project.role])}</span>}
      </li>)}</ul> : <p>{t('No projects assigned.')}</p>}
    </section>
  </div>
}
