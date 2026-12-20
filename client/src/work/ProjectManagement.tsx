import { ConfirmRemoval } from '../components/ConfirmRemoval'
import { LoadingState, Spinner } from '../components/ui/loading'
import { Dialog, DialogTrigger, DialogContent, DialogHeader, DialogTitle, DialogDescription, DialogFooter } from '../components/ui/dialog'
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
import { companySend, formValues, roleLabels, type Company, type Project } from './company-api'
import { RepositoryAccess, type RepositoryLink } from './RepositoryAccess'
import { useLiveProject } from './useLiveProject'
import { ProjectReviewRules } from './ProjectReviewRules'
import { AddProjectMember } from './AddProjectMember'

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
    const members = manage && section === 'team' ? await all<Member>(`${base.slice(8)}/members`) : []
    const [accessible, links, options] = section === 'repositories' ? await Promise.all([
      all<Repo>(`${base.slice(8)}/repositories`),
      manage && !operational ? all<RepositoryLink>(`${base.slice(8)}/repository-links`) : [],
      manage && !operational ? all<RepositoryLink>(`${base.slice(8)}/repository-options`) : [],
    ]) : [[], [], []]
    // Confirm authority again after roster requests; a demoted lead gets a fresh safe view.
    const latest = await request<Project>(base, undefined, true)
    if (latest.versionToken !== project.versionToken) throw new Error('Project changed during loading.')
    return { project, manager: currentCompany.isManager, manage, accessible, members, links, options }
  }, [base, company.id, projectId, section, operational])
  const state = useLiveProject(load, `${account.id}:${base}:${section}`)
  const [mutating, setMutating] = useState(false), [error, setError] = useState('')
  const [leaving, setLeaving] = useState(false)
  const linkedHeading = useRef<HTMLHeadingElement>(null)
  const [removing,setRemoving]=useState<Member|null>(null)
  const [drafts,setDrafts]=useState<Record<string,{base:string;value:string}>>({})
  const rosterHeading=useRef<HTMLHeadingElement>(null), removeTrigger=useRef<HTMLButtonElement|null>(null), removed=useRef(false)
  const cancelRemove=useRef<HTMLButtonElement>(null), cancelLeave=useRef<HTMLButtonElement>(null)
  const busy = mutating || state.checking
  useEffect(() => {
    if (section !== 'repositories' || !state.data || state.checking || mutating) return
    const expiries = state.data.accessible.map(repository => repository.permissionExpiresAt)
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
      else state.reload()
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
    {state.checking ? <LoadingState label={t('Loading project…')} /> : <Button variant="secondary" onClick={state.reload}>{t('Refresh project')}</Button>}
  </CompanySection>
  const { project, manager, manage, members, links, options, accessible } = state.data
  const availableOptions = options.filter(repository => !links.some(link => link.id === repository.id))
  const visibleRepositories = accessible.filter(repository => !repository.permissionExpiresAt || new Date(repository.permissionExpiresAt).getTime() > Date.now())
  const leads = members.filter(member => member.role === 'Lead').length
  function saveProject(event: FormEvent<HTMLFormElement>) { event.preventDefault(); void mutate('', formValues(event.currentTarget)) }
  return <section className="project-v2-management spp-enter" aria-labelledby="project-v2-management-title">
    <header className="project-v2-toolbar">
      <h2 id="project-v2-management-title">{t(title)}</h2>
      <div className="project-team-toolbar-actions">
        <Button variant="ghost" disabled={busy} aria-busy={state.checking} onClick={() => { setError(''); state.reload() }}>{state.checking ? <Spinner data-icon="inline-start" /> : <RefreshCw size={16} aria-hidden="true" />}{t('Refresh project')}</Button>
        {section === 'team' && manage && <AddProjectMember key={project.id} project={project} companyId={company.id}
          members={members} manager={manager} busy={busy} checking={state.checking} refresh={state.reload}
          assign={(owner, role) => mutate('/members/' + encodeURIComponent(owner), { role }, 'PUT', false, enRu('Member assigned to project.', 'Сотрудник назначен в проект.'))} />}
      </div>
    </header>
    <CompanyNotice error={error} />
    {section === 'reviews' && <ProjectReviewRules base={base} manage={manage} disabled={busy} onSaved={() => { state.reload(); changed() }} />}
    {section === 'team' && !manage && project.role && <div className="project-v2-personal-role">
      <UsersRound size={19} aria-hidden="true" />
      <dl><dt>{t('Project role')}</dt><dd>{t(roleLabels[project.role])}</dd></dl>
    </div>}
    {section === 'general' && manage && !operational && <>      <form className="company-form" key={project.versionToken} onSubmit={saveProject}><fieldset disabled={busy}>
        <CompanyField label="Project name" name="name" value={project.name} /><CompanyField label="Project summary" name="summary" value={project.summary} maxLength={2000} required={false} />
        <Button type="submit">{t('Save project')}</Button>
      </fieldset></form></>}
    {section === 'team' && manage && <div className="project-v2-stack">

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
          <Button className="team-remove" variant="destructive" size="icon" aria-label={t('Remove from project') + ': ' + member.displayName} title={t('Remove from project')} disabled={busy} onClick={event=>{removeTrigger.current=event.currentTarget;removed.current=false;setRemoving(member)}}><UserMinus size={16} aria-hidden="true"/></Button>
        </li>)}</ul>
        <Dialog open={!!removing} onOpenChange={open=>{if(!open&&!mutating)setRemoving(null)}}>
          <DialogContent showCloseButton={false} initialFocus={cancelRemove} finalFocus={()=>removed.current?rosterHeading.current:removeTrigger.current}>
            <DialogHeader><DialogTitle>{t('Remove from project')}: {removing?.displayName}</DialogTitle><DialogDescription>{project.name}. {enRu("This removes the member’s access through their project assignment.", "Участник потеряет доступ, полученный через назначение в проект.")}</DialogDescription></DialogHeader>
            <DialogFooter><Button ref={cancelRemove} variant="outline" disabled={mutating} onClick={()=>setRemoving(null)}>{t('Cancel')}</Button>
              <Button variant="destructive" disabled={!removing || busy} onClick={async()=>{if(!removing)return
                if(await mutate(`/members/${removing.id}`,undefined,'DELETE',removing.id===account.id&&!manager,enRu('Member removed from project.','Сотрудник удалён из проекта.'))){removed.current=true;setRemoving(null)}
              }}>{t('Remove from project')}</Button></DialogFooter>
          </DialogContent>
        </Dialog>
      </div>
    </div>}
    {section === 'repositories' && <div className="project-v2-stack">{manage && !operational && <>
      <h3 ref={linkedHeading} tabIndex={-1} className="project-v2-subheading"><GitBranch size={18} aria-hidden="true" />{t('Linked repositories')}</h3>
      {links.length ? <ul className="company-rows">{links.map(repository => <li key={repository.id}><strong>{repository.name}</strong>
        <ConfirmRemoval target={JSON.stringify([account.id, base, project.versionToken, repository.id])}
          disabled={busy} fallback={linkedHeading} trigger={t('Unlink repository')}
          title={t('Unlink {repository} from {project}?', { repository: repository.name, project: project.name })}
          description={t('Unlinking removes repository assignments in this project.')} confirm={t('Confirm unlink repository')}
          onConfirm={() => mutate(`/repository-links/${repository.id}`, undefined, 'DELETE', false, 'Repository unlinked.')} />
      </li>)}</ul> : <p>{t('No linked repositories.')}</p>}
      {availableOptions.length > 0 && <form className="company-inline" onSubmit={event => { event.preventDefault(); void mutate(`/repository-links/${new FormData(event.currentTarget).get('repository')}`, {}, 'PUT', false, 'Repository linked.') }}>
        <label className="field"><span>{t('Registered repository')}</span><select aria-label={t('Registered repository')} name="repository" disabled={busy}>
          {availableOptions.map(repository => <option value={repository.id} key={repository.id}>{repository.name}</option>)}
        </select></label><Button type="submit" disabled={busy}>{t('Link repository')}</Button>
      </form>}
      {options.length === 0 && (manager ? <p>{t('No registered repositories.')} <Link to="/settings?section=integrations&integration=gitlab">{t('Import or register a repository')}</Link></p>
        : <p>{t('No registered repositories. Contact the organization manager.')}</p>)}
      <RepositoryAccess repositories={links} project={project} companyId={company.id} manager={manager} checking={state.checking} busy={busy} change={(path, body, method, message) => mutate(path, body, method, false, message).then(()=>undefined)} />
    </>}
    <h3>{t('Repositories available to this account')}</h3>
    {state.checking ? <LoadingState label={t('Checking project access…')} /> : visibleRepositories.length ? <ul className="company-rows">{visibleRepositories.map(repository => <li key={repository.id}><strong>{repository.name}</strong><span>{repository.remote}</span></li>)}</ul> : <p>{t('No repositories are available to this account.')}</p>}
    </div>}
    {section === 'team' && project.role && <div className="company-leave">
      <Dialog open={leaving} onOpenChange={open => { if (!mutating) { if (open) setError(''); setLeaving(open) } }}>
        <DialogTrigger render={<Button variant="destructive" disabled={busy} />}>{t('Leave project')}</DialogTrigger>
        <DialogContent showCloseButton={false} initialFocus={cancelLeave}>
          <DialogHeader>
            <DialogTitle>{t('Leave project')}: {project.name}</DialogTitle>
            <DialogDescription>{t('Leaving removes your project access. If no leads remain, only the organization manager can appoint a lead.')}</DialogDescription>
          </DialogHeader>
          <CompanyNotice error={error} />
          <DialogFooter>
            <Button ref={cancelLeave} variant="outline" disabled={mutating} onClick={() => setLeaving(false)}>{t('Cancel')}</Button>
            <Button variant="destructive" disabled={busy} aria-busy={mutating} onClick={() => void mutate('/members/' + encodeURIComponent(account.id), undefined, 'DELETE', true)}>
              {mutating && <Spinner data-icon="inline-start" />}{t('Confirm leave project')}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>}
  </section>
}
