import { Dialog, DialogContent, DialogHeader, DialogTitle, DialogDescription, DialogFooter } from '../components/ui/dialog'
import { enRu, feedback, feedbackError } from '../work/ConsoleFeedbackV2'
import { RefreshCw, UsersRound, GitBranch, UserMinus } from 'lucide-react'
import './project-v2.css'
import './project-team.css'
import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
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

export function ProjectManagement({ company, projectId, section, changed, left, operational=false }: {
  operational?:boolean; company: Company; projectId: string; section: 'reviews' | 'team' | 'repositories' | 'general'; changed: () => void; left: () => void
}) {
  useLocale()
  const account = useAccount(), base = `/api/v1/organizations/${company.id}/projects/${projectId}`
  const load = useCallback(async () => {
    const [project, currentCompany] = await Promise.all([
      request<Project>(base, undefined, true), request<Company>('/api/v1/organizations/current', undefined, true),
    ])
    const manage = currentCompany.id === company.id && (currentCompany.isManager || project.role === 'Lead')
    const [members, employees] = manage && section === 'team' ? await Promise.all([
      all<Member>(`${base.slice(8)}/members`), operational?Promise.resolve([]):all<Employee>(`organizations/${company.id}/employees?project=${projectId}`),
    ]) : [[], []]
    const [accessible, links, options] = section === 'repositories' ? await Promise.all([
      all<Repo>(`${base.slice(8)}/repositories`),
      manage && !operational ? all<RepositoryLink>(`${base.slice(8)}/repository-links`) : [],
      manage && !operational ? all<RepositoryLink>(`${base.slice(8)}/repository-options`) : [],
    ]) : [[], [], []]
    const access: RepositoryAccessData[] = []
    for (const repository of links) access.push({ repository, members: await all<RepositoryAccessRow>(`${base.slice(8)}/repositories/${repository.id}/access`) })
    // Confirm authority again after roster requests; a demoted lead gets a fresh safe view.
    const latest = await request<Project>(base, undefined, true)
    if (latest.versionToken !== project.versionToken) throw new Error('Project changed during loading.')
    return { project, manager: currentCompany.isManager, manage, accessible, members, employees, links, options, access }
  }, [base, company.id, projectId, section, operational])
  const state = useLiveProject(load, `${account.id}:${base}:${section}`)
  const [mutating, setMutating] = useState(false), [error, setError] = useState('')
  const [leaving, setLeaving] = useState(false), [unlinking, setUnlinking] = useState('')
  const [removing,setRemoving]=useState<Member|null>(null)
  const [drafts,setDrafts]=useState<Record<string,{base:string;value:string}>>({})
  const rosterHeading=useRef<HTMLHeadingElement>(null), removeTrigger=useRef<HTMLButtonElement|null>(null), removed=useRef(false)
  const cancelRemove=useRef<HTMLButtonElement>(null)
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
    if (!state.data || busy) return false
    setMutating(true); setError('')
    try {
      await companySend<Project>(base + path, body, state.data.project.versionToken, method)
      changed()
      feedback(t(message)); if (leave) left()
      else { state.reload(); setUnlinking('') }
      return true
    } catch (failure) {
      const detail = failure instanceof ApiError && [412, 428].includes(failure.status)
        ? 'Project changed. Review the current data before trying again.'
        : failure instanceof ApiError && failure.status < 500 ? failure.message
          : 'Could not confirm the change. Review the refreshed project before trying again.'
      setError(detail); feedbackError(t(detail))
      state.reload(); changed(); return false
    } finally { setMutating(false) }
  }
  const title = section === 'general' ? enRu('Project details','Сведения о проекте') : section === 'team' ? 'Team' : section === 'repositories' ? 'Repositories' : 'Review settings'
  if (!state.data) return <CompanySection title={title}><CompanyNotice error={state.error} />
    {state.checking ? <p role="status">{t('Loading project…')}</p> : <Button variant="secondary" onClick={state.reload}>{t('Refresh project')}</Button>}
  </CompanySection>
  const { project, manager, manage, members, employees, links, options, access, accessible } = state.data
  const availableOptions = options.filter(repository => !links.some(link => link.id === repository.id))
  const visibleRepositories = accessible.filter(repository => !repository.permissionExpiresAt || new Date(repository.permissionExpiresAt).getTime() > Date.now())
  const leads = members.filter(member => member.role === 'Lead').length
  function saveProject(event: FormEvent<HTMLFormElement>) { event.preventDefault(); void mutate('', formValues(event.currentTarget)) }
  return <section className="project-v2-management" aria-labelledby="project-v2-management-title">
    <header className="project-v2-toolbar">
      <h2 id="project-v2-management-title">{t(title)}</h2>
      <Button variant="ghost" disabled={busy} onClick={() => { setError(''); state.reload() }}><RefreshCw size={16} aria-hidden="true" />{t('Refresh project')}</Button>
    </header>
    <CompanyNotice error={error} />
    {state.checking && <p role="status">{t('Checking project access…')}</p>}
    {section === 'reviews' && <ProjectReviewRules base={base} manage={manage} disabled={busy} onSaved={() => { state.reload(); changed() }} />}
    {section === 'team' && !manage && project.role && <div className="project-v2-personal-role">
      <UsersRound size={19} aria-hidden="true" />
      <dl><dt>{t('Project role')}</dt><dd>{t(roleLabels[project.role])}</dd></dl>
    </div>}
    {section==='team' && operational && manage && <div className="team-assignment-roster"><h3>{t('Direct project assignments')}</h3><ul>{members.map(member=><li key={member.id}><strong>{member.displayName}</strong><span>{t(roleLabels[member.role])}</span></li>)}</ul></div>}
    {section === 'general' && manage && !operational && <>      <form className="company-form" key={project.versionToken} onSubmit={saveProject}><fieldset disabled={busy}>
        <CompanyField label="Project name" name="name" value={project.name} /><CompanyField label="Project summary" name="summary" value={project.summary} maxLength={2000} required={false} />
        <Button type="submit">{t('Save project')}</Button>
      </fieldset></form></>}
    {section === 'team' && !operational && manage && <div className="project-v2-stack">

      <h3 tabIndex={-1} ref={rosterHeading} className="project-v2-subheading"><UsersRound size={18} aria-hidden="true" />{t('Direct project assignments')}</h3>
      {leads === 0 && <p role="status">{t('This project has no leads. The organization manager can appoint a lead.')}</p>}
      <div className="team-assignment-roster">
        <div className="team-row-header" aria-hidden="true"><span>{t('Employee')}</span><span>{t('Project role')}</span></div>
        <ul aria-label={t('Direct project assignments')}>{members.map(member => <li key={member.id}>
          <strong className="team-member-name">{member.displayName}</strong>
          <form aria-label={member.displayName} onSubmit={event => { event.preventDefault(); void mutate(`/members/${member.id}`, { role: new FormData(event.currentTarget).get('role') }, 'PUT', false, enRu('Project role saved.','Роль в проекте сохранена.')) }}>
            <select aria-label={t('Project role') + ': ' + member.displayName} name="role" value={drafts[member.id]?.base===member.role?drafts[member.id].value:member.role} onChange={event=>setDrafts({...drafts,[member.id]:{base:member.role,value:event.target.value}})} disabled={busy}>
              {Object.entries(roleLabels).map(([value,label]) => <option key={value} value={value}>{t(label)}</option>)}
            </select>
            <Button variant="secondary" size="sm" type="submit" disabled={busy || drafts[member.id]?.base!==member.role || drafts[member.id].value===member.role}>{t('Save role')}</Button>
          </form>
          <Button className="team-remove" variant="ghost" size="icon" aria-label={t('Remove from project') + ': ' + member.displayName} title={t('Remove from project')} disabled={busy} onClick={event=>{removeTrigger.current=event.currentTarget;removed.current=false;setRemoving(member)}}><UserMinus size={16} aria-hidden="true"/></Button>
        </li>)}</ul>
        <Dialog open={!!removing} onOpenChange={open=>{if(!open&&!mutating)setRemoving(null)}}>
          <DialogContent initialFocus={cancelRemove} finalFocus={()=>removed.current?rosterHeading.current:removeTrigger.current}>
            <DialogHeader><DialogTitle>{t('Remove from project')}: {removing?.displayName}</DialogTitle><DialogDescription>{project.name}</DialogDescription></DialogHeader>
            <DialogFooter><Button ref={cancelRemove} variant="outline" disabled={mutating} onClick={()=>setRemoving(null)}>{t('Cancel')}</Button>
              <Button variant="destructive" disabled={!removing || busy} onClick={async()=>{if(!removing)return
                if(await mutate(`/members/${removing.id}`,undefined,'DELETE',removing.id===account.id&&!manager,enRu('Member removed from project.','Сотрудник удалён из проекта.'))){removed.current=true;setRemoving(null)}
              }}>{t('Remove from project')}</Button></DialogFooter>
          </DialogContent>
        </Dialog>
      </div>
      <form className="company-form" onSubmit={event => { event.preventDefault(); const fields = new FormData(event.currentTarget); void mutate(`/members/${fields.get('owner')}`, { role: fields.get('role') }, 'PUT', false, enRu('Member assigned to project.','Сотрудник назначен в проект.')) }}><fieldset disabled={busy || !employees.some(person => !members.some(member => member.id === person.id))}>
        <label className="field"><span>{t('Employee')}</span><select aria-label={t('Employee')} name="owner" required>
          {employees.filter(person => !members.some(member => member.id === person.id)).map(person => <option value={person.id} key={person.id}>{person.displayName} · {person.email}</option>)}
        </select></label>
        <label className="field"><span>{t('Project role')}</span><select aria-label={t('Project role')} name="role" defaultValue="Developer">
          {Object.entries(roleLabels).map(([value, label]) => <option value={value} key={value}>{t(label)}</option>)}
        </select></label><Button type="submit">{t('Assign to project')}</Button>
      </fieldset></form>
      
    </div>}
    {section === 'repositories' && <div className="project-v2-stack">{manage && !operational && <>
      <h3 className="project-v2-subheading"><GitBranch size={18} aria-hidden="true" />{t('Linked repositories')}</h3>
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
      <RepositoryAccess repositories={access} busy={busy} change={(path, body, method, message) => mutate(path, body, method, false, message).then(()=>undefined)} />
    </>}
    <h3>{t('Repositories available to this account')}</h3>
    {state.checking ? <p>{t('Checking project access…')}</p> : visibleRepositories.length ? <ul className="company-rows">{visibleRepositories.map(repository => <li key={repository.id}><strong>{repository.name}</strong><span>{repository.remote}</span></li>)}</ul> : <p>{t('No repositories are available to this account.')}</p>}
    </div>}
    {section === 'team' && project.role && <div className="company-leave">{leaving ? <><p>{t('Leaving removes your project access. If no leads remain, only the organization manager can appoint a lead.')}</p>
      <Button disabled={busy} onClick={() => void mutate(`/members/${account.id}`, undefined, 'DELETE', true)}>{t('Confirm leave project')}</Button>
      <Button variant="ghost" disabled={busy} onClick={() => setLeaving(false)}>{t('Cancel')}</Button>
    </> : <Button variant="secondary" disabled={busy} onClick={() => setLeaving(true)}>{t('Leave project')}</Button>}</div>}
  </section>
}
