import { LoadingState, Spinner } from '../components/ui/loading'
import { feedback, feedbackError } from '../work/ConsoleFeedbackV2'
import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Link, Navigate, useNavigate, useSearchParams } from 'react-router-dom'
import { Building2, ChevronRight, CircleDot, GitPullRequest, LayoutGrid, Plus, ShieldCheck, Users, type LucideIcon } from 'lucide-react'
import { useAccount } from '../auth/AccountContext'
import { request } from '../api'
import { useLoad } from '../learning/useLoad'
import { all } from '../learning/api'
import { t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { Badge } from '../components/ui/badge'
import { Dialog, DialogContent, DialogHeader, DialogTitle, DialogDescription, DialogFooter, DialogTrigger } from '../components/ui/dialog'
import { CompanyField } from './CompanyControls'
import { companySend, formValues, roleLabels, type Company, type Project } from './company-api'
import { ProjectManagement } from './ProjectManagement'
import { PrivateRecoveryPanel } from './CompanyOnboarding'
import { PeopleV2 } from './OrganizationPanelsV2'
import { WorkIssues } from './WorkIssues'
import { WorkReports } from './WorkReports'
import { GitLabWorkDiscovery, ProjectsDirectoryV2 } from './GitLabWorkDiscovery'
import { enRu } from './ConsoleFeedbackV2'
import ProjectOverviewV2 from './ProjectOverviewV2'
import './work.css'
import './work-v2.css'

const projectHref = (project: string, section='overview') => '/work?' + new URLSearchParams({project,section})
type Nav = readonly [string, string, LucideIcon]
const projectSections: Nav[] = [['overview','Overview',LayoutGrid],['issues','Issues',CircleDot],['reviews','Reviews',GitPullRequest],['team','Team',Users]]
function ContextNav({ entries, active, to, name }: {entries: Nav[]; active:string;to:(key:string)=>string;name:string}) {
  return <nav className="v2-work-tabs" aria-label={t(name)}>{entries.map(([key,label,Icon])=><Link key={key} aria-current={active===key?'page':undefined} to={to(key)}><Icon size={16}/>{key==='issues'?enRu('Issues','Задачи'):t(label)}</Link>)}</nav>
}
export function WorkPage() {
  useLocale()
  const account=useAccount(), navigate=useNavigate(), [search]=useSearchParams()
  const selected=search.get('project'), section=search.get('section')
  const state=useLoad(async()=>{ const company=await request<Company>('/api/v1/organizations/current',undefined,true); return {company,projects:await all<Project>('organizations/'+company.id+'/projects')} },account.id)
  const [open,setOpen]=useState(false),[busy,setBusy]=useState(false),[error,setError]=useState('')
  // A manager may lose their organization role while this directory is open.
  useEffect(()=>{
    if(selected || section!=='people' || !state.data?.company.isManager)return
    const verify=()=>{if(!document.hidden)state.reload()}
    window.addEventListener('focus',verify)
    document.addEventListener('visibilitychange',verify)
    return ()=>{
      window.removeEventListener('focus',verify)
      document.removeEventListener('visibilitychange',verify)
    }
  },[selected,section,state.data?.company.isManager,state.reload])
  const heading=useRef<HTMLHeadingElement>(null)
  useEffect(()=>{ if(state.data)heading.current?.focus({preventScroll:true}) },[selected,section,!!state.data])

  if(state.error)return <section className="v2-work v2-empty"><p role="alert">{t('Could not load company projects.')}</p><Button onClick={state.reload}>{t('Try again')}</Button></section>
  if(!state.data)return <section className="v2-work"><LoadingState label={t('Loading projects:')} layout="cards" /></section>
  const {company,projects}=state.data
  const project=projects.find(p=>p.id===selected)
  const entries: Nav[]=[['projects','Projects',LayoutGrid],...(company.isManager?[['people','People',Users] as Nav]:[])]
  const orgKey=entries.some(x=>x[0]===section)?section!:'projects'
  const projKey=projectSections.some(x=>x[0]===section)?section!:(search.has('report')?'reviews':'overview')
  const projectTabs=projectSections.filter(([key]) => project ? key !== 'reviews' || !!project.role : key === 'overview' || key === 'issues')
  const label=project ? project.name : selected ? section==='issues' ? enRu('Issues','Задачи') : t('Overview') : t(entries.find(x=>x[0]===orgKey)![1])
  if(!selected && (section==='integrations' || section==='policies' || ['integration','gitlab','gitlabInstance','gitlabImport','panel'].some(k=>search.has(k)))){const next=new URLSearchParams(search);next.set('section',section==='policies'?'policies':'integrations');return <Navigate replace to={'/settings?'+next.toString()+window.location.hash}/>}
  if(!selected && section==='people' && !company.isManager)return <Navigate replace to="/work"/>
  if(selected && (section==='repositories' || (!project && section!=='issues' && section!=='overview'))){
    return <Navigate replace to={projectHref(selected)}/>
  }
  async function create(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); if(busy)return;setError('');setBusy(true)
    try{const item=await companySend<Project>('/api/v1/organizations/'+company.id+'/projects',formValues(event.currentTarget));setOpen(false);feedback(t('Project created.'));state.reload();navigate(projectHref(item.id))}
    catch(e){const message=(e as Error).message;setError(message);feedbackError(message)}finally{setBusy(false)}
  }
  return <div className="v2-work work-page">
    <header className="v2-work-header">
      <nav aria-label={t('Breadcrumb')} className="v2-location"><Building2 size={14}/><Link to="/work">{company.name}</Link><ChevronRight size={13}/>{selected ? <Link to="/work">{t('All projects')}</Link>:<span>{t('Organization')}</span>}</nav>
      <div className="v2-title-line"><div className="v2-title-block"><h1 ref={heading} tabIndex={-1}>{label}</h1>
        {project?.role && <Badge variant="secondary">{t(roleLabels[project.role])}</Badge>}
        {!selected && company.isManager && <Badge variant="outline"><ShieldCheck size={13}/>{t('Organization manager')}</Badge>}</div>
        {!selected && orgKey==='projects' && company.isManager && <Dialog open={open} onOpenChange={next=>{if(!busy){setOpen(next);setError('')}}}><DialogTrigger render={<Button/>}><Plus size={16}/>{t('Create project')}</DialogTrigger>
          <DialogContent><DialogHeader><DialogTitle>{t('Create project')}</DialogTitle><DialogDescription>{company.name}</DialogDescription></DialogHeader>
          <form className="company-form" onSubmit={e=>void create(e)}><fieldset disabled={busy}><CompanyField label="Project name" name="name"/><CompanyField label="Project summary" name="summary" maxLength={2000} required={false}/>
          {error && <p role="alert">{error}</p>}<DialogFooter><Button variant="outline" type="button" onClick={()=>setOpen(false)}>{t('Cancel')}</Button><Button type="submit">{busy && <Spinner data-icon="inline-start" />}{t('Create project')}</Button></DialogFooter></fieldset></form></DialogContent>
        </Dialog>}
      </div>
    </header>
    {selected ? project ? <>
      <ContextNav name="Project navigation" entries={projectTabs} active={projKey} to={k=>projectHref(project.id,k)}/>
      <div key={project.id + ":" + projKey} className="v2-content v2-panel">{projKey==='overview'?<ProjectOverviewV2 company={company} project={project}/>:<>
        {projKey==='issues' && <WorkIssues key={project.id} company={company.id} project={project.id} canReadReports={project.role==='Lead' || project.role==='Developer'}/>}
        {projKey==='reviews' && !project.role && <p role="status">{enRu('A project role is required to view reviews.', 'Для просмотра проверок нужна роль в проекте.')}</p>}
        {projKey==='reviews' && project.role && <WorkReports key={project.id} company={company.id} project={project.id}/>}
        {projKey==='team' && <ProjectManagement operational key={project.id+projKey} company={company} projectId={project.id} section={projKey} changed={state.reload} left={()=>{navigate('/work');state.reload()}}/>}
      </>}</div>
    </>:<>
      <ContextNav name="Project navigation" entries={projectTabs} active={section==='issues'?'issues':'overview'} to={k=>projectHref(selected,k)}/>
      {section==='issues' ? <WorkIssues key={selected} company={company.id} project={selected} detail/>
        : <GitLabWorkDiscovery key={selected} company={company.id} project={selected} detail/>}
    </>:<>
      {entries.length>1 && <ContextNav name="Organization navigation" entries={entries} active={orgKey} to={k=>k==='projects'?'/work':'/work?section='+k}/>}
      <div key={orgKey} className="v2-content v2-panel">{orgKey==='people'?<PeopleV2 key={account.id+':'+company.id} company={company}/>:<>
        <PrivateRecoveryPanel/><ProjectsDirectoryV2 key={company.id} company={company.id} projects={projects}/>
      </>}</div></>}
  </div>
}
