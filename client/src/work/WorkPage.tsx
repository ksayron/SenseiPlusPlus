import { useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { useAccount } from '../auth/AccountContext'
import { request } from '../api'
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
import { WorkReports } from './WorkReports'
import './work.css'

export function WorkPage() {
  useLocale()
  const account = useAccount()
  const [selected, setSelected] = useState(() => new URLSearchParams(location.search).get('project') ?? ''), [tab, setTab] = useState('projects')
  const [busy, setBusy] = useState(false), [error, setError] = useState('')
  const state = useLoad(async () => {
    const company = await request<Company>('/api/v1/organizations/current', undefined, true)
    const projects = await all<Project>(`organizations/${company.id}/projects`)
    return { company, projects }
  }, account.id)
  if (state.error) return <section className="work-page"><p role="alert">{t('Could not load company projects.')}</p><Button variant="secondary" onClick={state.reload}>{t('Try again')}</Button></section>
  if (!state.data) return <p role="status">{t('Loading projects…')}</p>
  const { company, projects } = state.data
  async function create(e: FormEvent<HTMLFormElement>) {
    e.preventDefault(); setBusy(true); setError('')
    try { const p = await companySend<Project>(`/api/v1/organizations/${company.id}/projects`, formValues(e.currentTarget)); setSelected(p.id); state.reload() }
    catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  return <div className="work-page">
    <section className="work-company"><h2>{company.name}</h2>{company.isManager && <p>{t('Organization manager')}</p>}<Link to="/company/invitations">{t('Company invitations')}</Link></section>
    <PrivateRecoveryPanel />
    {company.isManager && <KnowledgeTransferPolicy company={company.id} />}
    {company.isManager && <nav className="company-tabs" aria-label={t('Company management')}>{['projects', 'employees', 'repositories', 'model'].map(value => <Button key={value} variant={tab === value ? 'default' : 'secondary'} aria-pressed={tab === value} onClick={() => { setTab(value); setSelected('') }}>{t({ projects: 'Projects', employees: 'Employees', repositories: 'Repository registry', model: 'Model connection' }[value])}</Button>)}</nav>}
    {tab === 'model' && company.isManager ? <ModelConnectionSettings company={company.id} /> : tab === 'employees' ? <Employees company={company} /> : tab === 'repositories' ? <RepositoryRegistry company={company} /> : <>
    <section className="work-projects" aria-labelledby="work-projects-title">
      <h2 id="work-projects-title">{t('Projects')}</h2>
      {projects.length ? <ul className="work-project-list">{projects.map(project => <li key={project.id}>
        <div><h3><button className="company-project-link" aria-expanded={selected === project.id} onClick={() => setSelected(selected === project.id ? '' : project.id)}>{project.name}</button></h3>{project.summary && <p>{project.summary}</p>}</div>
        {project.role && <span className="work-project-role">{t(roleLabels[project.role])}</span>}
      </li>)}</ul> : <p>{t('No projects assigned.')}</p>}
    </section>
    {selected && projects.some(p => p.id === selected && p.role) && <WorkReports key={'reports-' + selected} company={company.id} project={selected} />}
    {selected && <ProjectManagement key={selected} company={company} projectId={selected} changed={state.reload} left={() => { setSelected(''); state.reload() }} />}
    {company.isManager && <CompanySection title="Create project"><form className="company-form" onSubmit={e => void create(e)}><fieldset disabled={busy}><CompanyField label="Project name" name="name" /><CompanyField label="Project summary" name="summary" maxLength={2000} required={false} /><Button type="submit">{t('Create project')}</Button></fieldset></form><CompanyNotice error={error} /></CompanySection>}
    </>}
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
function RepositoryRegistry({ company }: { company: Company }) {
  const state = useLoad(() => all<Repo>(`organizations/${company.id}/repositories`), company.id)
  const [error, setError] = useState(''), [busy, setBusy] = useState(false)
  async function save(e: FormEvent<HTMLFormElement>) {
    e.preventDefault(); const form = e.currentTarget; setBusy(true); setError('')
    try { await companySend(`/api/v1/organizations/${company.id}/repositories`, formValues(form)); form.reset(); state.reload() } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  return <CompanySection title="Repository registry"><p>{t('Links register metadata. Repository access remains denied until external permissions are verified.')}</p><form className="company-form" onSubmit={e => void save(e)}><fieldset disabled={busy}><CompanyField label="Repository name" name="name" /><CompanyField label="HTTPS or SSH remote" name="remote" maxLength={2048} /><Button type="submit">{t('Register repository')}</Button></fieldset></form><CompanyNotice error={error || state.error} /><ul className="company-rows">{state.data?.map(r => <li key={r.id}><strong>{r.name}</strong><span>{r.remote}</span></li>)}</ul></CompanySection>
}
