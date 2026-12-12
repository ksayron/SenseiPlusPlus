import { SearchChoice } from '../components/SearchChoice'
import { useId, useState, type FormEvent } from 'react'
import { UserPlus } from 'lucide-react'
import { t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle, DialogTrigger } from '../components/ui/dialog'
import { Select, SelectContent, SelectGroup, SelectItem, SelectTrigger, SelectValue } from '../components/ui/select'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '../components/ui/tabs'
import { useProjectRows } from './useProjectRows'
import { LoadingState, Spinner } from '../components/ui/loading'
import { CompanyField, CompanyNotice, Delivery } from './CompanyControls'
import { companySend, formValues, roleLabels, type Employee, type Project, type Invitation } from './company-api'
import { enRu, feedback } from './ConsoleFeedbackV2'

export type ProjectRole = keyof typeof roleLabels

export function AddProjectMember({ project, companyId, members, manager, busy, checking, assign, refresh }: {
  project: Project; companyId: string; members: { id: string }[]; manager: boolean; busy: boolean; checking: boolean
  assign: (owner: string, role: ProjectRole) => Promise<boolean>; refresh: () => void
}) {
  useLocale()
  const [open, setOpen] = useState(false)
  const [tab, setTab] = useState('existing')
  const [inviting, setInviting] = useState(false)
  const [assigning, setAssigning] = useState(false)
  const [owner, setOwner] = useState<string | null>(null)
  const [role, setRole] = useState<ProjectRole>('Developer')
  const [error, setError] = useState('')
  const [invitation, setInvitation] = useState<Invitation | null>(null)
  const roleLabel = useId()
  const addLabel = enRu('Add member', 'Добавить участника')
  const inviteLabel = enRu('Invite new employee', 'Пригласить сотрудника')
  const existingLabel = enRu('Existing employee', 'Сотрудник компании')
  const directory = useProjectRows<Employee>(
    open && !checking ? `/api/v1/organizations/${companyId}/employees?project=${project.id}` : null,
    companyId, project, manager,
  )
  const assigned = new Set(members.map(member => member.id))
  const employees = directory.rows?.filter(employee => !assigned.has(employee.id)) ?? []
  const employeeOptions = employees.map(employee => ({ value: employee.id, label: employee.displayName + ' · ' + employee.email }))
  const roleOptions = (Object.keys(roleLabels) as ProjectRole[]).map(value => ({ value, label: t(roleLabels[value]) }))
  const invitedEmployee = invitation && employees.find(employee => employee.email.toLowerCase() === invitation.email.toLowerCase())
  const selected = employeeOptions.find(option => option.value === (owner ?? invitedEmployee?.id))
  const pending = assigning || inviting

  function openChanged(next: boolean) {
    if (pending) return
    if (next) { setTab('existing'); setOwner(null); setRole('Developer'); setError(''); setInvitation(null) }
    setOpen(next)
  }

  async function assignMember(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!selected || busy || pending) return
    setAssigning(true)
    try { if (await assign(selected.value, role)) setOpen(false) }
    finally { setAssigning(false) }
  }

  async function inviteEmployee(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!manager || busy || pending || invitation) return
    const fields = formValues(event.currentTarget)
    setInviting(true); setError('')
    try {
      const result = await companySend<Invitation>('/api/v1/organizations/' + companyId + '/invitations', fields)
      setInvitation(result); setOwner(null); refresh()
      feedback(enRu('Invitation created', 'Приглашение создано'))
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : enRu('Could not create the invitation.', 'Не удалось создать приглашение.'))
    } finally { setInviting(false) }
  }

  const employeeForm = <form className="team-member-form" onSubmit={event => void assignMember(event)}>
    {directory.failed ? <div>
      <p role="alert">{enRu('Could not load employees.', 'Не удалось загрузить сотрудников.')}</p>
      <Button type="button" variant="outline" size="sm" onClick={directory.retry}>{t('Try again')}</Button>
    </div> : !directory.rows ? <LoadingState layout="editor" label={enRu('Loading employees', 'Загрузка сотрудников')} />
    : employeeOptions.length ? <>
      <SearchChoice className="team-member-field" label={t('Employee')} disabled={busy || pending}
        options={employeeOptions} value={selected ?? null} onChange={setOwner} onSearch={() => setOwner('')}
        placeholder={enRu('Select an employee', 'Выберите сотрудника')} empty={t('No matching employees')} />
      <div className="team-member-field"><span id={roleLabel}>{t('Project role')}</span>
        <Select items={roleOptions} value={role} onValueChange={value => { if (value) setRole(value) }} disabled={busy || pending}>
          <SelectTrigger aria-labelledby={roleLabel} className="w-full min-w-0"><SelectValue /></SelectTrigger>
          <SelectContent alignItemWithTrigger={false}><SelectGroup>{roleOptions.map(option => <SelectItem key={option.value} value={option.value}>{option.label}</SelectItem>)}</SelectGroup></SelectContent>
        </Select>
      </div>
    </> : <p>{enRu('No employees are available to assign.', 'Нет сотрудников, которых можно назначить в проект.')}</p>}
    <div className="team-member-actions">
      <Button type="button" variant="outline" disabled={pending} onClick={() => setOpen(false)}>{t('Cancel')}</Button>
      <Button type="submit" disabled={!selected || busy || pending} aria-busy={assigning}>{assigning && <Spinner data-icon="inline-start" />}{t('Assign to project')}</Button>
    </div>
  </form>

  return <Dialog open={open} onOpenChange={openChanged}>
    <DialogTrigger render={<Button disabled={busy} />}><UserPlus data-icon="inline-start" />{addLabel}</DialogTrigger>
    <DialogContent className="max-h-[calc(100dvh-2rem)] overflow-y-auto sm:max-w-lg" showCloseButton={!pending}>
      <DialogHeader><DialogTitle>{addLabel}</DialogTitle><DialogDescription>{project.name}</DialogDescription></DialogHeader>
      {manager ? <Tabs value={tab} onValueChange={value => { if (!pending) setTab(String(value)) }} className="flex-col">
        <TabsList aria-label={addLabel} className="team-member-tabs"><TabsTrigger value="existing" disabled={pending && tab !== 'existing'}>{existingLabel}</TabsTrigger><TabsTrigger value="invite" disabled={pending && tab !== 'invite'}>{inviteLabel}</TabsTrigger></TabsList>
        <TabsContent value="existing">{employeeForm}</TabsContent>
        <TabsContent value="invite">{invitation ? <div className="team-member-form">
          <p role="status">{invitedEmployee
            ? enRu('Invitation created. Select Existing employee to assign the project role.', 'Приглашение создано. Назначьте роль на вкладке «Сотрудник компании».')
            : enRu('Invitation created. You can assign a project role once the employee appears in the company directory.', 'Приглашение создано. Роль можно назначить после появления сотрудника в списке компании.')}</p>
          <Delivery value={invitation} />
          <div className="team-member-actions"><Button variant="outline" onClick={() => setOpen(false)}>{t('Close')}</Button></div>
        </div> : <form className="team-member-form" onSubmit={event => void inviteEmployee(event)}>
          <fieldset className="team-member-fields" disabled={pending || busy}>
            <CompanyField label="Employee name" name="displayName" />
            <CompanyField label="Employee email" name="email" type="email" maxLength={256} />
          </fieldset>
          <CompanyNotice error={error} />
          <div className="team-member-actions">
            <Button type="button" variant="outline" disabled={pending} onClick={() => setOpen(false)}>{t('Cancel')}</Button>
            <Button type="submit" disabled={pending || busy} aria-busy={inviting}>{inviting && <Spinner data-icon="inline-start" />}{enRu('Create invitation', 'Создать приглашение')}</Button>
          </div>
        </form>}</TabsContent>
      </Tabs> : employeeForm}
    </DialogContent>
  </Dialog>
}
