import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { useAccount } from '../auth/AccountContext'
import { ApiError, request } from '../api'
import { all } from '../learning/api'
import { t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { CompanyField, CompanyNotice, CompanySection } from './CompanyControls'
import { companySend, formValues, roleLabels, type Company, type Project, type Employee } from './company-api'
import { RepositoryAccess, type RepositoryAccessData, type RepositoryAccessRow, type RepositoryLink } from './RepositoryAccess'
import { useLiveProject } from './useLiveProject'
import { ProjectReviewRules } from './ProjectReviewRules'

type Member = { id: string; displayName: string; role: keyof typeof roleLabels }
type Repo = { id: string; name: string; remote: string; permissionExpiresAt?: string | null }

export function ProjectManagement({ company, projectId, section, changed, left }: {
  company: Company; projectId: string; section: 'reviews' | 'team' | 'repositories'; changed: () => void; left: () => void
}) {
  useLocale()
  const account = useAccount(), base = `/api/v1/organizations/${company.id}/projects/${projectId}`
  const load = useCallback(async () => {
    const [project, currentCompany] = await Promise.all([
      request<Project>(base, undefined, true), request<Company>('/api/v1/organizations/current', undefined, true),
    ])
    const manage = currentCompany.id === company.id && (currentCompany.isManager || project.role === 'Lead')
    const [members, employees] = manage && section === 'team' ? await Promise.all([
      all<Member>(`${base.slice(8)}/members`), all<Employee>(`organizations/${company.id}/employees?project=${projectId}`),
    ]) : [[], []]
    const [accessible, links, options] = section === 'repositories' ? await Promise.all([
      all<Repo>(`${base.slice(8)}/repositories`),
      manage ? all<RepositoryLink>(`${base.slice(8)}/repository-links`) : [],
      manage ? all<RepositoryLink>(`${base.slice(8)}/repository-options`) : [],
    ]) : [[], [], []]
    const access: RepositoryAccessData[] = []
    for (const repository of links) access.push({ repository, members: await all<RepositoryAccessRow>(`${base.slice(8)}/repositories/${repository.id}/access`) })
    // Confirm authority again after roster requests; a demoted lead gets a fresh safe view.
    const latest = await request<Project>(base, undefined, true)
    if (latest.versionToken !== project.versionToken) throw new Error('Project changed during loading.')
    return { project, manager: currentCompany.isManager, manage, accessible, members, employees, links, options, access }
  }, [base, company.id, projectId, section])
  const state = useLiveProject(load, `${account.id}:${base}:${section}`)
  const [mutating, setMutating] = useState(false), [error, setError] = useState(''), [status, setStatus] = useState('')
  const [leaving, setLeaving] = useState(false), [unlinking, setUnlinking] = useState('')
  const busy = mutating || state.checking
  useEffect(() => {
    if (section !== 'repositories' || !state.data || state.checking || mutating) return
    const expiries = [...state.data.accessible.map(repository => repository.permissionExpiresAt),
      ...state.data.access.flatMap(value => value.members.map(member => member.permission.expiresAt))]
      .filter((time): time is string => !!time).map(time => new Date(time).getTime()).filter(time => time > Date.now())
    const delay = Math.min(30_000, ...expiries.map(time => Math.max(1, time - Date.now())))
    const timer = window.setTimeout(() => { if (!document.hidden) state.reload() }, delay)
    return () => window.clearTimeout(timer)
  }, [state.data, state.checking, state.reload, mutating, section])

  async function mutate(path: string, body: unknown, method = 'PUT', leave = false, message = 'Project saved.') {
    if (!state.data || busy) return
    setMutating(true); setError(''); setStatus('')
    try {
      await companySend<Project>(base + path, body, state.data.project.versionToken, method)
      changed()
      if (leave) left()
      else { state.reload(); setStatus(message); setUnlinking('') }
    } catch (failure) {
      setError(failure instanceof ApiError && [412, 428].includes(failure.status)
        ? 'Project changed. Review the current data before trying again.'
        : failure instanceof ApiError && failure.status < 500 ? failure.message
          : 'Could not confirm the change. Review the refreshed project before trying again.')
      state.reload(); changed()
    } finally { setMutating(false) }
  }
  const title = section === 'team' ? 'Team' : section === 'repositories' ? 'Repositories' : 'Review settings'
  if (!state.data) return <CompanySection title={title}><CompanyNotice error={state.error} />
    {state.checking ? <p role="status">{t('Loading project…')}</p> : <Button variant="secondary" onClick={state.reload}>{t('Refresh project')}</Button>}
  </CompanySection>
  const { project, manager, manage, members, employees, links, options, access, accessible } = state.data
  const availableOptions = options.filter(repository => !links.some(link => link.id === repository.id))
  const visibleRepositories = accessible.filter(repository => !repository.permissionExpiresAt || new Date(repository.permissionExpiresAt).getTime() > Date.now())
  const leads = members.filter(member => member.role === 'Lead').length
  function saveProject(event: FormEvent<HTMLFormElement>) { event.preventDefault(); void mutate('', formValues(event.currentTarget)) }
  return <CompanySection title={title}>
    <CompanyNotice error={error} status={status} />
    <Button variant="ghost" disabled={busy} onClick={() => { setError(''); state.reload() }}>{t('Refresh project')}</Button>
    {state.checking && <p role="status">{t('Checking project access…')}</p>}
    {section === 'reviews' && <ProjectReviewRules base={base} manage={manage} disabled={busy} onSaved={() => { state.reload(); changed() }} />}
    {section === 'team' && manage && <>
      <form className="company-form" key={project.versionToken} onSubmit={saveProject}><fieldset disabled={busy}>
        <CompanyField label="Project name" name="name" value={project.name} /><CompanyField label="Project summary" name="summary" value={project.summary} maxLength={2000} required={false} />
        <Button type="submit">{t('Save project')}</Button>
      </fieldset></form>
      <h3>{t('Direct project assignments')}</h3>
      {leads === 0 && <p role="status">{t('This project has no leads. The organization manager can appoint a lead.')}</p>}
      <ul className="company-rows">{members.map(member => <li key={member.id}><strong>{member.displayName}</strong>
        <form className="company-inline" onSubmit={event => { event.preventDefault(); void mutate(`/members/${member.id}`, { role: new FormData(event.currentTarget).get('role') }) }}>
          <label className="field"><span>{t('Project role')}</span><select aria-label={t('Project role')} name="role" defaultValue={member.role} key={member.role} disabled={busy}>
            {Object.entries(roleLabels).map(([value, label]) => <option key={value} value={value}>{t(label)}</option>)}
          </select></label><Button variant="secondary" type="submit" disabled={busy}>{t('Save role')}</Button>
        </form>
        <Button variant="ghost" disabled={busy} onClick={() => void mutate(`/members/${member.id}`, undefined, 'DELETE', member.id === account.id && !manager)}>{t('Remove from project')}</Button>
      </li>)}</ul>
      <form className="company-form" onSubmit={event => { event.preventDefault(); const fields = new FormData(event.currentTarget); void mutate(`/members/${fields.get('owner')}`, { role: fields.get('role') }) }}><fieldset disabled={busy || !employees.some(person => !members.some(member => member.id === person.id))}>
        <label className="field"><span>{t('Employee')}</span><select aria-label={t('Employee')} name="owner" required>
          {employees.filter(person => !members.some(member => member.id === person.id)).map(person => <option value={person.id} key={person.id}>{person.displayName} · {person.email}</option>)}
        </select></label>
        <label className="field"><span>{t('Project role')}</span><select aria-label={t('Project role')} name="role" defaultValue="Developer">
          {Object.entries(roleLabels).map(([value, label]) => <option value={value} key={value}>{t(label)}</option>)}
        </select></label><Button type="submit">{t('Assign to project')}</Button>
      </fieldset></form>
      <p>{t('Several leads are allowed. To replace a lead, appoint another lead, then remove the former lead or let them leave.')}</p>
    </>}
    {section === 'repositories' && <>{manage && <>
      <h3>{t('Linked repositories')}</h3><p>{t('Links register metadata. Repository access remains denied until external permissions are verified.')}</p>
      {links.length ? <ul className="company-rows">{links.map(repository => <li key={repository.id}><strong>{repository.name}</strong>
        {unlinking === repository.id ? <><p>{t('Unlinking removes repository assignments in this project.')}</p>
          <Button variant="outline" disabled={busy} onClick={() => void mutate(`/repository-links/${repository.id}`, undefined, 'DELETE', false, 'Repository unlinked.')}>{t('Confirm unlink repository')}</Button>
          <Button variant="ghost" disabled={busy} onClick={() => setUnlinking('')}>{t('Cancel')}</Button></> :
          <Button variant="secondary" disabled={busy} onClick={() => setUnlinking(repository.id)}>{t('Unlink repository')}</Button>}
      </li>)}</ul> : <p>{t('No linked repositories.')}</p>}
      {availableOptions.length > 0 && <form className="company-inline" onSubmit={event => { event.preventDefault(); void mutate(`/repository-links/${new FormData(event.currentTarget).get('repository')}`, {}, 'PUT', false, 'Repository linked.') }}>
        <label className="field"><span>{t('Registered repository')}</span><select aria-label={t('Registered repository')} name="repository" disabled={busy}>
          {availableOptions.map(repository => <option value={repository.id} key={repository.id}>{repository.name}</option>)}
        </select></label><Button type="submit" disabled={busy}>{t('Link repository')}</Button>
      </form>}
      {options.length === 0 && (manager ? <p>{t('No registered repositories.')} <Link to="/work?section=integrations&integration=gitlab">{t('Import or register a repository')}</Link></p>
        : <p>{t('No registered repositories. Contact the organization manager.')}</p>)}
      <RepositoryAccess repositories={access} busy={busy} change={(path, body, method, message) => mutate(path, body, method, false, message)} />
    </>}
    <h3>{t('Repositories available to this account')}</h3>
    {state.checking ? <p>{t('Checking project access…')}</p> : visibleRepositories.length ? <ul className="company-rows">{visibleRepositories.map(repository => <li key={repository.id}><strong>{repository.name}</strong><span>{repository.remote}</span></li>)}</ul> : <p>{t('No repositories are available to this account.')}</p>}
    </>}
    {section === 'team' && project.role && <div className="company-leave">{leaving ? <><p>{t('Leaving removes your project access. If no leads remain, only the organization manager can appoint a lead.')}</p>
      <Button disabled={busy} onClick={() => void mutate(`/members/${account.id}`, undefined, 'DELETE', true)}>{t('Confirm leave project')}</Button>
      <Button variant="ghost" disabled={busy} onClick={() => setLeaving(false)}>{t('Cancel')}</Button>
    </> : <Button variant="secondary" disabled={busy} onClick={() => setLeaving(true)}>{t('Leave project')}</Button>}</div>}
  </CompanySection>
}
