import { useState, type FormEvent } from 'react'
import { useAccount } from '../auth/AccountContext'
import { request } from '../api'
import { useLoad } from '../learning/useLoad'
import { t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import './work.css'
import { GitLabSettings } from './GitLabSettings'
import { AccountLinkPanel } from '../settings/AccountLinkPanel'
import { WorkAgentConnections } from './WorkAgentConnections'

type AccountSettings = { displayName: string; versionToken: string }
export function WorkAccountSettings() {
  useLocale()
  const account = useAccount()
  const state = useLoad(() => request<AccountSettings>(`/api/v1/identity/users/${account.id}`, undefined, true), account.id)
  const [busy, setBusy] = useState(false)
  const [status, setStatus] = useState('')
  const [error, setError] = useState('')
  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!state.data) return
    const displayName = new FormData(event.currentTarget).get('displayName') as string
    setBusy(true); setStatus(''); setError('')
    try {
      await request(`/api/v1/identity/users/${account.id}`, { method: 'PUT', headers: { 'If-Match': `"${state.data.versionToken}"` }, body: JSON.stringify({ displayName, uiLocale: account.uiLocale, answerLanguage: account.answerLanguage, timeZone: account.timeZone }) }, true)
      state.reload(); setStatus('Account settings saved.'); window.dispatchEvent(new Event('sensei-account-updated'))
    } catch { setError('Could not save account settings. Reload and try again.') }
    finally { setBusy(false) }
  }
  return <section className="work-account-settings">
    <h2>{t('Work account')}</h2><p>{account.email}</p><p>{t('Work accounts require a connection.')}</p>
    {state.error ? <><p role="alert">{t('Could not load account settings.')}</p><Button onClick={state.reload}>{t('Try again')}</Button></> : !state.data ? <p role="status">{t('Loading account settings…')}</p> :
      <form key={state.data.versionToken} onSubmit={event => void save(event)}>
        <label className="field"><span>{t('Display name')}</span><input name="displayName" defaultValue={state.data.displayName} required maxLength={200} disabled={busy} autoComplete="name" /></label>
        <Button type="submit" disabled={busy}>{t(busy ? 'Saving…' : 'Save changes')}</Button>
      </form>}
    {status && <p role="status">{t(status)}</p>}{error && <p role="alert">{t(error)}</p>}
    <GitLabSettings />
    <WorkAgentConnections />
    <AccountLinkPanel />
  </section>
}
