import { useRef, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { useAccount } from '../auth/AccountContext'
import { request } from '../api'
import { useLoad } from '../learning/useLoad'
import { all } from '../learning/api'
import { t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { CompanyField, CompanyNotice, CompanySection, Delivery } from './CompanyControls'
import { companySend, formValues, roleLabels, type Company, type Project, type Employee, type Invitation } from './company-api'
import { PrivateRecoveryPanel } from './CompanyOnboarding'
import './work.css'

export function WorkPage() {
  useLocale()
  const account = useAccount()
  const [selected, setSelected] = useState(''), [tab, setTab] = useState('projects')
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
    {company.isManager && <nav className="company-tabs" aria-label={t('Company management')}>{['projects', 'employees', 'repositories'].map(value => <Button key={value} variant={tab === value ? 'default' : 'secondary'} aria-pressed={tab === value} onClick={() => { setTab(value); setSelected('') }}>{t({ projects: 'Projects', employees: 'Employees', repositories: 'Repository registry' }[value])}</Button>)}</nav>}
    {tab === 'employees' ? <Employees company={company} /> : tab === 'repositories' ? <RepositoryRegistry company={company} /> : <>
    <section className="work-projects" aria-labelledby="work-projects-title">
      <h2 id="work-projects-title">{t('Projects')}</h2>
      {projects.length ? <ul className="work-project-list">{projects.map(project => <li key={project.id}>
        <div><h3><button className="company-project-link" aria-expanded={selected === project.id} onClick={() => setSelected(selected === project.id ? '' : project.id)}>{project.name}</button></h3>{project.summary && <p>{project.summary}</p>}</div>
        {project.role && <span className="work-project-role">{t(roleLabels[project.role])}</span>}
      </li>)}</ul> : <p>{t('No projects assigned.')}</p>}
    </section>
    {selected && <ProjectManagement key={selected} company={company} projectId={selected} changed={state.reload} left={() => { setSelected(''); state.reload() }} />}
    {company.isManager && <CompanySection title="Create project"><form className="company-form" onSubmit={e => void create(e)}><fieldset disabled={busy}><CompanyField label="Project name" name="name" /><CompanyField label="Project summary" name="summary" maxLength={2000} required={false} /><Button type="submit">{t('Create project')}</Button></fieldset></form><CompanyNotice error={error} /></CompanySection>}
    </>}
  </div>
}

function Employees({ company }: { company: Company }) {
  const state = useLoad(async () => ({ people: await all<Employee>(`organizations/${company.id}/employees`), invitations: await request<Invitation[]>(`/api/v1/organizations/${company.id}/invitations`, undefined, true) }), company.id)
  const [error, setError] = useState(''), [busy, setBusy] = useState(false)
  async function provision(e: FormEvent<HTMLFormElement>) {
    e.preventDefault(); setBusy(true); setError('')
    const form = e.currentTarget
    try { await companySend(`/api/v1/organizations/${company.id}/invitations`, formValues(form)); form.reset(); state.reload() } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  async function reissue(i: Invitation) {
    setBusy(true); setError(''); try { await companySend(`/api/v1/organizations/${company.id}/invitations/${i.id}/reissue`, {}, i.versionToken); state.reload() } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  return <CompanySection title="Employees"><form className="company-form" onSubmit={e => void provision(e)}><fieldset disabled={busy}><CompanyField label="Employee name" name="displayName" /><CompanyField label="Employee email" name="email" type="email" maxLength={256} /><p>{t('An existing Personal account receives an invitation. Approved company domains enroll verified accounts automatically.')}</p><Button type="submit">{t('Add employee')}</Button></fieldset></form><CompanyNotice error={error || state.error} />
    <ul className="company-rows">{state.data?.people.map(p => <li key={p.id}><strong>{p.displayName}</strong><span>{p.email}</span></li>)}</ul>
    <h3>{t('Invitations and activation')}</h3>{state.data?.invitations.length === 0 && <p>{t('No invitations yet.')}</p>}
    <ul className="company-rows">{state.data?.invitations.map(i => <li key={i.id}><strong>{i.displayName}</strong><span>{i.email}</span><span>{t(i.state)}</span>{['Pending', 'Expired'].includes(i.state) && <Delivery value={i} />}{['Pending', 'Expired'].includes(i.state) && <Button variant="secondary" disabled={busy} onClick={() => void reissue(i)}>{t('Reissue activation link')}</Button>}</li>)}</ul>
  </CompanySection>
}
type Member = { id: string; displayName: string; role: keyof typeof roleLabels }
type Repo = { id: string; name: string; remote: string; versionToken: string }
function ProjectManagement({ company, projectId, changed, left }: { company: Company; projectId: string; changed: () => void; left: () => void }) {
  const account = useAccount(), base = `/api/v1/organizations/${company.id}/projects/${projectId}`
  const state = useLoad(async () => {
    const project = await request<Project>(base, undefined, true), manage = company.isManager || project.role === 'Lead'
    return { project, manage, members: manage ? await all<Member>(`${base.slice(8)}/members`) : [], employees: manage ? await all<Employee>(`organizations/${company.id}/employees?project=${projectId}`) : [], links: manage ? await all<Repo>(`organizations/${company.id}/projects/${projectId}/repository-links`) : [], repos: company.isManager ? await all<Repo>(`organizations/${company.id}/repositories`) : [], accessible: await all<Repo>(`${base.slice(8)}/repositories`) }
  }, projectId)
  const [busy, setBusy] = useState(false), [error, setError] = useState(''), [status, setStatus] = useState(''), [leaving, setLeaving] = useState(false)
  const newestVersion = useRef<string | undefined>(undefined)
  async function mutate(path: string, body: unknown, method = 'PUT', leave = false, message = 'Project saved.') {
    if (!state.data) return; setBusy(true); setError(''); setStatus('')
    try { const updated = await companySend<Project>(base + path, body, newestVersion.current ?? state.data.project.versionToken, method); newestVersion.current = updated.versionToken; changed(); if (leave) left(); else { state.reload(); setStatus(message) } }
    catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  if (!state.data) return <section><CompanyNotice error={state.error} /><p role="status">{t('Loading project…')}</p></section>
  const { project, manage, members, employees, links, repos, accessible } = state.data
  const leads = members.filter(m => m.role === 'Lead').length
  const repositoryMembers = members.filter(m => m.role !== 'Observer')
  return <CompanySection title="Project details"><h3>{project.name}</h3><CompanyNotice error={error || state.error} status={status} /><Button variant="ghost" disabled={busy} onClick={() => { newestVersion.current = undefined; setError(''); state.reload() }}>{t('Refresh project')}</Button>
    {manage && <>
      <form className="company-form" key={project.versionToken} onSubmit={e => { e.preventDefault(); void mutate('', formValues(e.currentTarget)) }}><fieldset disabled={busy}><CompanyField label="Project name" name="name" value={project.name} /><CompanyField label="Project summary" name="summary" value={project.summary} maxLength={2000} required={false} /><Button type="submit">{t('Save project')}</Button></fieldset></form>
      <h3>{t('Direct project assignments')}</h3>
      {leads === 0 && <p role="status">{t('This project has no leads. The organization manager can appoint a lead.')}</p>}
      <ul className="company-rows">{members.map(m => <li key={m.id}><strong>{m.displayName}</strong><form className="company-inline" onSubmit={e => { e.preventDefault(); void mutate(`/members/${m.id}`, { role: new FormData(e.currentTarget).get('role') }) }}><label className="field"><span>{t('Project role')}</span><select aria-label={t('Project role')} name="role" defaultValue={m.role} key={m.role} disabled={busy}>{Object.entries(roleLabels).map(([v, label]) => <option key={v} value={v}>{t(label)}</option>)}</select></label><Button variant="secondary" type="submit" disabled={busy}>{t('Save role')}</Button></form><Button variant="ghost" disabled={busy} onClick={() => void mutate(`/members/${m.id}`, undefined, 'DELETE', m.id === account.id && !company.isManager)}>{t('Remove from project')}</Button></li>)}</ul>
      <form className="company-form" onSubmit={e => { e.preventDefault(); const data = new FormData(e.currentTarget); void mutate(`/members/${data.get('owner')}`, { role: data.get('role') }) }}><fieldset disabled={busy || employees.length === 0}>
        <label className="field"><span>{t('Employee')}</span><select aria-label={t('Employee')} name="owner" required>{employees.filter(p => !members.some(m => m.id === p.id)).map(p => <option value={p.id} key={p.id}>{p.displayName} · {p.email}</option>)}</select></label><label className="field"><span>{t('Project role')}</span><select aria-label={t('Project role')} name="role" defaultValue="Developer">{Object.entries(roleLabels).map(([v, label]) => <option value={v} key={v}>{t(label)}</option>)}</select></label><Button type="submit">{t('Assign to project')}</Button></fieldset></form>
      <p>{t('Several leads are allowed. To replace a lead, appoint another lead, then remove the former lead or let them leave.')}</p>
      <h3>{t('Linked repositories')}</h3><p>{t('Links register metadata. Repository access remains denied until external permissions are verified.')}</p>
      <ul className="company-rows">{links.map(r => <li key={r.id}><span>{r.name}</span><Button variant="secondary" disabled={busy} onClick={() => void mutate(`/repository-links/${r.id}`, undefined, 'DELETE')}>{t('Unlink repository')}</Button></li>)}</ul>
      {company.isManager && repos.some(r => !links.some(l => l.id === r.id)) && <form className="company-inline" onSubmit={e => { e.preventDefault(); void mutate(`/repository-links/${new FormData(e.currentTarget).get('repository')}`, {}) }}><label className="field"><span>{t('Registered repository')}</span><select aria-label={t('Registered repository')} name="repository" disabled={busy}>{repos.filter(r => !links.some(l => l.id === r.id)).map(r => <option value={r.id} key={r.id}>{r.name}</option>)}</select></label><Button type="submit" disabled={busy}>{t('Link repository')}</Button></form>}
      <h3>{t('Repository access')}</h3>
      <p>{t('Access requires a connected GitLab identity with verified repository permissions. Observers cannot receive repository access.')}</p>
      <form className="company-form" onSubmit={e => { e.preventDefault(); const data = new FormData(e.currentTarget); void mutate(`/repositories/${data.get('repository')}/members/${data.get('owner')}`, {}, 'PUT', false, 'Repository access granted.') }}><fieldset disabled={busy || !links.length || !repositoryMembers.length}>
        <label className="field"><span>{t('Linked repository')}</span><select aria-label={t('Linked repository')} name="repository" required>{links.map(r => <option key={r.id} value={r.id}>{r.name}</option>)}</select></label>
        <label className="field"><span>{t('Project member')}</span><select aria-label={t('Project member')} name="owner" required>{repositoryMembers.map(m => <option key={m.id} value={m.id}>{m.displayName}</option>)}</select></label>
        <Button type="submit">{t('Grant repository access')}</Button>
      </fieldset></form>
    </>}
    <h3>{t('Repositories available to this account')}</h3>
    {accessible.length ? <ul className="company-rows">{accessible.map(r => <li key={r.id}><strong>{r.name}</strong><span>{r.remote}</span></li>)}</ul> : <p>{t('No repositories are available to this account.')}</p>}
    {project.role && <div className="company-leave">{leaving ? <><p>{t('Leaving removes your project access. If no leads remain, only the organization manager can appoint a lead.')}</p><Button disabled={busy} onClick={() => void mutate(`/members/${account.id}`, undefined, 'DELETE', true)}>{t('Confirm leave project')}</Button><Button variant="ghost" onClick={() => setLeaving(false)}>{t('Cancel')}</Button></> : <Button variant="secondary" onClick={() => setLeaving(true)}>{t('Leave project')}</Button>}</div>}
  </CompanySection>
}
function RepositoryRegistry({ company }: { company: Company }) {
  const state = useLoad(() => all<Repo>(`organizations/${company.id}/repositories`), company.id)
  const [error, setError] = useState(''), [busy, setBusy] = useState(false)
  async function save(e: FormEvent<HTMLFormElement>) {
    e.preventDefault(); const form = e.currentTarget; setBusy(true); setError('')
    try { await companySend(`/api/v1/organizations/${company.id}/repositories`, formValues(form)); form.reset(); state.reload() } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  return <CompanySection title="Repository registry"><p>{t('Links register metadata. Repository access remains denied until external permissions are verified.')}</p><form className="company-form" onSubmit={e => void save(e)}><fieldset disabled={busy}><CompanyField label="Repository name" name="name" /><CompanyField label="HTTPS or SSH remote" name="remote" maxLength={2048} /><Button type="submit">{t('Register repository')}</Button></fieldset></form><CompanyNotice error={error || state.error} /><ul className="company-rows">{state.data?.map(r => <li key={r.id}><strong>{r.name}</strong><span>{r.remote}</span></li>)}</ul></CompanySection>
}
