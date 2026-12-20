import { LoadingState } from '../components/ui/loading'
import { useState, type FormEvent } from 'react'
import { Badge } from '../components/ui/badge'
import { TaskDialog, feedback, enRu, feedbackError } from './ConsoleFeedbackV2'
import { Link, useSearchParams } from 'react-router-dom'
import { useAccount } from '../auth/AccountContext'
import { ApiError, request } from '../api'
import { useLoad } from '../learning/useLoad'
import { intlLocale, t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { useWorkConfirmedAction } from '../settings/useWorkConfirmedAction'
import { companySend, type Company } from './company-api'

type Connection = { state: 'Disconnected' | 'Connected' | 'PendingReview' | 'Rejected' | 'ReconnectRequired'; username: string; providerUserId: number | null; lastError: string; configured: boolean; instance?: string }
type Configuration = { enabled: boolean; clientId: string; hasSecret: boolean; versionToken: string; callbackUrl: string | null; instance: string; instanceLocked?: boolean }
type Permission = { repositoryId: string; name: string; decision: string; error: string; checkedAt: string | null; expiresAt: string | null }
const states = { Disconnected: 'GitLab is disconnected.', Connected: 'GitLab is connected.', PendingReview: 'GitLab authorization must be renewed.', Rejected: 'This GitLab identity conflicts with an existing connection. Contact the company manager.', ReconnectRequired: 'GitLab authorization must be renewed.' }
const outcomes: Record<string, string> = {
  connected: 'GitLab is connected.', pending_review: 'GitLab authorization must be renewed.', cancelled: 'GitLab connection was cancelled.',
  identity_conflict: 'This GitLab identity conflicts with an existing connection. Contact the company manager.',
  identity_inactive: 'This GitLab account is inactive. Check the account in GitLab.',
  callback_invalid: 'The GitLab connection link expired or was already used. Connect again.',
}
function failure(error: unknown, settingsSave = false) {
  if (error instanceof ApiError) {
    if (error.code === 'gitlab_instance_already_configured') return 'This GitLab server is already configured. Select it from the server list.'
    if (error.status === 400) return 'Check the GitLab HTTPS URL and OAuth application fields.'
    if (error.code === 'gitlab_configuration_required') return 'GitLab is not configured for this company. Contact the company manager.'
    if (error.status === 412) return 'GitLab settings changed. Reload and retry.'
    if (error.status === 403) return settingsSave ? 'Only company managers can change GitLab settings.' : 'Sign in again, then retry the GitLab action.'
  }
  return 'Could not complete the GitLab action. Try again.'
}

export function GitLabSettings() {
  const [params] = useSearchParams()
  const instance = params.get('gitlabInstance') ?? params.get('gitlabImport') ?? '00000000-0000-0000-0000-000000000000'
  return <InstanceSettings key={instance + ':' + (params.get('gitlab') ?? '')} instance={instance} />
}

function InstanceSettings({ instance }: { instance: string }) {
  useLocale()
  const [params, setParams] = useSearchParams()
  const account = useAccount()
  const base = `/api/v1/organizations/${account.organizationId}/gitlab`
  const empty = '00000000-0000-0000-0000-000000000000'
  function setInstance(value: string) {
    const next = new URLSearchParams({ section: 'integrations', integration: 'gitlab' })
    if (value !== empty) next.set('gitlabInstance', value)
    setParams(next)
  }
  const importParams = new URLSearchParams({ section: 'integrations', integration: 'gitlab', gitlabImport: instance })
  if (instance !== empty) importParams.set('gitlabInstance', instance)
  const instances = useLoad(async () => {
    const value = await request<{ instanceId: string; instance: string }[]>(base + '/instances', undefined, true)
    if (!Array.isArray(value)) throw new Error('invalid_gitlab_instances')
    return value
  }, base)
  const suffix = instance === empty ? '' : '?instance=' + encodeURIComponent(instance)
  const connection = useLoad(() => request<Connection>(base + '/connection' + suffix, undefined, true), base + suffix)
  const rejected = connection.data?.state === 'Rejected' || connection.data?.lastError === 'mapping_rejected'
  const company = useLoad(() => request<Company>('/api/v1/organizations/current', undefined, true), base)
  const auth = useWorkConfirmedAction(feedbackError)
  const [syncing, setSyncing] = useState(false)
  const busy = syncing || auth.busy
  const [syncError, setSyncError] = useState('')
  const error = auth.error || syncError
  const setError = (message: string) => { auth.setError(message); setSyncError(message) }
  const [notice, setNotice] = useState(() => {
    const value = params.get('gitlab')
    return value ? outcomes[value] ?? 'Could not complete the GitLab action. Try again.' : ''
  })
  const [permissions, setPermissions] = useState<Permission[] | null>(null)
  const [confirmDisconnect, setConfirmDisconnect] = useState(false)
  async function action(kind: 'connect' | 'disconnect' | 'sync') {
    setError(''); setNotice('')
    if (kind === 'sync') {
      setSyncing(true)
      try {
        setPermissions(await companySend<Permission[]>(base + '/sync', {})); connection.reload()
        feedback(t('GitLab permission checks finished.'))
      } catch (failureValue) { setSyncError(failure(failureValue)) }
      finally { setSyncing(false) }
      return
    }
    await auth.run(async () => {
      if (kind === 'connect') {
        const result = await companySend<{ redirect: string }>(base + '/start' + suffix, {})
        window.location.assign(result.redirect)
      } else {
        const result = await companySend<{ providerRevocationConfirmed: boolean }>(base + '/connection' + suffix, undefined, undefined, 'DELETE')
        setPermissions(null); setConfirmDisconnect(false); connection.reload()
        if (result.providerRevocationConfirmed) feedback(t('GitLab is disconnected.'))
        else setNotice('GitLab is disconnected from Sensei. Revocation in GitLab was not confirmed. Revoke access in GitLab Authorized applications.')
      }
    }, failure)
  }
  return <section className="company-section gitlab-settings" aria-labelledby="gitlab-heading">
    <h2 id="gitlab-heading">{t('GitLab connection')}</h2>
    {instances.error && <><p role="alert">{t('Could not load GitLab servers. Reload the list.')}</p><Button variant="outline" onClick={instances.reload}>{t('Reload GitLab instances')}</Button></>}
    <div className="v2-host-toolbar">
    <label className="field" htmlFor="gitlab-instance"><span>{t('GitLab server')}</span><select id="gitlab-instance" value={instance} disabled={busy} onChange={e => { setInstance(e.target.value); setPermissions(null); setNotice(''); setError('') }}>
      <option value={empty}>https://gitlab.com</option>{instances.data?.filter(x => x.instanceId !== empty).map(x => <option key={x.instanceId} value={x.instanceId}>{x.instance}</option>)}
      {instance !== empty && !instances.data?.some(x => x.instanceId === instance) && <option value={instance}>{t('New GitLab server')}</option>}
    </select></label>
    {company.data?.isManager && <Button variant="outline" disabled={busy} onClick={() => { setInstance(crypto.randomUUID()); setPermissions(null); setNotice(''); setError('') }}>{t('Add GitLab server')}</Button>}
    </div>
    {connection.error ? <><p role="alert">{t('Could not load the GitLab connection.')}</p><Button onClick={connection.reload}>{t('Try again')}</Button></> : !connection.data ?
      <LoadingState label={t('Loading GitLab connection…')} layout="form" /> : <>
        <div className="v2-connection-row"><div className="v2-org-state"><Badge variant={connection.data.state === 'Connected' ? 'secondary' : 'outline'}>{rejected ? enRu('GitLab identity rejected. Contact your company manager.','Привязка GitLab отклонена. Обратитесь к руководителю компании.') : t(states[connection.data.state] ?? states.Disconnected)}</Badge>
        {connection.data.username && <p><a href={`${connection.data.instance ?? "https://gitlab.com"}/${encodeURIComponent(connection.data.username)}`} target="_blank" rel="noreferrer">@{connection.data.username}</a></p>}</div>
        <div className="company-inline">
          {!rejected && <Button variant={['Disconnected','PendingReview','ReconnectRequired'].includes(connection.data.state) ? 'default' : 'ghost'} disabled={busy || !connection.data.configured} onClick={() => void action('connect')}>{t(connection.data.state === 'Disconnected' ? 'Connect GitLab' : 'Renew GitLab authorization')}</Button>}
          {connection.data.state === 'Connected' && company.data?.isManager && <Link to={'/settings?' + importParams.toString() + '#gitlab-import-heading'}>{t('Import from GitLab')}</Link>}
          {connection.data.state === 'Connected' && <Button variant="outline" disabled={busy} onClick={() => void action('sync')}>{t('Check GitLab permissions')}</Button>}
          {!rejected && connection.data.state !== 'Disconnected' && <Button variant="outline" disabled={busy} onClick={() => setConfirmDisconnect(true)}>{t('Disconnect GitLab')}</Button>}
        </div>
        </div>
        {!connection.data.configured && <p>{t('GitLab is not configured for this company. Contact the company manager.')}</p>}
        <details className="v2-org-detail"><summary>{enRu('Access scope','Область доступа')}</summary><p>{t('Sensei uses read-only GitLab API access for identity and permissions, manager repository discovery, and task context you select. Repository permissions may be reused for five minutes.')}</p></details>
        {connection.data.state === 'PendingReview' && <p>{enRu('Renew authorization with your own GitLab account. No manager approval is needed.','Повторно авторизуйтесь в своей учётной записи GitLab. Согласование руководителя не требуется.')}</p>}
        <TaskDialog open={confirmDisconnect} onOpenChange={open=>{if(!busy)setConfirmDisconnect(open)}} title={t('Disconnect GitLab')}>
          <p>{t('Disconnecting stops repository access through Sensei immediately. Reconnect GitLab to restore access.')}</p>
          <div className="company-inline"><Button disabled={busy} onClick={() => void action('disconnect')}>{t('Confirm disconnect')}</Button><Button variant="outline" disabled={busy} onClick={() => setConfirmDisconnect(false)}>{t('Cancel')}</Button></div>
          {error && <p role="alert">{t(error)}</p>}
          {confirmDisconnect && auth.confirmation}
        </TaskDialog>
      </>}
    {busy && <p>{t('Updating GitLab connection…')}</p>}
    {notice && <p role="status">{t(notice)}</p>}{error && <p role="alert" className="company-error">{t(error)}</p>}
    {permissions && (permissions.length === 0 ? <p>{enRu('No repositories returned by this check.','Проверка не вернула репозиториев.')}</p> : <ul className="company-rows">{permissions.map(item => <li key={item.repositoryId}>
      <span>{item.name}</span><strong>{t(item.decision === 'Allowed' ? 'Repository access verified.' : item.decision === 'Denied' ? 'GitLab denied repository access.' : 'Repository access could not be verified. Try again.')}</strong>
      {item.expiresAt && <span>{t('Valid until {time}', { time: new Date(item.expiresAt).toLocaleString(intlLocale()) })}</span>}
    </li>)}</ul>)}
    {!confirmDisconnect && auth.confirmation}
    {company.error && <><p role="alert">{t('Could not load company GitLab settings.')}</p><Button onClick={company.reload}>{t('Try again')}</Button></>}
    {company.data?.isManager && <GitLabManager key={instance} base={base} suffix={suffix} onChange={() => { connection.reload(); instances.reload() }} />}
  </section>
}

function GitLabManager({ base, suffix, onChange }: { base: string; suffix: string; onChange: () => void }) {
  const config = useLoad(() => request<Configuration>(base + '/configuration' + suffix, undefined, true), base + suffix)
  const auth = useWorkConfirmedAction(feedbackError)
  const { busy, error, setError } = auth
  const [configOpen,setConfigOpen]=useState(false)
  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); if (!config.data) return
    const form = event.currentTarget, fields = new FormData(form), version = config.data.versionToken
    await auth.run(async () => {
      await companySend(base + '/configuration' + suffix, { instance: fields.get('instance'), enabled: fields.has('enabled'), clientId: fields.get('clientId'), clientSecret: fields.get('clientSecret') || null }, version, 'PUT')
      form.reset(); config.reload(); onChange(); setConfigOpen(false); feedback(t('GitLab configuration saved.'))
    }, e => failure(e, true), false)
  }
  return <div className="gitlab-manager">
    <div className="v2-org-heading"><h3>{t('Company GitLab configuration')}</h3><Button size="sm" variant="outline" disabled={!config.data} onClick={()=>{setError('');setConfigOpen(true)}}>{enRu('Configure OAuth','Настроить OAuth')}</Button></div>
    {config.error ? <><p role="alert">{t('Could not load company GitLab settings.')}</p><Button onClick={config.reload}>{t('Try again')}</Button></> : config.data && <TaskDialog open={configOpen} onOpenChange={o=>{if(!busy)setConfigOpen(o)}} title={t('Company GitLab configuration')}><form className="company-form" key={config.data.versionToken} onSubmit={event => void save(event)}>
      <fieldset disabled={busy}>
        <label className="field"><span>{t('GitLab HTTPS base URL')}</span><input name="instance" type="url" required defaultValue={config.data.instance ?? "https://gitlab.com"} readOnly={config.data.instanceLocked ?? !!config.data.clientId} maxLength={256} /></label>
        <label className="company-checkbox"><input name="enabled" type="checkbox" defaultChecked={config.data.enabled} /><span>{t('Enable GitLab.com')}</span></label>
        <label className="field"><span>{t('OAuth application ID')}</span><input name="clientId" defaultValue={config.data.clientId} maxLength={256} autoComplete="off" /></label>
        <label className="field"><span>{t('OAuth application secret')}</span><input name="clientSecret" type="password" maxLength={4096} autoComplete="new-password" /></label>
        {config.data.hasSecret && <p>{t('A secret is stored on the server. Leave the field empty to keep it.')}</p>}
        <p>{t('Register this callback URL in the GitLab OAuth application:')}</p><code className="gitlab-callback">{config.data.callbackUrl ?? t('The host public origin is not configured.')}</code>
        <p>{t('Changing the OAuth settings or disabling this server requires employees to reconnect.')}</p>
        <Button type="submit">{t('Save GitLab configuration')}</Button>
      </fieldset>{error && <p role="alert">{t(error)}</p>}
    </form>{configOpen && auth.confirmation}</TaskDialog>}
  </div>
}
