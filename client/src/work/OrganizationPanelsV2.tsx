import { LoadingState } from '../components/ui/loading'
import { useState, type FormEvent } from 'react'
import { useSearchParams } from 'react-router-dom'
import { FolderGit2, GitBranch, Users, UserPlus, Search, UserRoundMinus, Server } from 'lucide-react'
import { useAccount } from '../auth/AccountContext'
import { request } from '../api'
import { Button } from '../components/ui/button'
import { Badge } from '../components/ui/badge'
import { Input } from '../components/ui/input'
import { Tabs,TabsList,TabsTrigger,TabsContent } from '../components/ui/tabs'
import { t,useLocale } from '../i18n'
import { all } from '../learning/api'
import { useLoad } from '../learning/useLoad'
import { useWorkConfirmedAction } from '../settings/useWorkConfirmedAction'
import { CompanyField,CompanyNotice,Delivery } from './CompanyControls'
import { companySend,formValues,type Employee,type Company,type Invitation,type Project } from './company-api'
import { GitLabSettings } from './GitLabSettings'
import { GitLabImport } from './GitLabImport'
import { ModelConnectionSettings } from './ModelConnectionSettings'
import { TaskDialog, feedback, enRu, feedbackError } from './ConsoleFeedbackV2'
import './organization-v2.css'

export function PeopleV2({company}:{company:Company}) {
  useLocale()
  if(!company.isManager)return null
  return <Directory key={company.id} company={company}/>
}
function Directory({company}:{company:Company}){
  const account=useAccount(), offboarding=useWorkConfirmedAction(feedbackError)
  const root='/api/v1/organizations/'+company.id
  const directory=useLoad(async()=>({people:await all<Employee>('organizations/'+company.id+'/employees'),invitations:await request<Invitation[]>(root+'/invitations',undefined,true)}),company.id)
  const former=useLoad(()=>request<{ownerIds:string[];employees?:Employee[]}>(root+'/offboarded-employees',undefined,true),company.id)
  const people=[...new Map([...(directory.data?.people??[]),...(former.data?.employees??[])].map(p=>[p.id,p])).values()]
  const [query,setQuery]=useState(''),[invite,setInvite]=useState(false),[error,setError]=useState(''),[busy,setBusy]=useState(false),[ending,setEnding]=useState<Employee|null>(null)
  const match=(p:{displayName:string;email:string})=>(p.displayName+' '+p.email).toLowerCase().includes(query.trim().toLowerCase())
  const filtered=people.filter(match), invites=(directory.data?.invitations??[]).filter(match)
  async function provision(e:FormEvent<HTMLFormElement>){e.preventDefault();const form=e.currentTarget;setBusy(true);setError('')
    try{await companySend(root+'/invitations',formValues(form));setInvite(false);directory.reload();feedback(enRu('Invitation created','Приглашение создано'))}catch(e){const message=(e as Error).message;feedbackError(message);setError(message)}finally{setBusy(false)}}
  async function reissue(i:Invitation){setBusy(true);setError('')
    try{await companySend(root+'/invitations/'+i.id+'/reissue',{},i.versionToken);directory.reload();feedback(enRu('Activation link reissued','Ссылка активации обновлена'))}catch(e){const message=(e as Error).message;feedbackError(message);setError(message)}finally{setBusy(false)}}
  function offboard(p:Employee){setEnding(null);void offboarding.run(async()=>{await request(root+'/employees/'+p.id+'/offboard',{method:'POST'},true);former.reload();directory.reload();feedback(t('Work account permanently offboarded.'))})}
  return <section className="v2-org" aria-label={t('People')}>
    <div className="v2-org-heading"><h2><Users aria-hidden="true"/>{enRu('Company directory','Сотрудники компании')}</h2><Button onClick={()=>{setError('');setInvite(true)}}><UserPlus size={16}/>{t('Add employee')}</Button></div>
    <Tabs defaultValue="people"><div className="v2-org-toolbar"><TabsList><TabsTrigger value="people">{t('Employees')} {directory.data&&<Badge variant="secondary">{people.length}</Badge>}</TabsTrigger><TabsTrigger value="invites">{enRu('Invitations','Приглашения')} {directory.data&&<Badge variant="secondary">{directory.data.invitations.length}</Badge>}</TabsTrigger></TabsList>
      <label className="v2-org-filter"><Search size={15}/><Input type="search" value={query} onChange={e=>setQuery(e.target.value)} placeholder={enRu('Find a person','Найти сотрудника')} aria-label={enRu('Search name or email','Поиск по имени или почте')}/></label></div>
    <CompanyNotice error={directory.error||former.error||offboarding.error||(!invite?error:'')}/>
    {!directory.data&&!directory.error&&<LoadingState label={enRu('Loading directory…','Загрузка списка…')} />}
    <TabsContent value="people"><ul className="v2-org-list">{filtered.map(p=><li key={p.id}><span className="v2-org-mark" aria-hidden="true">{p.displayName.charAt(0)}</span><div className="v2-org-main"><strong>{p.displayName}</strong><small>{p.email}</small></div>{former.data?.ownerIds?.includes(p.id)?<Badge variant="outline">{enRu('Offboarded','Доступ прекращён')}</Badge>:p.id!==account.id&&former.data&&<Button variant="ghost" size="icon" aria-label={t('Permanently offboard employee')+': '+p.displayName} title={t('Permanently offboard employee')} disabled={offboarding.busy} onClick={()=>setEnding(p)}><UserRoundMinus size={16}/></Button>}</li>)}</ul>
    {directory.data&&!filtered.length&&<p>{enRu('No matching employees.','Сотрудники не найдены.')}</p>}</TabsContent>
    <TabsContent value="invites"><ul className="v2-org-list">{invites.map(i=><li key={i.id}><div className="v2-org-main"><strong>{i.displayName}</strong><small>{i.email}</small>{['Pending','Expired'].includes(i.state)&&<Delivery value={i}/>}</div><Badge variant="outline">{t(i.state)}</Badge>{['Pending','Expired'].includes(i.state)&&<Button variant="outline" size="sm" disabled={busy} onClick={()=>void reissue(i)}>{t('Reissue activation link')}</Button>}</li>)}</ul>{directory.data&&!invites.length&&<p>{query?enRu('No matching invitations.','Приглашения не найдены.'):t('No invitations yet.')}</p>}</TabsContent></Tabs>
    <TaskDialog open={invite} onOpenChange={o=>{if(!busy)setInvite(o)}} title={t('Add employee')} description={t('An existing Personal account receives an invitation. Approved company domains enroll verified accounts automatically.')}><form onSubmit={provision}><fieldset disabled={busy}><CompanyField label="Employee name" name="displayName"/><CompanyField label="Employee email" name="email" type="email" maxLength={256}/><CompanyNotice error={error}/><Button type="submit">{enRu('Create invitation','Создать приглашение')}</Button></fieldset></form></TaskDialog>
    <TaskDialog open={!!ending} onOpenChange={o=>{if(!o)setEnding(null)}} title={t('Permanently offboard this Work account?')} description={t('This ends Work access and the Personal link. Saved Personal records remain. This action cannot be undone.')}><strong>{ending?.displayName} · {ending?.email}</strong><div className="v2-org-actions"><Button variant="outline" onClick={()=>setEnding(null)}>{t('Cancel')}</Button><Button variant="destructive" onClick={()=>{if(ending)offboard(ending)}}>{t('Permanently offboard employee')}</Button></div></TaskDialog>
    {offboarding.confirmation}
  </section>
}
type Repo={id:string;name:string;remote:string}
function Registry({company}:{company:Company}){
  const repos=useLoad(()=>all<Repo>('organizations/'+company.id+'/repositories'),company.id)
  const [open,setOpen]=useState(false),[busy,setBusy]=useState(false),[error,setError]=useState('')
  async function save(e:FormEvent<HTMLFormElement>){e.preventDefault();const fields=formValues(e.currentTarget);setBusy(true);setError('')
    try{await companySend('/api/v1/organizations/'+company.id+'/repositories',fields);setOpen(false);repos.reload();feedback(enRu('Repository registered','Репозиторий зарегистрирован'))}catch(e){const message=(e as Error).message;feedbackError(message);setError(message)}finally{setBusy(false)}}
  return <><div className="v2-org-heading"><h3>{t('Repository registry')}</h3><Button size="sm" onClick={()=>{setError('');setOpen(true)}}>{t('Register repository')}</Button></div><CompanyNotice error={repos.error}/><ul className="v2-org-list">{repos.data?.map(r=><li key={r.id}><FolderGit2 size={16}/><div className="v2-org-main"><strong>{r.name}</strong><small>{r.remote}</small></div></li>)}</ul>{!repos.data&&!repos.error&&<LoadingState label={enRu('Loading repositories…','Загрузка репозиториев…')} />}{repos.data?.length===0&&<p>{enRu('No registered repositories.','Нет зарегистрированных репозиториев.')}</p>}
    <TaskDialog open={open} onOpenChange={o=>{if(!busy)setOpen(o)}} title={t('Register repository')} description={t('Links register metadata. Repository access remains denied until external permissions are verified.')}><form onSubmit={save}><fieldset disabled={busy}><CompanyField label="Repository name" name="name"/><CompanyField label="HTTPS or SSH remote" name="remote" maxLength={2048}/><CompanyNotice error={error}/><Button type="submit">{t('Register repository')}</Button></fieldset></form></TaskDialog></>
}
export function IntegrationsV2({company,projects}:{company:Company;projects:Project[]}){
  useLocale()
  const [params,setParams]=useSearchParams()
  const mode=company.isManager?(params.has('gitlabImport')?'import':params.get('integration')==='model'?'model':params.get('panel')??'connection'):'connection'
  const selected=['connection','import','registry','model'].includes(mode)?mode:'connection'
  function select(value:string){const next=new URLSearchParams(params);next.set('section','integrations');next.set('integration',value==='model'?'model':'gitlab');next.delete('gitlabImport');next.delete('gitlab');next.set('panel',value);setParams(next)}
  return <section className="v2-org" aria-label={t('Integrations')}><div className="v2-org-heading"><h2><GitBranch aria-hidden="true"/>{enRu('Connected services','Подключённые сервисы')}</h2></div>
    <Tabs value={selected} onValueChange={v=>select(String(v))}>{company.isManager&&<TabsList aria-label={t('Integration navigation')}><TabsTrigger value="connection">GitLab</TabsTrigger><TabsTrigger value="import">{enRu('Import','Импорт')}</TabsTrigger><TabsTrigger value="registry">{t('Repository registry')}</TabsTrigger><TabsTrigger value="model"><Server size={14}/>{t('Model connection')}</TabsTrigger></TabsList>}
    <TabsContent value="connection"><GitLabSettings/></TabsContent>
    {company.isManager&&<><TabsContent value="import"><GitLabImport company={company.id} projects={projects} onImported={()=>{}}/></TabsContent><TabsContent value="registry"><Registry company={company}/></TabsContent><TabsContent value="model"><ModelConnectionSettings company={company.id}/></TabsContent></>}
    </Tabs></section>
}
