import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import type { PageEnvelope } from '../types'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { useAccount } from '../auth/AccountContext'
import { getOwnerId, request } from '../api'
import { useLoad } from '../learning/useLoad'
import { all } from '../learning/api'
import { t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { CompanyField, CompanyNotice, CompanySection, Delivery } from './CompanyControls'
import { companySend, formValues, roleLabels, type Company, type Project, type Employee, type Invitation } from './company-api'
import { ProjectManagement } from './ProjectManagement'
import { PrivateRecoveryPanel } from './CompanyOnboarding'
import { KnowledgeTransferPolicy } from './KnowledgeTransferPolicy'
import { ModelConnectionSettings } from './ModelConnectionSettings'
import { useConfirmedAction } from '../settings/useConfirmedAction'
import { RecentWorkReports, WorkReports } from './WorkReports'
import { GitLabSettings } from './GitLabSettings'
import { GitLabWorkDiscovery } from './GitLabWorkDiscovery'
import { GitLabImport } from './GitLabImport'
import { useLiveProject } from './useLiveProject'
import './work.css'

const projectSections = { overview: 'Overview', reviews: 'Reviews', team: 'Team', repositories: 'Repositories' } as const
type ProjectSection = keyof typeof projectSections
function projectHref(id: string, section: ProjectSection = 'overview', report?: string) {
  const query = new URLSearchParams({ project: id, section })
  if (report) query.set('report', report)
  return '/work?' + query
}
const integrationsHref = '/work?section=integrations&integration=gitlab'

type WorkLink = { label: string; to: string; current?: boolean }
function WorkNavigation({ label, links }: { label: string; links: WorkLink[] }) {
  return <nav aria-label={t(label)} className="work-context-nav">
    {links.map(link => <Link key={link.label} to={link.to} aria-current={link.current ? 'page' : undefined}>{t(link.label)}</Link>)}
  </nav>
}

function ProjectSetupStatus({ company, project }: { company: string; project: string }) {
  const path = `/api/v1/organizations/${company}/projects/${project}/repository-links?limit=1`
  const load = useCallback(() => request<PageEnvelope<{ id: string }>>(path, undefined, true), [path])
  const status = useLiveProject(load, JSON.stringify([getOwnerId(), path]))
  if (status.checking || status.error || !Array.isArray(status.data?.items) || status.data.items.length) return null
  return <p className="work-setup-notice"><strong>{t('No linked repositories.')}</strong>{' '}
    <Link to={projectHref(project, 'repositories')}>{t('Link repository')}</Link>
  </p>
}

export function WorkPage() {
  useLocale()
  const account = useAccount()
  const navigate = useNavigate()
  const [search] = useSearchParams()
  const selected = search.get('project')
  const section = search.get('section')
  const projectSection: ProjectSection = section === 'reviews' || section === 'team' || section === 'repositories' ? section : search.has('report') ? 'reviews' : 'overview'
  const companySection = section === 'integrations' || search.has('gitlabImport') ? 'integrations'
    : section === 'people' || section === 'policies' ? section : 'projects'
  const [busy, setBusy] = useState(false), [error, setError] = useState('')
  const state = useLoad(async () => {
    const company = await request<Company>('/api/v1/organizations/current', undefined, true)
    const projects = await all<Project>(`organizations/${company.id}/projects`)
    return { company, projects }
  }, account.id)
  const project = selected ? state.data?.projects.find(item => item.id === selected) : undefined
  const heading = useRef<HTMLHeadingElement>(null)
  const headingContext = project?.id ?? state.data?.company.id
  useEffect(() => { if (headingContext) heading.current?.focus({ preventScroll: true }) }, [headingContext])
  if (state.error) return <section className="work-page"><p role="alert">{t('Could not load company projects.')}</p><Button variant="secondary" onClick={state.reload}>{t('Try again')}</Button></section>
  if (!state.data) return <p role="status">{t('Loading projects:')}</p>
  const { company, projects } = state.data
  const model = company.isManager && search.get('integration') === 'model'

  async function create(e: FormEvent<HTMLFormElement>) {
    e.preventDefault(); setBusy(true); setError('')
    try {
      const p = await companySend<Project>(`/api/v1/organizations/${company.id}/projects`, formValues(e.currentTarget))
      state.reload()
      navigate(projectHref(p.id))
    } catch (e) { setError((e as Error).message) }
    finally { setBusy(false) }
  }

  const companyLinks: WorkLink[] = [
    { label: 'Projects', to: '/work', current: companySection === 'projects' },
    ...(company.isManager ? [{ label: 'People', to: '/work?section=people', current: companySection === 'people' }] : []),
    { label: 'Integrations', to: integrationsHref, current: companySection === 'integrations' },
    ...(company.isManager ? [{ label: 'Policies', to: '/work?section=policies', current: companySection === 'policies' }] : []),
  ]
  const projectLinks: WorkLink[] = project ? [
    ...Object.entries(projectSections).map(([key, label]) => ({ label, to: projectHref(project.id, key as ProjectSection), current: key === projectSection })),
    { label: 'All projects', to: '/work' },
  ] : []
  if (selected && !project) return <div className="work-page">
    <Link to="/work">{t('All projects')}</Link>
    {busy ? <p role="status">{t('Loading project:')}</p> : <GitLabWorkDiscovery company={company.id} project={selected} detail />}
  </div>

  return <div className="work-page">
    <header className="work-company">
      {project ? <>
        <nav className="work-breadcrumb" aria-label={t('Breadcrumb')}><Link to="/work">{company.name}</Link><span aria-hidden="true">/</span><span aria-current="location">{project.name}</span></nav>
        <h2 ref={heading} tabIndex={-1}>{project.name}</h2>
        {project.role && <span className="work-project-role">{t(roleLabels[project.role])}</span>}
      </> : <>
        <h2 ref={heading} tabIndex={-1}>{company.name}</h2>{company.isManager && <p>{t('Organization manager')}</p>}
      </>}
    </header>
    <div className="work-context-layout">
      <WorkNavigation label={project ? 'Project navigation' : 'Organization navigation'} links={project ? projectLinks : companyLinks} />
      <div className="work-context-content">
        {project ? <>
          {projectSection === 'overview' ? <CompanySection title="Overview">
            {project.summary && <p className="company-user-text">{project.summary}</p>}
            {!project.role && <p>{t('You are not assigned to this project.')}</p>}
            {(company.isManager || project.role === 'Lead') && <ProjectSetupStatus key={'setup-' + project.id} company={company.id} project={project.id} />}
            {project.role && <RecentWorkReports key={'recent-' + project.id} company={company.id} project={project.id}
              toReport={id => projectHref(project.id, 'reviews', id)} />}
            <ul className="work-overview-links">
              <li><Link to={projectHref(project.id, 'reviews')}>{t('View reviews')}</Link></li>
              <li><Link to={projectHref(project.id, 'repositories')}>{t('Check repository access')}</Link></li>
            </ul>
          </CompanySection> : <>
            {projectSection === 'reviews' && project.role && <WorkReports key={project.id} company={company.id} project={project.id} />}
            {projectSection === 'repositories' && <GitLabWorkDiscovery company={company.id} project={project.id} />}
            <ProjectManagement key={project.id + ':' + projectSection} company={company} projectId={project.id}
              section={projectSection} changed={state.reload} left={() => { navigate('/work'); state.reload() }} />
          </>}
        </> : companySection === 'integrations' ? <>
          <h2>{t('Integrations')}</h2>
          {company.isManager && <nav className="work-context-nav work-integration-nav" aria-label={t('Integration navigation')}>
            <Link to={integrationsHref} aria-current={!model ? 'page' : undefined}>GitLab</Link>
            <Link to="/work?section=integrations&integration=model" aria-current={model ? 'page' : undefined}>{t('Model connection')}</Link>
          </nav>}
          {model ? <ModelConnectionSettings company={company.id} /> : <>
            <GitLabSettings />
            {company.isManager && <RepositoryRegistry company={company} projects={projects} />}
          </>}
        </> : companySection === 'people' && company.isManager ? <Employees company={company} />
          : companySection === 'policies' && company.isManager ? <><h2>{t('Policies')}</h2><KnowledgeTransferPolicy company={company.id} /></>
            : <>
              <PrivateRecoveryPanel />
              <section className="work-projects" aria-labelledby="work-projects-title">
                <h2 id="work-projects-title">{t('Projects')}</h2>
                {projects.length ? <ul className="work-project-list">{projects.map(item => <li key={item.id}>
                  <div><h3><Link className="company-project-link" to={projectHref(item.id)}>{item.name}</Link></h3>{item.summary && <p>{item.summary}</p>}</div>
                  {item.role && <span className="work-project-role">{t(roleLabels[item.role])}</span>}
                </li>)}</ul> : <p>{t('No projects assigned.')}</p>}
              </section>
              <GitLabWorkDiscovery company={company.id} direct={projects.map(p => p.id)} />
              {company.isManager && <CompanySection title="Create project"><form className="company-form" onSubmit={e => void create(e)}><fieldset disabled={busy}><CompanyField label="Project name" name="name" /><CompanyField label="Project summary" name="summary" maxLength={2000} required={false} /><Button type="submit">{t('Create project')}</Button></fieldset></form><CompanyNotice error={error} /></CompanySection>}
            </>}
      </div>
    </div>
  </div>
}

function Employees({ company }: { company: Company }) {
  const state = useLoad(async () => ({ people: await all<Employee>(`organizations/${company.id}/employees`), invitations: await request<Invitation[]>(`/api/v1/organizations/${company.id}/invitations`, undefined, true) }), company.id)
  const [error, setError] = useState(''), [busy, setBusy] = useState(false)
  const account = useAccount(), offboarding = useConfirmedAction()
  const offboarded = useLoad(() => request<{ ownerIds: string[]; employees?: Employee[] }>(`/api/v1/organizations/${company.id}/offboarded-employees`, undefined, true), company.id)
  const people = [...new Map([...(state.data?.people ?? []), ...(offboarded.data?.employees ?? [])].map(person => [person.id, person])).values()]
  const [ending, setEnding] = useState<Employee | null>(null)
  async function provision(e: FormEvent<HTMLFormElement>) {
    e.preventDefault(); setBusy(true); setError('')
    const form = e.currentTarget
    try { await companySend(`/api/v1/organizations/${company.id}/invitations`, formValues(form)); form.reset(); state.reload() } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  async function reissue(i: Invitation) {
    setBusy(true); setError(''); try { await companySend(`/api/v1/organizations/${company.id}/invitations/${i.id}/reissue`, {}, i.versionToken); state.reload() } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  return <CompanySection title="Employees"><form className="company-form" onSubmit={e => void provision(e)}><fieldset disabled={busy}><CompanyField label="Employee name" name="displayName" /><CompanyField label="Employee email" name="email" type="email" maxLength={256} /><p>{t('An existing Personal account receives an invitation. Approved company domains enroll verified accounts automatically.')}</p><Button type="submit">{t('Add employee')}</Button></fieldset></form><CompanyNotice error={error || state.error} />
    <ul className="company-rows">{people.map(p => <li key={p.id}><strong>{p.displayName}</strong><span>{p.email}</span>{offboarded.data?.ownerIds?.includes(p.id) ? <span>{t('Work account permanently offboarded.')}</span> : p.id !== account.id && <Button variant="secondary" disabled={offboarding.busy} onClick={() => setEnding(p)}>{t('Permanently offboard employee')}</Button>}</li>)}</ul>
    {ending && <div className="link-confirmation"><h3>{t('Permanently offboard this Work account?')}</h3><p>{ending.displayName} · {ending.email}</p><p>{t('This ends Work access and the Personal link. Saved Personal records remain. This action cannot be undone.')}</p><div className="link-actions">
      <Button disabled={offboarding.busy} onClick={() => void offboarding.run(async () => { await request(`/api/v1/organizations/${company.id}/employees/${ending.id}/offboard`, { method: 'POST' }, true); setEnding(null); offboarded.reload(); state.reload() })}>{t('Permanently offboard employee')}</Button>
      <Button variant="ghost" disabled={offboarding.busy} onClick={() => setEnding(null)}>{t('Cancel')}</Button></div></div>}
    {offboarding.error && <p role="alert">{offboarding.error}</p>}{offboarding.confirmation}
    <h3>{t('Invitations and activation')}</h3>{state.data?.invitations.length === 0 && <p>{t('No invitations yet.')}</p>}
    <ul className="company-rows">{state.data?.invitations.map(i => <li key={i.id}><strong>{i.displayName}</strong><span>{i.email}</span><span>{t(i.state)}</span>{['Pending', 'Expired'].includes(i.state) && <Delivery value={i} />}{['Pending', 'Expired'].includes(i.state) && <Button variant="secondary" disabled={busy} onClick={() => void reissue(i)}>{t('Reissue activation link')}</Button>}</li>)}</ul>
  </CompanySection>
}
type Repo = { id: string; name: string; remote: string; versionToken: string }
function RepositoryRegistry({ company, projects }: { company: Company; projects: Project[] }) {
  const state = useLoad(() => all<Repo>(`organizations/${company.id}/repositories`), company.id)
  const [error, setError] = useState(''), [busy, setBusy] = useState(false)
  async function save(e: FormEvent<HTMLFormElement>) {
    e.preventDefault(); const form = e.currentTarget; setBusy(true); setError('')
    try { await companySend(`/api/v1/organizations/${company.id}/repositories`, formValues(form)); form.reset(); state.reload() } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  return <><GitLabImport company={company.id} projects={projects} onImported={state.reload} /><CompanySection title="Repository registry"><p>{t('Links register metadata. Repository access remains denied until external permissions are verified.')}</p><form className="company-form" onSubmit={e => void save(e)}><fieldset disabled={busy}><CompanyField label="Repository name" name="name" /><CompanyField label="HTTPS or SSH remote" name="remote" maxLength={2048} /><Button type="submit">{t('Register repository')}</Button></fieldset></form><CompanyNotice error={error || state.error} /><ul className="company-rows">{state.data?.map(r => <li key={r.id}><strong>{r.name}</strong><span>{r.remote}</span></li>)}</ul></CompanySection></>
}
