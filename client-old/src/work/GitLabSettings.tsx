import { useState, type FormEvent } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { useAccount } from '../auth/AccountContext'
import { ApiError, request } from '../api'
import { useLoad } from '../learning/useLoad'
import { intlLocale, t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { companySend, type Company } from './company-api'

type Connection = { state: 'Disconnected' | 'Connected' | 'PendingReview' | 'ReconnectRequired'; username: string; providerUserId: number | null; lastError: string; configured: boolean; instance?: string }
type Configuration = { enabled: boolean; clientId: string; hasSecret: boolean; versionToken: string; callbackUrl: string | null; instance: string; instanceLocked?: boolean }
type Pending = { ownerId: string; displayName: string; email: string; username: string; providerUserId: number; version: number }
type Permission = { repositoryId: string; name: string; decision: string; error: string; checkedAt: string | null; expiresAt: string | null }
const states = { Disconnected: 'GitLab is disconnected.', Connected: 'GitLab is connected.', PendingReview: 'GitLab identity is awaiting company manager review.', ReconnectRequired: 'GitLab authorization must be renewed.' }
const outcomes: Record<string, string> = {
  connected: 'GitLab is connected.', pending_review: 'GitLab identity is awaiting company manager review.', cancelled: 'GitLab connection was cancelled.',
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
  const company = useLoad(() => request<Company>('/api/v1/organizations/current', undefined, true), base)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState(() => {
    const value = params.get('gitlab')
    return value ? outcomes[value] ?? 'Could not complete the GitLab action. Try again.' : ''
  })
  const [permissions, setPermissions] = useState<Permission[] | null>(null)
  const [confirmDisconnect, setConfirmDisconnect] = useState(false)
  async function action(kind: 'connect' | 'disconnect' | 'sync') {
    setBusy(true); setError(''); setNotice('')
    try {
      if (kind === 'connect') {
        const result = await companySend<{ redirect: string }>(base + '/start' + suffix, {})
        window.location.assign(result.redirect)
      } else if (kind === 'disconnect') {
        const result = await companySend<{ providerRevocationConfirmed: boolean }>(base + '/connection' + suffix, undefined, undefined, 'DELETE')
        setPermissions(null); setConfirmDisconnect(false); connection.reload()
        setNotice(result.providerRevocationConfirmed ? 'GitLab is disconnected.' : 'GitLab is disconnected from Sensei. Revocation in GitLab was not confirmed. Revoke access in GitLab Authorized applications.')
      } else {
        setPermissions(await companySend<Permission[]>(base + '/sync', {})); connection.reload(); setNotice('GitLab permission checks finished.')
      }
    } catch (e) { setError(failure(e)) }
    finally { setBusy(false) }
  }
  return <section className="company-section gitlab-settings" aria-labelledby="gitlab-heading">
    <h2 id="gitlab-heading">{t('GitLab connection')}</h2>
    {instances.error && <><p role="alert">{t('Could not load GitLab servers. Reload the list.')}</p><Button variant="outline" onClick={instances.reload}>{t('Reload GitLab instances')}</Button></>}
    <label className="field" htmlFor="gitlab-instance"><span>{t('GitLab server')}</span></label><select id="gitlab-instance" value={instance} disabled={busy} onChange={e => { setInstance(e.target.value); setPermissions(null); setNotice(''); setError('') }}>
      <option value={empty}>https://gitlab.com</option>{instances.data?.filter(x => x.instanceId !== empty).map(x => <option key={x.instanceId} value={x.instanceId}>{x.instance}</option>)}
      {instance !== empty && !instances.data?.some(x => x.instanceId === instance) && <option value={instance}>{t('New GitLab server')}</option>}
    </select>
    {company.data?.isManager && <Button variant="outline" disabled={busy} onClick={() => { setInstance(crypto.randomUUID()); setPermissions(null); setNotice(''); setError('') }}>{t('Add GitLab server')}</Button>}
    {connection.error ? <><p role="alert">{t('Could not load the GitLab connection.')}</p><Button onClick={connection.reload}>{t('Try again')}</Button></> : !connection.data ?
      <p>{t('Loading GitLab connection…')}</p> : <>
        <p>{t(states[connection.data.state] ?? states.Disconnected)}</p>
        {connection.data.username && <p><a href={`${connection.data.instance ?? "https://gitlab.com"}/${encodeURIComponent(connection.data.username)}`} target="_blank" rel="noreferrer">@{connection.data.username}</a></p>}
        {!connection.data.configured && <p>{t('GitLab is not configured for this company. Contact the company manager.')}</p>}
        <p>{t('Sensei uses read-only GitLab API access for identity and permissions, manager repository discovery, and task context you select. Repository permissions may be reused for five minutes.')}</p>
        {connection.data.state === 'PendingReview' && <p>{t('The corporate email could not be matched to a confirmed GitLab email. The company manager must review the identity.')}</p>}
        <div className="company-inline">
          <Button disabled={busy || !connection.data.configured} onClick={() => void action('connect')}>{t(connection.data.state === 'Disconnected' ? 'Connect GitLab' : 'Renew GitLab authorization')}</Button>
          {connection.data.state === 'Connected' && company.data?.isManager && <Link to={'/work?' + importParams.toString() + '#gitlab-import-heading'}>{t('Import from GitLab')}</Link>}
          {connection.data.state === 'Connected' && <Button variant="outline" disabled={busy} onClick={() => void action('sync')}>{t('Check GitLab permissions')}</Button>}
          {connection.data.state !== 'Disconnected' && <Button variant="outline" disabled={busy} onClick={() => setConfirmDisconnect(true)}>{t('Disconnect GitLab')}</Button>}
        </div>
        {confirmDisconnect && <div className="gitlab-disconnect">
          <p>{t('Disconnecting stops repository access through Sensei immediately. Reconnect GitLab to restore access.')}</p>
          <div className="company-inline"><Button disabled={busy} onClick={() => void action('disconnect')}>{t('Confirm disconnect')}</Button><Button variant="outline" disabled={busy} onClick={() => setConfirmDisconnect(false)}>{t('Cancel')}</Button></div>
        </div>}
      </>}
    {busy && <p>{t('Updating GitLab connection…')}</p>}
    {notice && <p role="status">{t(notice)}</p>}{error && <p role="alert" className="company-error">{t(error)}</p>}
    {permissions && (permissions.length === 0 ? <p>{t('No assigned repositories to check.')}</p> : <ul className="company-rows">{permissions.map(item => <li key={item.repositoryId}>
      <span>{item.name}</span><strong>{t(item.decision === 'Allowed' ? 'Repository access verified.' : item.decision === 'Denied' ? 'GitLab denied repository access.' : 'Repository access could not be verified. Try again.')}</strong>
      {item.expiresAt && <span>{t('Valid until {time}', { time: new Date(item.expiresAt).toLocaleString(intlLocale()) })}</span>}
    </li>)}</ul>)}
    {company.error && <><p role="alert">{t('Could not load company GitLab settings.')}</p><Button onClick={company.reload}>{t('Try again')}</Button></>}
    {company.data?.isManager && <GitLabManager key={instance} base={base} suffix={suffix} onChange={() => { connection.reload(); instances.reload() }} />}
  </section>
}

function GitLabManager({ base, suffix, onChange }: { base: string; suffix: string; onChange: () => void }) {
  const config = useLoad(() => request<Configuration>(base + '/configuration' + suffix, undefined, true), base + suffix)
  const pending = useLoad(async () => {
    const rows = await request<Pending[]>(base + '/pending' + suffix, undefined, true)
    if (!Array.isArray(rows)) throw new Error('invalid_pending_gitlab_identities')
    return rows
  }, base + suffix)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); if (!config.data) return
    const form = event.currentTarget; const fields = new FormData(form)
    setBusy(true); setError(''); setNotice('')
    try {
      await companySend(base + '/configuration' + suffix, { instance: fields.get('instance'), enabled: fields.has('enabled'), clientId: fields.get('clientId'), clientSecret: fields.get('clientSecret') || null }, config.data.versionToken, 'PUT')
      form.reset(); config.reload(); pending.reload(); onChange(); setNotice('GitLab configuration saved.')
    } catch (e) { setError(failure(e, true)) } finally { setBusy(false) }
  }
  async function review(event: FormEvent<HTMLFormElement>, row: Pending) {
    event.preventDefault()
    const fields = new FormData(event.currentTarget)
    const submitter = (event.nativeEvent as SubmitEvent).submitter as HTMLButtonElement | null
    setBusy(true); setError(''); setNotice('')
    try {
      await companySend(base + `/pending/${row.ownerId}` + suffix, { approve: submitter?.value === 'approve', reason: fields.get('reason'), version: row.version })
      pending.reload(); onChange(); setNotice('GitLab identity review saved.')
    } catch (e) { setError(failure(e)) } finally { setBusy(false) }
  }
  return <div className="gitlab-manager">
    <h3>{t('Company GitLab configuration')}</h3>
    {config.error ? <><p role="alert">{t('Could not load company GitLab settings.')}</p><Button onClick={config.reload}>{t('Try again')}</Button></> : config.data && <form className="company-form" key={config.data.versionToken} onSubmit={event => void save(event)}>
      <fieldset disabled={busy}>
        <label className="field"><span>{t('GitLab HTTPS base URL')}</span><input name="instance" type="url" required defaultValue={config.data.instance ?? "https://gitlab.com"} readOnly={config.data.instanceLocked ?? !!config.data.clientId} maxLength={256} /></label>
        <label className="company-checkbox"><input name="enabled" type="checkbox" defaultChecked={config.data.enabled} /><span>{t('Enable GitLab.com')}</span></label>
        <label className="field"><span>{t('OAuth application ID')}</span><input name="clientId" defaultValue={config.data.clientId} maxLength={256} autoComplete="off" /></label>
        <label className="field"><span>{t('OAuth application secret')}</span><input name="clientSecret" type="password" maxLength={4096} autoComplete="new-password" /></label>
        {config.data.hasSecret && <p>{t('A secret is stored on the server. Leave the field empty to keep it.')}</p>}
        <p>{t('Register this callback URL in the GitLab OAuth application:')}</p><code className="gitlab-callback">{config.data.callbackUrl ?? t('The host public origin is not configured.')}</code>
        <p>{t('Changing the OAuth settings or disabling this server requires employees to reconnect.')}</p>
        <Button type="submit">{t('Save GitLab configuration')}</Button>
      </fieldset>
    </form>}
    <h3>{t('GitLab identities awaiting review')}</h3>
    {pending.error ? <><p role="alert">{t('Could not load pending GitLab identities.')}</p><Button onClick={pending.reload}>{t('Try again')}</Button></> : !pending.data ? <p>{t('Loading GitLab identities…')}</p> : pending.data.length === 0 ? <p>{t('No GitLab identities awaiting review.')}</p> : <ul className="company-rows">{pending.data.map(row => <li key={row.ownerId}>
      <strong>{row.displayName}</strong><span>{row.email}</span><span>@{row.username} · {row.providerUserId}</span>
      <form className="company-form" onSubmit={event => void review(event, row)}><fieldset disabled={busy}>
        <label className="field"><span>{t('Identity review reason')}</span><input name="reason" required maxLength={1000} /></label>
        <p>{t('Approve only after checking that this employee owns the displayed GitLab identity. Approval does not grant repository permissions.')}</p>
        <div className="company-inline"><Button type="submit" value="approve">{t('Approve identity')}</Button><Button variant="outline" type="submit" value="reject">{t('Reject identity')}</Button></div>
      </fieldset></form>
    </li>)}</ul>}
    {notice && <p role="status">{t(notice)}</p>}{error && <p role="alert" className="company-error">{t(error)}</p>}
  </div>
}
