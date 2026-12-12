import { LoadingState, Spinner } from '../components/ui/loading'
import { LanguagePicker } from '../i18n/LanguagePicker'
import { t, useLocale } from '../i18n'
import { type FormEvent, type ReactNode, useCallback, useEffect, useRef, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { ArrowRight, Moon, Sun } from 'lucide-react'
import { ApiError, request, resetCsrf, setAuthenticatedOwner } from '../api'
import { Button } from '../components/ui/button'
import { loadAppearance, setAppearance } from '../theme/appearance'
import './auth.css'
import { AccountContext, useAccount, type Account } from './AccountContext'
import { notifyAccounts } from './external'
import { ProviderSignIn } from './ExternalAuthentication'
import { exportWorkspace, LAST_OWNER, offlineAccount, workspace } from '../offline/store'

export function AuthGate({ children }: { children: ReactNode }) {
  useLocale();
  const [account, setAccount] = useState<Account | null>(null)
  const [pending, setPending] = useState(true)
  const [error, setError] = useState('')
  const generation = useRef(0)
  const accept = useCallback((next: Account | null) => {
    generation.current++
    if (next?.accountType === 'Work') localStorage.removeItem(LAST_OWNER)
    setAuthenticatedOwner(next?.id ?? '', next?.accountType ?? 'Personal')
    setAccount(next)
    setPending(false)
    setError('')
  }, [])
  const refresh = useCallback(async () => {
    const version = ++generation.current
    try {
      const next = await request<Account>('/api/v1/auth/me')
      if (version === generation.current) {
        if (localStorage.getItem('sensei-local-locked') === next.id) accept(null)
        else {
          if (next.accountType !== 'Work' && (await workspace(next.id).catch(() => undefined))?.enabled) localStorage.setItem(LAST_OWNER, next.id)
          else if (localStorage.getItem(LAST_OWNER) !== next.id) localStorage.removeItem(LAST_OWNER)
          if (version === generation.current) accept(next)
        }
      }
    } catch (err) {
      if (version !== generation.current) return
      const cached = await offlineAccount()
      if (version !== generation.current) return
      if (cached) { accept(cached); setError('Using learning saved on this device. Sign in online before synchronization.') }
      else if (err instanceof ApiError && err.status === 401) accept(null)
      else { setError('Could not verify your session. Reconnect and retry.'); setPending(false) }
    }
  }, [accept])
  useEffect(() => {
    // Unlock opted-in device learning before any network result; verification continues separately.
    void offlineAccount().then(cached => { if (cached && generation.current === 0) accept(cached); void refresh() })
    const channel = typeof BroadcastChannel === 'undefined' ? null : new BroadcastChannel('sensei-account')
    const changed = () => { accept(null); void refresh() }
    const expired = () => { void refresh() }
    const signIn = () => { accept(null) }
    const focused = () => { void refresh() }
    if (channel) channel.onmessage = changed
    window.addEventListener('focus', focused)
    window.addEventListener('sensei-account-updated', focused)
    window.addEventListener('sensei-session-expired', expired)
    window.addEventListener('sensei-online-sign-in', signIn)
    return () => { generation.current++; channel?.close(); window.removeEventListener('focus', focused); window.removeEventListener('sensei-account-updated', focused); window.removeEventListener('sensei-session-expired', expired); window.removeEventListener('sensei-online-sign-in', signIn) }
  }, [accept, refresh])
  if (pending) return <main className="auth-shell"><div className="page-language"><LanguagePicker /></div><section className="auth-form-panel"><LoadingState label={t("Checking sign-in…")} layout="form" /></section></main>
  if (error && !account) return <main className="auth-shell"><div className="page-language"><LanguagePicker /></div><section className="auth-form-panel"><h1>{t("Could not connect")}</h1><p role="alert">{t(error)}</p><Button onClick={() => void refresh()}>{t("Retry connection")}</Button></section></main>
  if (!account) return <SignInForm onSignedIn={next => { localStorage.removeItem('sensei-local-locked'); resetCsrf(); accept(next); void workspace(next.id).then(value => { if (next.accountType !== 'Work' && value?.enabled) localStorage.setItem(LAST_OWNER, next.id) }).catch(() => undefined); notifyAccounts() }} onContinueOffline={() => { void offlineAccount().then(next => { if (next) accept(next) }) }} />
  return <AccountContext.Provider key={account.id} value={account}><div>{error && <div className="auth-connection-notice" role="alert">{t(error)}<Button variant="ghost" onClick={() => void refresh()}>{t("Retry connection")}</Button></div>}{children}</div></AccountContext.Provider>
}

function SignInForm({ onSignedIn, onContinueOffline }: { onSignedIn: (account: Account) => void; onContinueOffline: () => void }) {
  const locale = useLocale();
  const [register, setRegister] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [appearance, updateAppearance] = useState(loadAppearance)
  useEffect(() => { document.title = `${t(register ? 'Create account' : 'Sign in')} · Sensei++` }, [register, locale])
  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const data = new FormData(event.currentTarget)
    setBusy(true); setError('')
    try {
      const body = { email: String(data.get('email')), password: String(data.get('password')), ...(register ? { displayName: String(data.get('displayName')), timeZone: Intl.DateTimeFormat().resolvedOptions().timeZone } : {}) }
      const account = await request<Account>(`/api/v1/auth/${register ? 'register' : 'login'}`, { method: 'POST', body: JSON.stringify(body) })
      onSignedIn(account)
    } catch (err) { setError(err instanceof Error ? err.message : 'Could not sign in. Please retry.') }
    finally { setBusy(false) }
  }
  return <main className="auth-shell">
    <header className="auth-header"><Link className="brand" to="/"><span className="brand-mark" aria-hidden="true" /><span className="brand-name">Sensei<span>++</span></span></Link><div className="auth-header-actions"><LanguagePicker /><Button variant="ghost" onClick={() => { const next = appearance === 'coastal' ? 'coastal-night' : 'coastal'; setAppearance(next); updateAppearance(next) }}>{appearance === 'coastal' ? <Moon size={18} /> : <Sun size={18} />} {appearance === 'coastal' ? t("Night") : t("Day")}</Button></div></header>
    <div className="auth-layout professional-auth"><section className="auth-intro"><h1>{t("Learning and code checks")}</h1><p>{t("Read C# and .NET materials and view your code checks.")}</p></section>
    <section className="auth-form-panel" aria-labelledby="auth-title"><h2 id="auth-title">{register ? t("Create your account") : t("Sign in to Sensei++")}</h2>
      <ProviderSignIn disabled={busy} />
      <form className="editor-form" onSubmit={submit}>
        {register && <label className="field"><span>{t("Display name")}</span><input name="displayName" autoComplete="name" maxLength={200} required disabled={busy} /></label>}
        <label className="field"><span>{t("Email")}</span><input name="email" type="email" autoComplete="username" maxLength={256} required disabled={busy} /></label>
        <label className="field"><span>{t("Password")}</span><input name="password" type="password" aria-label={t("Password")} aria-describedby={register ? 'password-guidance' : undefined} autoComplete={register ? 'new-password' : 'current-password'} minLength={register ? 12 : undefined} maxLength={256} required disabled={busy} />{register && <small id="password-guidance">{t("At least 12 characters, including uppercase, lowercase, a number, and a symbol.")}</small>}</label>
        {error && <p className="auth-error" role="alert">{t(error)}</p>}
        <Button className="primary-button" type="submit" disabled={busy} aria-busy={busy}>{busy && <Spinner data-icon="inline-start" />}{register ? t("Create account") : t("Sign in")}{!busy && <ArrowRight size={18} />}</Button>
      </form>
      <div className="auth-switch"><span>{register ? t("Already have an account?") : t("New to this installation?")}</span><Button variant="ghost" disabled={busy} onClick={() => { setRegister(!register); setError('') }}>{register ? t("Sign in") : t("Create account")}</Button></div>
      <p className="auth-footnote"><Link to="/company/request">{t('Request a company account')}</Link></p>
      {localStorage.getItem(LAST_OWNER) && <Button variant="ghost" onClick={onContinueOffline}>{t("Continue downloaded learning")}</Button>}
    </section></div>
  </main>
}

export function SignOutPage() {
  useLocale();
  const account = useAccount()
  const navigate = useNavigate()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [pendingCount, setPendingCount] = useState(0)
  useEffect(() => { void workspace(account.id).then(value => setPendingCount(value?.operations.length ?? 0)).catch(() => undefined) }, [account.id])
  const lock = () => {
    localStorage.removeItem(LAST_OWNER); localStorage.setItem('sensei-local-locked', account.id)
    setAuthenticatedOwner(''); resetCsrf(); notifyAccounts()
    window.dispatchEvent(new Event('sensei-session-expired'))
    navigate('/', { replace: true })
  }
  const signOut = async () => {
    setBusy(true); setError('')
    try {
      await request('/api/v1/auth/logout', { method: 'POST' }, true)
      lock()
    } catch (err) { setError(err instanceof Error ? err.message : 'Could not sign out. Please retry.') }
    finally { setBusy(false) }
  }
  return <main className="auth-shell">
    <div className="page-language"><LanguagePicker /></div>
    <section className="auth-form-panel sign-out-panel">
      <h1>{t("Sign out?")}</h1>
      <p>{t("Signed in as ")}{account.email}{t(". Your saved work will be here when you return.")}</p>
      {pendingCount > 0 && <div role="status">
        <p>{pendingCount} {t(" operations are saved only on this device. Sync or export them before removing local data. Signing out keeps these records for this account.")}</p>
        <div className="sign-out-recovery">
          <Button variant="secondary" onClick={() => void exportWorkspace(account.id).catch(e => setError((e as Error).message))}>{t("Export pending work")}</Button>
          <Link to="/settings#accessability">{t("Open synchronization")}</Link>
        </div>
      </div>}
      {error && <p role="alert">{t(error)}</p>}
      <div className="sign-out-actions">
        <Button className="primary-button" disabled={busy} onClick={() => void signOut()}>{busy ? t("Signing out…") : t("Confirm sign out")}</Button>
        <Button variant="ghost" disabled={busy} onClick={() => navigate('/')}>{t("Back to home")}</Button>
      </div>
    </section>
  </main>
}
