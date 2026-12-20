import { useCallback, useEffect, useRef, useState, lazy, Suspense, type FormEvent } from 'react'
import { Link, Navigate, NavLink, Route, Routes } from 'react-router-dom'
import { Workflow, BookOpen, Building2, ChartNoAxesCombined, History, LogOut, Menu, Moon, ShieldCheck, Sun, Tags, Users, X } from 'lucide-react'
import { ApiError, request, resetCsrf, setAuthenticatedOwner } from '../../client/src/api'
import type { Account } from '@sensei/web-contracts'
import { notifyAccounts } from '../../client/src/auth/external'
import { LanguagePicker } from '../../client/src/i18n/LanguagePicker'
import { loadAppearance, setAppearance } from '../../client/src/theme/appearance'
import { admin } from './api'
import type { StaffSession } from './contracts'
import { Button, ErrorNotice, Field, Loading } from './common'
import { useAdminText } from './i18n'
const PracticeEditor = lazy(() => import('./PracticeEditor'))
const ContentPage = lazy(() => import('./ContentPage').then(m => ({ default: m.ContentPage })))
const DraftPage = lazy(() => import('./ContentPage').then(m => ({ default: m.DraftPage })))
const NewMaterialPage = lazy(() => import('./ContentPage').then(m => ({ default: m.NewMaterialPage })))
const TopicsPage = lazy(() => import('./TopicsPage').then(m => ({ default: m.TopicsPage })))
const UsersPage = lazy(() => import('./UsersPage').then(m => ({ default: m.UsersPage })))
const AnalyticsPage = lazy(() => import('./AnalyticsPage').then(m => ({ default: m.AnalyticsPage })))
const HistoryPage = lazy(() => import('./HistoryPage').then(m => ({ default: m.HistoryPage })))
const CompaniesPage = lazy(() => import('./CompaniesPage').then(m => ({ default: m.CompaniesPage })))

type State = { kind: 'loading' } | { kind: 'signin' } | { kind: 'denied'; account: Account } | { kind: 'ready'; session: StaffSession } | { kind: 'error'; message: string }
const learnerUrl = import.meta.env.VITE_LEARNER_URL ?? (['localhost', '127.0.0.1'].includes(window.location.hostname) ? `${window.location.protocol}//${window.location.hostname}:5173` : '/')
export default function App() {
  const t = useAdminText(), [state, setState] = useState<State>({ kind: 'loading' }), generation = useRef(0)
  const refresh = useCallback(async () => {
    const version = ++generation.current
    try {
      const account = await request<Account>('/api/v1/auth/me'); if (version !== generation.current) return
      setAuthenticatedOwner(account.id)
      try { const session = await admin.session(); if (version === generation.current) setState({ kind: 'ready', session }) }
      catch (e) { if (version !== generation.current) return; if (e instanceof ApiError && e.status === 403) setState({ kind: 'denied', account }); else throw e }
    } catch (e) {
      if (version !== generation.current) return
      if (e instanceof ApiError && e.status === 401) { setAuthenticatedOwner(''); setState({ kind: 'signin' }) }
      else setState({ kind: 'error', message: e instanceof Error ? e.message : 'Could not connect. Reconnect and retry.' })
    }
  }, [])
  useEffect(() => {
    void refresh(); const channel = typeof BroadcastChannel === 'undefined' ? null : new BroadcastChannel('sensei-account')
    const changed = () => { void refresh() }; channel?.addEventListener('message', changed)
    window.addEventListener('focus', changed); window.addEventListener('sensei-session-expired', changed)
    return () => { generation.current++; channel?.close(); window.removeEventListener('focus', changed); window.removeEventListener('sensei-session-expired', changed) }
  }, [refresh])
  async function logout() {
    generation.current++
    try { await request('/api/v1/auth/logout', { method: 'POST' }) } catch (e) { if (!(e instanceof ApiError && [401, 403].includes(e.status))) { setState({ kind: 'error', message: e instanceof Error ? e.message : 'Could not connect. Reconnect and retry.' }); return } }
    setAuthenticatedOwner(''); resetCsrf(); notifyAccounts(); setState({ kind: 'signin' })
  }
  if (state.kind === 'loading') return <main className="admin-auth"><h1>{t('Opening administration…')}</h1><Loading /></main>
  if (state.kind === 'signin') return <SignIn onSignedIn={() => void refresh()} />
  if (state.kind === 'error') return <main className="admin-auth"><h1>{t('Administration')}</h1><ErrorNotice message={state.message} retry={() => void refresh()} /><Button variant="secondary" onClick={() => setState({ kind: 'signin' })}>{t('Sign in')}</Button></main>
  if (state.kind === 'denied') return <main className="admin-auth"><ShieldCheck size={34} /><h1>{t('Staff access required')}</h1><p>{state.account.email}</p><p>{t('This account does not have Editor or Admin access.')}</p><div className="admin-actions"><a href={learnerUrl}>{t('Open learner app')}</a><Button variant="secondary" onClick={() => void logout()}>{t('Sign out')}</Button></div></main>
  return <Shell session={state.session} onSignOut={() => void logout()} />
}
function SignIn({ onSignedIn }: { onSignedIn: () => void }) {
  const t = useAdminText(), [busy, setBusy] = useState(false), [error, setError] = useState('')
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); const data = new FormData(event.currentTarget); setBusy(true); setError('')
    try { const account = await request<Account>('/api/v1/auth/login', { method: 'POST', body: JSON.stringify({ email: String(data.get('email')), password: String(data.get('password')) }) }); resetCsrf(); setAuthenticatedOwner(account.id); notifyAccounts(); onSignedIn() }
    catch (e) { setError(e instanceof Error ? e.message : 'Could not connect. Reconnect and retry.') } finally { setBusy(false) }
  }
  return <main className="admin-auth"><div className="admin-auth-brand"><ShieldCheck size={32} /><span>Sensei++</span><LanguagePicker /></div><h1>{t('Sign in to administration')}</h1><p>{t('Use your existing Sensei++ staff account.')}</p><ErrorNotice message={error} /><form className="admin-form" onSubmit={event => void submit(event)}><fieldset disabled={busy}><Field label={t('Email')}><input name="email" type="email" autoComplete="username" maxLength={256} required /></Field><Field label={t('Password')}><input name="password" type="password" autoComplete="current-password" maxLength={256} required /></Field><Button type="submit">{t(busy ? 'Loading…' : 'Sign in')}</Button></fieldset></form><p className="admin-note">{t('For a connected provider, sign in through the learner app, then return to this tab.')}</p><a href={learnerUrl} target="_blank" rel="noreferrer">{t('Sign in through learner app')}</a></main>
}
function Shell({ session, onSignOut }: { session: StaffSession; onSignOut: () => void }) {
  const t = useAdminText(), [open, setOpen] = useState(false), [appearance, updateAppearance] = useState(loadAppearance)
  const isAdmin = session.role === 'Admin'
  const links = [{ path: '/content', label: 'Materials & exercises', icon: BookOpen }, { path: '/practice', label: 'Practice builder', icon: Workflow }, { path: '/topics', label: 'Topics', icon: Tags }, ...(isAdmin ? [{ path: '/companies', label: 'Companies', icon: Building2 }, { path: '/users', label: 'Users', icon: Users }, { path: '/analytics', label: 'Analytics', icon: ChartNoAxesCombined }] : []), { path: '/history', label: 'History', icon: History }]
  return <div className="admin-shell"><a className="skip-link" href="#admin-main">{t('Skip to content')}</a><aside className="admin-sidebar"><div className="admin-sidebar-heading"><Link className="admin-brand" to="/"><ShieldCheck size={29} /><span>Sensei<span>++</span></span></Link><Button className="admin-menu-toggle" variant="ghost" aria-expanded={open} aria-controls="admin-navigation" aria-label={t('Menu')} onClick={() => setOpen(!open)}>{open ? <X size={20} /> : <Menu size={20} />}</Button></div>
    <p className="admin-workspace-label">{t('Administration')} <span className="admin-badge">{t(session.role)}</span></p><nav id="admin-navigation" className="admin-navigation" data-open={open} aria-label={t('Administration')}>{links.map(({ path, label, icon: Icon }) => <NavLink key={path} className={({ isActive }) => `admin-nav-link${isActive ? ' is-active' : ''}`} to={path} onClick={() => setOpen(false)}><Icon size={19} /><span>{t(label)}</span></NavLink>)}</nav><div className="admin-sidebar-bottom"><a href={learnerUrl}>{t('Open learner app')}</a><p>{session.account.displayName}<small>{session.account.email}</small></p></div></aside>
    <div className="admin-workspace"><header className="admin-topbar"><span>{t('Staff workspace')}</span><div className="admin-actions"><LanguagePicker /><Button variant="ghost" aria-label={t('Night appearance')} aria-pressed={appearance === 'coastal-night'} onClick={() => { const next = appearance === 'coastal' ? 'coastal-night' : 'coastal'; setAppearance(next); updateAppearance(next) }}>{appearance === 'coastal' ? <Moon size={17} /> : <Sun size={17} />}</Button><Button variant="ghost" onClick={onSignOut}><LogOut size={17} />{t('Sign out')}</Button></div></header>
      <main id="admin-main" className="admin-main"><Suspense fallback={<Loading />}><Routes><Route path="/" element={<Navigate replace to={isAdmin ? '/analytics' : '/content'} />} /><Route path="/content" element={<ContentPage />} /><Route path="/content/new" element={<NewMaterialPage />} /><Route path="/content/:id" element={<DraftPage />} /><Route path="/practice" element={<PracticeEditor />} /><Route path="/topics" element={<TopicsPage />} /><Route path="/companies" element={isAdmin ? <CompaniesPage /> : <Navigate replace to="/content" />} /><Route path="/users" element={isAdmin ? <UsersPage /> : <Navigate replace to="/content" />} /><Route path="/analytics" element={isAdmin ? <AnalyticsPage /> : <Navigate replace to="/content" />} /><Route path="/history" element={<HistoryPage />} /><Route path="*" element={<Navigate replace to="/" />} /></Routes></Suspense></main>
    </div></div>
}
