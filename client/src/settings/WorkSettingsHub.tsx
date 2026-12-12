import { LoadingState } from '../components/ui/loading'
import { Link, Navigate, useSearchParams } from 'react-router-dom'
import { useAccount } from '../auth/AccountContext'
import { request } from '../api'
import { t,useLocale } from '../i18n'
import { all } from '../learning/api'
import { useLoad } from '../learning/useLoad'
import { Button } from '../components/ui/button'
import { WorkAccountSettings } from '../work/WorkAccountSettings'
import { KnowledgeTransferPolicy } from '../work/KnowledgeTransferPolicy'
import { PeopleV2, IntegrationsV2 } from '../work/OrganizationPanelsV2'
import { ProjectManagement } from '../work/ProjectManagement'
import { enRu } from '../work/ConsoleFeedbackV2'
import type { Company, Employee, Project } from '../work/company-api'
import './work-settings-hub.css'

const sectors=['general','repositories','reviews'] as const
const label=(k:string)=>k==='general'?enRu('Project details','Сведения о проекте'):t(({reviews:'Review settings',repositories:'Repositories',people:'People',integrations:'Integrations',policies:'Policies'} as Record<string,string>)[k]??k)
const href=(section:string,project?:string)=>'/settings?'+new URLSearchParams(project?{project,section}:{section})
export function WorkSettingsHub({general}:{general:import('react').ReactNode}){
  useLocale()
  const account=useAccount(), [query]=useSearchParams()
  const scope=useLoad(async()=>{const company=await request<Company>('/api/v1/organizations/current',undefined,true);return {company,projects:await all<Project>('organizations/'+company.id+'/projects')}},account.id)
  const company=scope.data?.company, projects=scope.data?.projects??[],id=query.get('project')
  const key=query.get('section')??(['gitlab','gitlabImport','gitlabInstance','integration'].some(k=>query.has(k))?'integrations':'account')
  const available=projects.filter(p=>company?.isManager||p.role==='Lead'), project=available.find(p=>p.id===id)
  const orgKeys=company?.isManager?['people','integrations','policies']:['integrations'], sector=sectors.find(x=>x===key)
  if (id && key === 'team') return <Navigate replace to={'/work?' + new URLSearchParams({ project: id, section: 'team' })} />
  return <div className="settings-hub"><nav className="settings-sectors" aria-label={enRu('Settings sections','Разделы настроек')}>
    <h2>{enRu('General','Общие')}</h2><Link aria-current={!id&&key==='account'?'page':undefined} to="/settings">{enRu('Account','Учётная запись')}</Link>
    {company&&<><h2>{company.name}</h2>{orgKeys.map(k=><Link key={k} aria-current={!id&&key===k?'page':undefined} to={href(k)}>{label(k)}</Link>)}</>}
    {!!available.length&&<><h2>{t('Projects')}</h2>{available.map(p=><Link key={p.id} aria-current={id===p.id?'page':undefined} to={href('general',p.id)}>{p.name}</Link>)}</>}
  </nav><section className="settings-sector" aria-label={t('Settings')}>
    {!id&&key==='account'?<>{general}<WorkAccountSettings/></>:scope.error?<><p role="alert">{t('Could not load company projects.')}</p><Button onClick={scope.reload}>{t('Try again')}</Button></>:!company?<LoadingState label={t('Loading projects:')} layout="form" />:id?project&&sector?<><h2>{project.name}</h2><nav className="v2-work-tabs" aria-label={enRu('Project settings','Настройки проекта')}>{sectors.map(k=><Link aria-current={k===sector?'page':undefined} key={k} to={href(k,project.id)}>{label(k)}</Link>)}</nav><ProjectManagement key={project.id+sector} company={company} projectId={project.id} section={sector} changed={scope.reload} left={scope.reload}/></>:<p>{enRu('These project settings are unavailable.','Настройки этого проекта недоступны.')}</p>:key==='integrations'?<IntegrationsV2 company={company} projects={projects}/>:key==='people'&&company.isManager?<PeopleV2 company={company}/>:key==='policies'&&company.isManager?<KnowledgeTransferPolicy company={company.id}/>:<p>{enRu('These settings are unavailable.','Эти настройки недоступны.')}</p>}
  </section></div>
}
export function WorkSummaryPanel({company,section}:{company:Company;section:string}){
  const people=section==='people'
  const state=useLoad(async()=>{if(people){if(!company.isManager)return {people:[]};return {people:await all<Employee>('organizations/'+company.id+'/employees')}}
    return {connection:await request<{state:string;username?:string}>('/api/v1/organizations/'+company.id+'/gitlab/connection',undefined,true)}
  },company.id+section)
  const con=state.data?.connection
  return <section className="v2-org"><div className="v2-org-heading"><h2>{people?enRu('Company directory','Сотрудники компании'):'GitLab'}</h2><Link to={href(section)}>{people?enRu('Manage people','Управление сотрудниками'):enRu('Integration settings','Настройки интеграций')}</Link></div>
    {state.error?<><p role="alert">{enRu('Could not load this section.','Не удалось загрузить раздел.')}</p><Button onClick={state.reload}>{t('Try again')}</Button></>:!state.data?<LoadingState label={t('Loading:')} layout="form" />:people?<ul className="v2-org-list">{state.data.people?.map(p=><li key={p.id}><strong>{p.displayName}</strong><span>{p.email}</span></li>)}</ul>:<p>{t(con?.state==='Connected'?'GitLab is connected.':con?.state==='Disconnected'?'GitLab is disconnected.':'GitLab authorization must be renewed.')}{con?.username?' · @'+con.username:''}</p>}
  </section>
}
