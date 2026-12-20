import { ChevronDown, ChevronRight, CircleAlert, FolderGit2, RefreshCw } from 'lucide-react'
import { Badge } from '../components/ui/badge'
import { LoadingState, Spinner } from '../components/ui/loading'
import { enRu, feedback, feedbackError } from './ConsoleFeedbackV2'
import { useEffect, useRef, useState, type SubmitEvent } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { ApiError, request } from '../api'
import { useAccount } from '../auth/AccountContext'
import { Button } from '../components/ui/button'
import { dateTime, t, useLocale } from '../i18n'
import { useLoad } from '../learning/useLoad'
import { ProfileAvatar } from '../profile/ProfileAvatar'
import type { Company } from './company-api'
import './work-profile.css'

type Avatar = 'robot' | 'mentor' | null
type WorkProfile = { displayName: string; avatar: Avatar; versionToken: string }
type WorkReport = { id: string; projectId?: string; title: string; mode: string; submittedAt: string; projectName: string | null; repositoryName: string | null }
type ReportsPage = { items: WorkReport[]; nextCursor: string | null }
type GitLabInstance = { instanceId: string; instance: string }
type GitLabStatus = { state: string; lastError?: string; username?: string }
const profileUrl = '/api/v1/work/me/profile'
const reportsUrl = '/api/v1/work/me/reports?limit=20'
const gitlabUrl = '/settings?section=integrations&integration=gitlab'
const defaultInstance = '00000000-0000-0000-0000-000000000000'

export function WorkProfilePage() {
  useLocale()
  const account = useAccount()
  const [params] = useSearchParams()
  const work = params.get('tab') === 'work'
  return <div className="work-profile">
    <nav className="work-profile-nav" aria-label={t('Work profile navigation')}>
      <Link to="/profile" aria-current={!work ? 'page' : undefined}>{t('Profile')}</Link>
      <Link to="/profile?tab=work" aria-current={work ? 'page' : undefined}>{t('My work')}</Link>
    </nav>
    {work ? <OwnReports key={account.id} /> : <ProfileDetails key={account.id} />}
  </div>
}

function ProfileDetails() {
  const account = useAccount()
  const state = useLoad(() => request<WorkProfile>(profileUrl, undefined, true), account.id)
  const company = useLoad(() => request<Company>('/api/v1/organizations/current', undefined, true), account.id)
  const [saved, setSaved] = useState<WorkProfile>()
  const [editing, setEditing] = useState(false)

  const edit = useRef<HTMLButtonElement>(null)
  const shouldRestore = useRef(false)
  const profile = saved ?? state.data
  useEffect(() => {
    if (!editing && shouldRestore.current) {
      shouldRestore.current = false; edit.current?.focus()
    }
  }, [editing])
  function close() { shouldRestore.current = true; setEditing(false) }

  return <>
    <section className="work-profile-card" aria-labelledby="work-personal-details-title">
      <h2 id="work-personal-details-title">{t('Profile details')}</h2>
      {state.error && !profile ? <><p role="alert">{t('Could not load your profile')}</p><Button variant="secondary" onClick={state.reload}>{t('Try again')}</Button></>
        : !profile ? <LoadingState label={t('Loading account settings:')} />
        : editing ? <EditProfile profile={profile} cancel={close} saved={value => { setSaved(value); feedback(t('Work profile saved.')); close() }} />
        : <div className="work-profile-display">
          <div className="work-profile-avatar"><ProfileAvatar avatar={profile.avatar ?? undefined} /></div>
          <div className="work-profile-display-name"><strong>{profile.displayName}</strong><span>{account.email}</span></div>
          <Button ref={edit} variant="secondary" onClick={() => { setEditing(true) }}>{t('Edit profile')}</Button>
        </div>}
      
    </section>
    <section className="work-profile-card" aria-labelledby="work-corporate-details-title">
      <h2 id="work-corporate-details-title">{t('Work account')}</h2>
      <dl className="work-profile-metadata">
        <div><dt>{t('Email')}</dt><dd>{account.email}</dd></div>
        {company.data && <div><dt>{t('Organization')}</dt><dd>{company.data.name}</dd></div>}
        {company.data && <div><dt>{t('Organization role')}</dt><dd>{t(company.data.isManager ? 'Organization manager' : 'Organization member')}</dd></div>}
      </dl>
      {!company.data && (company.error ? <p role="alert">{t('Could not load organization details.')} <Button variant="ghost" onClick={company.reload}>{t('Try again')}</Button></p> : <LoadingState label={t('Loading organization details:')} />)}
      {account.organizationId && <GitLabDetails company={account.organizationId} />}
    </section>
  </>
}

function EditProfile({ profile, cancel, saved }: { profile: WorkProfile; cancel: () => void; saved: (value: WorkProfile) => void }) {
  const [name, setName] = useState(profile.displayName)
  const [avatar, setAvatar] = useState(profile.avatar)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  async function submit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy || !name.trim()) return
    setBusy(true); setError('')
    try {
      const result = await request<WorkProfile>(profileUrl, {
        method: 'PUT', headers: { 'If-Match': '"' + profile.versionToken + '"' },
        body: JSON.stringify({ displayName: name.trim(), avatar }),
      }, true)
      window.dispatchEvent(new Event('sensei-account-updated'))
      saved(result)
    } catch (failure) {
      const detail = failure instanceof ApiError && failure.status === 412
        ? 'Your work profile changed. Reload this page before saving again.'
        : 'Could not save your profile. Retry, or cancel and refresh the profile before editing again.'
      setError(detail); feedbackError(t(detail))
    } finally { setBusy(false) }
  }
  return <form className="work-profile-editor" onSubmit={event => void submit(event)} aria-busy={busy}>
    <fieldset disabled={busy}>
      <label className="field"><span>{t('Display name')}</span><input autoFocus autoComplete="name" required maxLength={200} value={name} onChange={event => setName(event.target.value)} /></label>
      <fieldset className="work-profile-avatar-picker">
        <legend>{t('Avatar')}</legend>
        {([null, 'robot', 'mentor'] as const).map(option => <label key={option ?? 'default'} data-selected={option === avatar}>
          <input type="radio" name="work-avatar" checked={option === avatar} onChange={() => setAvatar(option)} />
          <span className="work-profile-avatar"><ProfileAvatar avatar={option ?? undefined} /></span>
          <span>{t(option === 'robot' ? 'Robot' : option === 'mentor' ? 'Mentor' : 'Default avatar')}</span>
        </label>)}
      </fieldset>
    </fieldset>
    {error && <p role="alert">{t(error)}</p>}
    <div className="work-profile-actions">
      <Button type="submit" disabled={busy || !name.trim() || name.trim() === profile.displayName && avatar === profile.avatar}>{busy && <Spinner data-icon="inline-start" />}{t('Save profile')}</Button>
      <Button type="button" variant="secondary" disabled={busy} onClick={cancel}>{t('Cancel')}</Button>
    </div>
  </form>
}

const gitlabStatusLabels: Record<string, string> = {
  Connected: 'GitLab is connected.',
  PendingReview: 'GitLab authorization must be renewed.',
  ReconnectRequired: 'GitLab authorization must be renewed.',
  Disconnected: 'GitLab is disconnected.',
}

function GitLabDetails({ company }: { company: string }) {
  const base = '/api/v1/organizations/' + company + '/gitlab'
  const state = useLoad(async () => {
    const configured = await request<GitLabInstance[]>(base + '/instances', undefined, true)
    const instances = configured.length ? configured : [{ instanceId: defaultInstance, instance: 'https://gitlab.com' }]
    return Promise.all(instances.map(async instance => ({
      ...instance, status: await request<GitLabStatus>(base + '/connection' + (instance.instanceId === defaultInstance ? '' : '?instance=' + encodeURIComponent(instance.instanceId)), undefined, true),
    })))
  }, base)
  return <div className="work-profile-gitlab">
    <h3>GitLab</h3>
    {state.error ? <>
      <p role="alert">{t('Could not load the GitLab connection.')}</p>
      <Button className="justify-self-start" variant="outline" onClick={state.reload}><RefreshCw data-icon="inline-start" />{t('Try again')}</Button>
    </>
      : !state.data ? <LoadingState label={t('Loading GitLab connection:')} />
      : <ul>{state.data.map(({ instanceId, instance, status }) => <li key={instanceId}><strong>{instance}</strong><span>{status.state === 'Rejected' || status.lastError === 'mapping_rejected' ? enRu('GitLab identity rejected. Contact your company manager.','Привязка GitLab отклонена. Обратитесь к руководителю компании.') : t(gitlabStatusLabels[status.state] ?? 'Could not load the GitLab connection.')}{status.state === 'Connected' && status.username ? ' @' + status.username : ''}</span></li>)}</ul>}
    <Link to={gitlabUrl}>{t('GitLab connection')}</Link>
  </div>
}

const reportModes: Record<string, string> = { Reviewed: 'Code review and completed questionnaire', HOTFIX: 'HOTFIX / unchecked' }

function OwnReports() {
  const account = useAccount()
  const first = useLoad(() => request<ReportsPage>(reportsUrl, undefined, true), account.id)
  const [more, setMore] = useState<ReportsPage>()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState(false)
  const controller = useRef<AbortController>(null)
  useEffect(() => () => controller.current?.abort(), [])
  const nextCursor = more ? more.nextCursor : first.data?.nextCursor
  const items = [...new Map((first.data?.items ?? []).concat(more?.items ?? []).map(item => [item.id, item])).values()]

  async function showMore() {
    if (busy || !nextCursor) return
    const abort = new AbortController()
    controller.current = abort
    setBusy(true); setError(false)
    try {
      const page = await request<ReportsPage>(reportsUrl + '&cursor=' + encodeURIComponent(nextCursor), { signal: abort.signal }, true)
      if (!abort.signal.aborted) setMore(previous => ({ ...page, items: (previous?.items ?? []).concat(page.items) }))
    } catch { if (!abort.signal.aborted) setError(true) }
    finally { if (!abort.signal.aborted) setBusy(false) }
  }

  return <section className="work-profile-card work-profile-history" aria-labelledby="own-work-reports-title">
    <h2 id="own-work-reports-title">{t('My submitted reviews')}</h2>
    {first.error ? <div className="work-history-notice">
      <p role="alert"><CircleAlert size={18} aria-hidden="true" />{t('Could not load your submitted reviews.')}</p>
      <Button variant="outline" onClick={first.reload}><RefreshCw data-icon="inline-start" />{t('Try again')}</Button>
    </div>
      : !first.data ? <LoadingState label={t('Loading your submitted reviews:')} />
      : !items.length ? <p role="status" className="work-history-notice">{t('You have not submitted any Work reviews.')}</p>
      : <ul className="work-profile-reports">{items.map(item => <li key={item.id}>
        <div>
          <strong>{item.projectId
            ? <Link to={'/work?' + new URLSearchParams({ project: item.projectId, report: item.id })}>{item.title}<ChevronRight size={16} aria-hidden="true" /></Link>
            : item.title}</strong>
          {(item.projectName || item.repositoryName) && <span className="work-history-path">
            <FolderGit2 size={14} aria-hidden="true" />{[item.projectName, item.repositoryName].filter(Boolean).join(' / ')}
          </span>}
        </div>
        <div>
          <Badge variant={item.mode === 'HOTFIX' ? 'secondary' : 'outline'}>{t(reportModes[item.mode] ?? 'Project report')}</Badge>
          <time dateTime={item.submittedAt}>{dateTime(item.submittedAt)}</time>
        </div>
      </li>)}</ul>}
    {nextCursor && <footer>
      {error && <p role="alert"><CircleAlert size={18} aria-hidden="true" />{t('Could not load more submitted reviews.')}</p>}
      <Button variant="outline" onClick={() => void showMore()} disabled={busy}>
        {busy ? <Spinner data-icon="inline-start" /> : error ? <RefreshCw data-icon="inline-start" /> : <ChevronDown data-icon="inline-start" />}
        {t(error ? 'Try again' : 'Load more')}
      </Button>
    </footer>}
  </section>
}
