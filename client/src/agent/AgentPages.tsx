import { Spinner } from '../components/ui/loading'
import { LanguagePicker } from '../i18n/LanguagePicker'
import { t, useLocale, intlLocale } from '../i18n'
import { useEffect, useState } from 'react'
import { Link, Navigate, useLocation, useNavigate } from 'react-router-dom'
import { ShieldCheck, ArrowRight, CloudOff, Unplug } from 'lucide-react'
import { ApiError, request } from '../api'
import { useAccount } from '../auth/AccountContext'
import { AccountConfirmation } from '../auth/ExternalAuthentication'
import { startExternal, type AuthenticationMethods, type Provider } from '../auth/external'
import { safeExternalUrl } from '../lib/safeExternalUrl'
import { Button } from '../components/ui/button'
import './agent.css'

type Consent = { clientName: string; scopes: string[]; account: string }
type Connection = { id: string; createdAt: string; expiresAt: string; revoked: boolean; clientName?: string }

export function ConnectionsRedirect() {
  const { search, hash } = useLocation()
  return <Navigate to={`/settings${search}${hash}`} replace />
}

export function AgentConsentPage({ work: forcedWork = false, automatic = false }: { work?: boolean; automatic?: boolean }) {
  useLocale();
  const account = useAccount()
  const params = new URLSearchParams(window.location.search)
  const work = forcedWork || (automatic && account.accountType === 'Work')
  const consentPath = automatic ? 'agent-cli-consent' : work ? 'work-cli-consent' : 'cli-consent'
  const ticket = params.get('request') ?? ''
  const [consent, setConsent] = useState<Consent | null>(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  useEffect(() => {
    if (work && account.accountType !== 'Work') return
    let active = true
    request<Consent>(`/api/v1/auth/${consentPath}/${encodeURIComponent(ticket)}`).then(value => { if (active) setConsent(value) }).catch(() => { if (active) setError('This connection request has expired. Start sign-in again from the app or CLI.') })
    return () => { active = false }
  }, [ticket, work, consentPath, account.accountType])
  const mobile = consent?.clientName === "Sensei++ Android"
  const decide = async (approve: boolean) => {
    setBusy(true); setError('')
    try {
      const result = await request<{ redirect: string }>(`/api/v1/auth/${consentPath}/${encodeURIComponent(ticket)}`, { method: 'POST', body: JSON.stringify(automatic ? { approve, reviewedAccount: consent?.account } : { approve }) }, true)
      if (!result.redirect.startsWith('/connect/authorize?')) throw new Error('Invalid authorization response')
      window.location.assign(result.redirect)
    } catch { setError('Could not complete this connection. Retry sign-in from the app or CLI.'); setBusy(false) }
  }
  if (work && account.accountType !== 'Work') return <main className="agent-shell"><p role="alert">{t('A Work account is required. Sign out, then restart Work sign-in from the CLI.')}</p><Link to="/sign-out">{t('Sign out')}</Link></main>
  return <main className="agent-shell"><div className="page-language"><LanguagePicker /></div><Link className="agent-back" to="/">{t("Sensei++ / Connections")}</Link><section className="agent-panel">
    {!work && <p className="eyebrow">{t("A deliberate connection")}</p>}<ShieldCheck size={36} /><h1>{work ? t('Connect Work agent') : mobile ? t("Connect Sensei++ on Android") : t("Connect your local evidence agent")}</h1>
    <p>{t("Signed in as ")}<strong>{account.email}</strong>{t(". Connect only the sign-in you just started.")}</p>
    {consent && <><h2>{consent.clientName}</h2><ul className="agent-permissions">{consent.scopes.some(scope => scope === 'openid' || scope === 'profile') && <li>{t("Identify your account and read your display name.")}</li>}{consent.scopes.includes('learning:read') && <li>{t("Browse learning material and read your saved practice.")}</li>}{consent.scopes.includes('learning:practice') && <li>{t("Save answers, use hints, and complete your practice sessions.")}</li>}{consent.scopes.includes('account:read') && <li>{t("Read your account profile.")}</li>}{consent.scopes.includes('concepts:read') && <li>{t("Read the concept catalog.")}</li>}{consent.scopes.includes('code-checks:write') && <li>{t("Sync completed code checks and update your knowledge estimates and learning recommendations.")}</li>}{consent.scopes.includes('work:reports:write') && <li>{t('Submit final Work reports only after an exact preview and confirmation.')}</li>}{consent.scopes.includes('offline_access') && <li>{t("Stay connected until you sign out, revoke access or the connection expires.")}</li>}</ul>
      {work && <p>{t('Obtain the company model key only for repositories you can access. Model requests go directly from the device to the company-configured endpoint.')}</p>}
      {work && <p>{t('Signing out stops local requests. A copied shared key remains valid until the company revokes it at the provider.')}</p>}
      <div className="agent-boundary"><CloudOff size={20} /><p>{work ? t('The model key stays in process memory. This connection does not grant access to Personal history or company management.') : mobile ? t("Your practice is saved to your account. This connection cannot author content or import work.") : consent.scopes.includes('code-checks:write') ? t("Watching stays local. Completed code checks are sent only when you sync them and contribute to your knowledge estimates.") : t("Watching stays local. This connection can read the concept catalog; code check synchronization requires a new connection.")}</p></div>
      <div className="agent-actions"><Button disabled={busy} className="primary-button" onClick={() => void decide(true)}>{busy && <Spinner data-icon="inline-start" />}{t("Allow this connection")}{!busy && <ArrowRight size={17} />}</Button><Button disabled={busy} variant="ghost" onClick={() => void decide(false)}>{t("Decline")}</Button></div></>}
    {error && <p role="alert">{t(error)}</p>}
  </section></main>
}

export function ConnectionsPage({ embedded = false }: { embedded?: boolean }) {
  useLocale();
  const navigate = useNavigate()
  const [connections, setConnections] = useState<Connection[]>([])
  const [methods, setMethods] = useState<AuthenticationMethods | null>(null)
  const [providers, setProviders] = useState<Provider[]>([])
  const [selected, setSelected] = useState<{ kind: 'revoke' | 'disconnect' | 'link'; value: string } | null>(null)
  const [confirm, setConfirm] = useState(false)
  const [reload, setReload] = useState(0)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  useEffect(() => {
    let active = true
    Promise.all([request<Connection[]>('/api/v1/auth/connections', undefined, true), request<AuthenticationMethods>('/api/v1/auth/methods', undefined, true), request<Provider[]>('/api/v1/auth/providers')])
      .then(([agents, accountMethods, available]) => { if (active) { setConnections(agents); setMethods(accountMethods); setProviders(available); setError('') } })
      .catch(() => { if (active) setError('Could not load connections. Reconnect and retry.') })
    return () => { active = false }
  }, [reload])
  const perform = async () => {
    if (!selected) return
    setBusy(true); setError('')
    try {
      if (selected.kind === 'link') { await startExternal(selected.value, 'link', '/settings'); return }
      const path = selected.kind === 'revoke' ? `/api/v1/auth/connections/${selected.value}/revoke` : `/api/v1/auth/external/${selected.value}/disconnect`
      await request(path, { method: 'POST' }, true)
      setSelected(null); setConfirm(false); setReload(value => value + 1)
    } catch (err) { setError(err instanceof Error ? err.message : 'Could not change this connection. Retry.') }
    finally { setBusy(false) }
  }
  const continueAction = async () => {
    setBusy(true); setError('')
    try { await request('/api/v1/auth/reauthentication', undefined, true); await perform() }
    catch (err) { if (err instanceof ApiError && err.status === 403) setConfirm(true); else setError(err instanceof Error ? err.message : 'Could not confirm your account.') }
    finally { setBusy(false) }
  }
  const refreshProfile = async (provider: string) => {
    setBusy(true); setError('')
    try { await startExternal(provider, 'refresh', '/settings') }
    catch (err) { setError(err instanceof Error ? err.message : 'Could not refresh this profile.'); setBusy(false) }
  }
  const choose = (action: NonNullable<typeof selected>) => { setSelected(action); setConfirm(false); setError('') }
  const Container = embedded ? 'section' : 'main'
  return <Container className={embedded ? 'settings-connections' : 'agent-shell'}>
    {!embedded && <><div className="page-language"><LanguagePicker /></div><Link className="agent-back" to="/">{t("← Workspace")}</Link></>}
    <header>{embedded ? <h2>{t("Connections")}</h2> : <h1>{t("Connections")}</h1>}<p>{t("Manage how you sign in and which evidence agents can access your account.")}</p></header>
    {error && <p className="auth-error" role="alert">{t(error)} <Button variant="ghost" onClick={() => setReload(value => value + 1)}>{t("Reload connections")}</Button></p>}
    {methods && <section aria-labelledby="signin-profiles-title"><h2 id="signin-profiles-title">{t("Sign-in profiles")}</h2><p>{methods.hasPassword ? t("Email and password are available for this account.") : t("You sign in through a connected provider.")}</p>
      <div className="agent-connection-list">{methods.profiles.map(profile => <article className="agent-panel" key={profile.provider}><header><ShieldCheck size={22} aria-hidden="true" /><h2>{profile.provider}</h2><span className="status-pill">{profile.enabled ? t("Connected profile") : t("Provider disabled")}</span></header>
        <p><strong>{profile.displayName}</strong>{profile.username && <> · @{profile.username}</>}</p>
        {safeExternalUrl(profile.profileUrl ?? undefined) && <a className="library-link" href={safeExternalUrl(profile.profileUrl ?? undefined)} target="_blank" rel="noopener noreferrer">{t("View GitHub profile")}</a>}
        <p className="connection-date">{t("Connected ")}{new Date(profile.connectedAt).toLocaleDateString(intlLocale())} {t(" · Refreshed ")}{new Date(profile.refreshedAt).toLocaleDateString(intlLocale())}</p>
        {profile.provider === 'GitHub' && <p className="connection-boundary">{t("Profile connection only. Work import and assessment are not enabled.")}</p>}
        <div className="agent-actions"><Button variant="outline" disabled={busy || !profile.enabled} onClick={() => void refreshProfile(profile.provider)}>{t("Refresh profile")}</Button><Button variant="ghost" disabled={busy} onClick={() => choose({ kind: 'disconnect', value: profile.provider })}>{t("Disconnect ")}{profile.provider}</Button></div>
      </article>)}</div>
      <div className="agent-actions">{providers.filter(provider => !methods.profiles.some(profile => profile.provider === provider.provider)).map(provider => <Button key={provider.provider} variant="outline" disabled={busy} onClick={() => choose({ kind: 'link', value: provider.provider })}>{t("Connect ")}{provider.displayName}</Button>)}</div>
      {!providers.length && <p>{t("External sign-in providers are not enabled on this installation.")}</p>}
    </section>}
    {selected && !confirm && <section className="agent-panel"><h2>{selected.kind === 'revoke' ? t("Revoke connection") : selected.kind === 'link' ? t("Connect {v0}", { v0: selected.value }) : t("Disconnect {v0}", { v0: selected.value })}</h2><p>{selected.kind === 'link' ? t("Choose the provider account you want to connect. Your existing workspace stays attached to this account.") : t("Your saved work stays in this workspace.")}</p><div className="agent-actions"><Button disabled={busy} onClick={() => void continueAction()}>{busy && <Spinner data-icon="inline-start" />}{selected.kind === 'link' ? t("Continue to provider") : t("Confirm change")}</Button><Button variant="ghost" disabled={busy} onClick={() => setSelected(null)}>{t("Cancel")}</Button></div></section>}
    {confirm && methods && <AccountConfirmation methods={methods} onConfirmed={perform} onCancel={() => { setSelected(null); setConfirm(false) }} />}
    <section aria-labelledby="evidence-agents-title"><h2 id="evidence-agents-title">{t("Connected applications")}</h2><div className="agent-connection-list">{connections.map(item => <article className="agent-panel" key={item.id}><header><Unplug size={22} /><h2>{item.clientName ?? t("Local evidence agent")}</h2><span className="status-pill">{item.revoked ? t("Revoked") : new Date(item.expiresAt) <= new Date() ? t("Expired") : t("Connected")}</span></header><p>{t("Connected ")}{new Date(item.createdAt).toLocaleDateString(intlLocale())} {t(" · Expires ")}{new Date(item.expiresAt).toLocaleDateString(intlLocale())}</p>{!item.revoked && <Button variant="ghost" disabled={busy} onClick={() => choose({ kind: 'revoke', value: item.id })}>{t("Revoke connection")}</Button>}</article>)}{connections.length === 0 && methods && <p>{t("No CLI connections yet. Start with ")}<code>auth login --server URL</code> {t(" in the agent.")}</p>}</div></section>
    {!embedded && <Button variant="ghost" onClick={() => navigate('/')}>{t("Back to workspace")}</Button>}
  </Container>
}
