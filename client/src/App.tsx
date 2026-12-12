import { SectionBoundary } from './SectionBoundary'
import { useShellResource, type ShellResource } from './useShellResource'
import { PendingIndicator, Skeleton, LoadingState } from './components/ui/loading'
import { Settings as SettingsIcon } from 'lucide-react'
import './shell-v2.css'
import { CompanyInboxPage } from './work/CompanyOnboarding'
import { WorkPage } from './work/WorkPage'
import { AccountMenu } from './components/AccountMenu'
import { t, useLocale } from './i18n'
import { lazy, Suspense, type ReactNode, useCallback, useEffect, useRef, useState } from 'react'
import {
  ArrowRight,
  BookOpen,
  BriefcaseBusiness,
  Dumbbell,
  ChevronRight,
  CloudOff,
  Home,
  Menu,
  Mail,
  Mic,
  RefreshCw,
  ShieldCheck,
  UserRound,
  X,
} from 'lucide-react'
import { api, request } from './api'
import type { Concept } from './types'
import { Link, Navigate, NavLink, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { useAccount } from './auth/AccountContext'
import { loadAppearance, setAppearance } from './theme/appearance'
import { Button } from './components/ui/button'
// Keep the shared cascade stable regardless of which route loads first.
import './learning/learning.css'
import './learning/materials.css'
import { WorkProfilePage } from './work/WorkProfilePage'
import type { DeveloperProfile } from './profile/ProfilePage'
import './profile/profile.css'
import { SettingsPage } from './settings/SettingsPage'
import { PracticePage } from './practice/PracticePage'
import { InterviewsPage } from './interviews/InterviewsPage'
import { interviews } from './interviews/api'
import { KnowledgeChangeList } from './learning/KnowledgeChanges'
import { all } from './learning/api'
import type { Topic } from './learning/contracts'

const LearningPage = lazy(() => import('./learning/LearningPage').then(m => ({ default: m.LearningPage })))
const ProfilePage = lazy(() => import('./profile/ProfilePage').then(m => ({ default: m.ProfilePage })))
const ConceptPage = lazy(() => import('./profile/ConceptKnowledge').then(m => ({ default: m.ConceptPage })))

type DashboardProfile = Pick<DeveloperProfile, 'account' | 'statistics' | 'recentChanges'>
type ProfileSnapshot = DashboardProfile & { detail?: DeveloperProfile }
type DashboardTopics = { count: number; first?: Concept }

async function dashboardTopics(): Promise<DashboardTopics> {
  const summary: DashboardTopics = { count: 0 }
  for (const { concept } of await all<Topic>('learning/topics')) {
    if (!concept.isActive) continue
    summary.first ??= concept
    summary.count++
  }
  return summary
}

type View = 'home' | 'learn' | 'practice' | 'interviews' | 'profile' | 'settings' | 'work' | 'invitations'

const viewMeta: Record<View, { label: string; eyebrow: string; title: string; icon: typeof Home }> = {
  home: { label: 'Home', eyebrow: 'Your workbench', title: 'Home', icon: Home },
  learn: { label: 'Learn', eyebrow: 'Learning workspace', title: 'Learning', icon: BookOpen },
  practice: { label: 'Practice', eyebrow: '', title: 'Practice', icon: Dumbbell },
  interviews: { label: 'Interviews', eyebrow: '', title: 'Interview practice', icon: Mic },
  profile: { label: 'Profile', eyebrow: '', title: 'Profile', icon: UserRound },
  invitations: { label: 'Company invitations', eyebrow: '', title: 'Company invitations', icon: Mail },
  work: { label: 'Work', eyebrow: '', title: 'Work', icon: BriefcaseBusiness },
  settings: { label: 'Settings', eyebrow: '', title: 'Settings', icon: UserRound },
}

const navigation: Array<{ view: View; icon: typeof Home }> = [
  { view: 'home', icon: Home },
  { view: 'learn', icon: BookOpen },
  { view: 'practice', icon: Dumbbell },
  { view: 'interviews', icon: Mic },
  { view: 'profile', icon: UserRound },
]


function App() {
  const locale = useLocale();
  const account = useAccount()
  const isWork = account.accountType === 'Work'
  const [interviewAccess, setInterviewAccess] = useState<{ owner: string; allowed: boolean } | null>(null)
  const canConductInterviews = interviewAccess?.owner === account.id ? interviewAccess.allowed : null
  useEffect(() => {
    if (!isWork) return
    let alive = true
    const refresh = () => { void interviews.access().then(r => { if (alive) setInterviewAccess({ owner: account.id, allowed: r.canConduct }) }).catch(() => { if (alive) setInterviewAccess({ owner: account.id, allowed: false }) }) }
    refresh()
    window.addEventListener('focus', refresh)
    return () => { alive = false; window.removeEventListener('focus', refresh) }
  }, [account.id, isWork])
  const location = useLocation()
  const navigate = useNavigate()
  const segment = location.pathname.split('/')[1]
  const view: View = /^\/company\/invitations\/?$/.test(location.pathname) ? 'invitations' : ['learn', 'practice', 'interviews', 'profile', 'settings', 'work'].includes(segment) ? segment as View : 'home'
  const setView = (next: View) => navigate(next === 'home' ? '/' : `/${next}`)
  const [appearance, updateAppearance] = useState(loadAppearance)
  const headingRef = useRef<HTMLHeadingElement>(null)
  const mainRef = useRef<HTMLElement>(null)
  const navigationToggleRef = useRef<HTMLButtonElement>(null)
  const [navigationOpen, setNavigationOpen] = useState(false)
  const previousPath = useRef(location.pathname)
  const dashboard = !isWork && view === 'home'
  const health = useShellResource(account.id, api.health)
  const topics = useShellResource(dashboard ? account.id : null, dashboardTopics)
  const detailed = view === 'profile'
  // The header and Profile route consume the same owner-scoped read, even
  // when the lazy route finishes loading after the network response.
  const loadProfile = useCallback(async (): Promise<ProfileSnapshot> => {
    const result = await request<DeveloperProfile>('/api/v1/profile', undefined, true)
    const { account, statistics, recentChanges } = result
    return { account, statistics, recentChanges: recentChanges?.slice(0, 3) ?? [], detail: detailed ? result : undefined }
  }, [detailed])
  const profile = useShellResource(isWork ? null : account.id + (detailed ? ':profile' : dashboard ? ':home' : ':header'), loadProfile)
  const profileDetail = { ...profile, data: profile.data?.detail }
  const refreshProfile = profile.reload
  useEffect(() => {
    window.addEventListener('sensei-profile-updated', refreshProfile)
    return () => window.removeEventListener('sensei-profile-updated', refreshProfile)
  }, [refreshProfile])
  const degraded = (dashboard && topics.error) || profile.error
  const online = health.loading ? null : !health.error
  useEffect(() => {
    if (isWork) {
      if (location.pathname === '/' || segment === 'practice' || segment === 'interviews' && canConductInterviews === false || location.pathname.startsWith('/learn/roadmaps/') || location.pathname.startsWith('/learn/sessions') || location.pathname === '/learn/session-setup' || location.pathname === '/learn/code-checks' || location.pathname === '/learn/offline') navigate('/learn', { replace: true })
      return
    }
    if (location.pathname === '/learn/offline') { navigate(`/settings${location.search}#accessability`, { replace: true }); return }
    if (location.pathname === '/learn/code-checks' || location.pathname === '/work') navigate(`/practice/code-checks${location.search}`, { replace: true })
    else if (/^\/learn\/(session-setup|sessions(?:\/|$))/.test(location.pathname)) navigate(`${location.pathname.replace('/learn/', '/practice/')}${location.search}${location.hash}`, { replace: true })
  }, [isWork, canConductInterviews, segment, location.pathname, location.search, navigate])
  useEffect(() => {
    document.title = `${t(viewMeta[view].label)} · Sensei++`
    if (previousPath.current !== location.pathname) (headingRef.current ?? mainRef.current)?.focus({ preventScroll: true })
    previousPath.current = location.pathname
  }, [location.pathname, view, locale])
  const title = viewMeta[view]
  const learningDetail = (view === 'learn' && /^\/learn\/(topics|materials)\/[^/]+/.test(location.pathname)) || (view === 'profile' && location.pathname.startsWith('/profile/concepts/')) || (view === 'practice' && /^\/practice\/sessions\/[^/]+/.test(location.pathname))
  const toggleAppearance = () => {
    const next = appearance === 'coastal' ? 'coastal-night' : 'coastal'
    setAppearance(next)
    updateAppearance(next)
  }

  if (isWork && view === 'profile' && !/^\/profile\/?$/.test(location.pathname)) return <Navigate replace to="/profile" />
  if (isWork && view === 'invitations') return <Navigate replace to="/work" />

  return (
    <div className="app-shell shell-v2" data-work-view={view === 'work'}
      data-work-overlays={isWork && (view === 'work' || view === 'settings') ? '' : undefined}>
      <a className="skip-link" href="#main-content">{t("Skip to content")}</a>
      <aside className="sidebar" onKeyDown={(event) => {
        if (event.key === 'Escape' && navigationOpen) {
          setNavigationOpen(false)
          navigationToggleRef.current?.focus()
        }
      }}>
        <div className="sidebar-heading">
        <Link className="brand" to={isWork ? '/work' : '/'} aria-label={t("Sensei++ home")} onClick={() => setNavigationOpen(false)}>
          <span className="brand-mark" aria-hidden="true" />
          <span className="brand-name">Sensei<span>++</span></span>
        </Link>
        <Button variant="ghost" className="navigation-toggle" ref={navigationToggleRef}
          aria-label={t("Workspace navigation")} aria-controls="workspace-navigation" aria-expanded={navigationOpen}
          onClick={() => setNavigationOpen(open => !open)}>
          {navigationOpen ? <X size={19} /> : <Menu size={19} />}</Button>
        </div>
        <div id="workspace-navigation" className="sidebar-navigation" data-open={navigationOpen}
          onClick={(event) => { if ((event.target as HTMLElement).closest('a')) setNavigationOpen(false) }}>
        <nav className="main-nav" aria-label={t("Main navigation")}>
          <p className="nav-caption">{t("Workspace")}</p>
          {[...(isWork ? [{ view: 'learn' as View, icon: BookOpen }, { view: 'work' as View, icon: BriefcaseBusiness }, ...(canConductInterviews ? [{ view: 'interviews' as View, icon: Mic }] : [])] : navigation), {view:'settings' as View,icon:SettingsIcon}].map(({ view: itemView, icon: Icon }) => (
            <NavLink
              key={itemView}
              className={`nav-item ${view === itemView ? 'nav-item--active' : ''}`}
              to={itemView === 'home' ? '/' : `/${itemView}`}
              end={itemView === 'home'}
            >
              <Icon size={19} strokeWidth={1.8} />
              <span>{t(viewMeta[itemView].label)}</span>
            </NavLink>
          ))}
        </nav>
        <div className="sidebar-footer">
          <div className={`status-dot ${online && !degraded ? 'status-dot--online' : ''}`} />
          <div>
            <strong>{online === null ? <PendingIndicator label={t('Checking connection…')} /> : online && degraded ? (locale === 'ru' ? 'Часть данных недоступна' : 'Some data unavailable') : t(online ? 'Server connected' : 'Server unavailable')}</strong>
          </div>
        </div>
        </div>
      </aside>

      <main className="main-area" id="main-content" ref={mainRef} tabIndex={-1}>
        <header className="topbar">
          <div className="breadcrumbs"><span>{isWork ? t('Work') : locale === 'ru' ? 'Личное пространство' : 'Personal'}</span><ChevronRight size={13} aria-hidden="true" /><strong>{t(view === 'work' ? 'Workspace' : title.label)}</strong></div>
          <div className="topbar-actions">
            <AccountMenu key={location.pathname} email={account.email} displayName={profile.data?.account?.displayName || account.displayName || account.email}
              avatar={isWork ? account.avatar : profile.data?.account?.avatar} appearance={appearance} onToggleAppearance={toggleAppearance} />
          </div>
        </header>

        <div key={view} className="content-frame" data-view={view}>
          {!learningDetail && view !== 'practice' && view !== 'work' && <section className="page-heading">
            <div>
              <h1 ref={headingRef} tabIndex={-1}>{t(isWork && view === 'interviews' ? 'Candidate interviews' : title.title)}</h1>
            </div>
          </section>}

          {online === false && view !== 'learn' && <OfflineNotice onRetry={health.reload} />}

          <SectionBoundary resetKey={location.pathname + location.search}>
            {isWork && view === 'work' && <WorkPage key={account.id} />}
            {view === 'interviews' && (!isWork || canConductInterviews) && <InterviewsPage key={account.id} work={isWork} />}
            {view === 'invitations' && <CompanyInboxPage key={account.id} />}
            {view === 'settings' && <SettingsPage key={account.id} appearance={appearance} onToggleAppearance={toggleAppearance} />}
            {isWork && view === 'profile' && <WorkProfilePage key={account.id} />}
            <Suspense fallback={<LoadingState label={t(title.label)} />}>
              {view === 'learn' && <LearningPage />}
              {!isWork && view === 'profile' && (location.pathname.startsWith('/profile/concepts/') ? <Routes key={account.id}><Route path="/profile/concepts/:id" element={<ConceptPage profile={profileDetail} />} /></Routes> : <ProfilePage key={account.id} state={profileDetail} />)}
            </Suspense>
            {!isWork && view === 'practice' && <PracticePage />}
            {!isWork && view === 'home' && (
              <Dashboard
                topics={topics}
                profile={profile}
                onNavigate={setView}
              />
            )}
          </SectionBoundary>
        </div>
      </main>


    </div>
  )
}

function OfflineNotice({ onRetry }: { onRetry: () => void }) {
  useLocale();
  return (
    <div className="offline-notice reveal">
      <CloudOff size={19} />
      <div><strong>{t("Could not connect to the server.")}</strong><span>{t("Check the connection and retry. Downloaded materials may still be available.")}</span></div>
      <Button variant="ghost" onClick={onRetry}><RefreshCw size={16} /> {t(" Retry")}</Button>
    </div>
  )
}

function Dashboard({ topics, profile, onNavigate }: {
  topics: ShellResource<DashboardTopics>
  profile: ShellResource<DashboardProfile>
  onNavigate: (view: View) => void
}) {
  const ru = useLocale() === 'ru'
  const focusConcept = topics.data?.first

  return (
    <div className="dashboard-grid professional-dashboard">
      <section className="professional-focus">
        <div className="professional-focus-copy">
          {topics.loading ? <LoadingState label={t('Loading topics…')} /> : topics.error ? (
            <div role="alert">
              <h2>{ru ? 'Не удалось загрузить темы.' : 'Could not load topics.'}</h2>
              <Button variant="outline" onClick={topics.reload}>{t('Try again')}</Button>
            </div>
          ) : <>
            <h2>{focusConcept ? t("Read about {v0}.", { v0: focusConcept.name }) : t("Browse learning materials")}</h2>
            <p>{focusConcept ? focusConcept.description : t("Choose a concept to explore")}</p>
            <Button onClick={() => onNavigate('learn')}>
              {t("Topic library")} <ArrowRight size={17} />
            </Button>
          </>}
        </div>
      </section>

      <section className="professional-metrics">
        <Metric icon={<BookOpen size={19} />} loading={topics.loading} value={topics.error ? '—' : topics.data?.count ?? '—'} label={t("active concepts")} />
        <Metric icon={<ShieldCheck size={19} />} loading={profile.loading} value={profile.error ? '—' : profile.data?.statistics?.assessedTopics ?? '—'} label={t("Topics assessed")} />
      </section>

      <section className="professional-tools" aria-labelledby="practice-path-title">
        <h2 id="practice-path-title">{t("Learning tools")}</h2>
        <ul>
          <li><Link to="/learn" aria-label={t("Open learning materials")}><BookOpen size={18} aria-hidden="true" /><div><strong>{t("Open learning materials")}</strong>{!topics.error && !topics.loading && <p>{focusConcept?.name ?? t("Choose a concept to explore")}</p>}</div><ArrowRight size={16} aria-hidden="true" /></Link></li>
          <li><Link to="/practice/code-checks" aria-label={t("Check your code")}><ShieldCheck size={18} aria-hidden="true" /><div><strong>{t("Check your code")}</strong><p>{t("Answer questions about your changes and sync the result from VS Code.")}</p></div><ArrowRight size={16} aria-hidden="true" /></Link></li>
          <li><Link to="/profile" aria-label={t("Review your knowledge")}><UserRound size={18} aria-hidden="true" /><div><strong>{t("Review your knowledge")}</strong><p>{t("See your topic estimates and choose what to practise next.")}</p></div><ArrowRight size={16} aria-hidden="true" /></Link></li>
        </ul>
        <Link className="professional-library-link" to="/learn/materials">{t("Explore all topics")} <ArrowRight size={16} aria-hidden="true" /></Link>
      </section>

      <section className="panel profile-panel reveal reveal--4">
        <PanelHeader label={t("Recent knowledge changes")} action={t("View profile")} onAction={() => onNavigate('profile')} />
        {profile.loading ? <LoadingState label={t("Loading knowledge changes…")} /> : profile.error ? (
          <div role="alert">
            <p>{t('Could not load your profile')}</p>
            <Button variant="outline" onClick={profile.reload}>{t('Try again')}</Button>
          </div>
        ) : profile.data?.recentChanges.length ? <KnowledgeChangeList activities={profile.data.recentChanges} />
          : <p>{t("Sync a code check from VS Code to see topic estimates. Reading does not change them.")}</p>}
      </section>

    </div>
  )
}

function Metric({ icon, value, label, loading }: { icon: ReactNode; value: string | number; label: string; loading: boolean }) {
  useLocale();
  return <div className="professional-metric"><span aria-hidden="true">{icon}</span><strong aria-busy={loading}>{loading ? <Skeleton className="spp-metric-skeleton" /> : value}</strong><p>{label}</p></div>
}

function PanelHeader({ label, action, onAction }: { label: string; action: string; onAction: () => void }) {
  useLocale();
  return <header className="panel-header"><div><h2>{label}</h2></div><Button variant="ghost" onClick={onAction}>{action} <ArrowRight size={15} /></Button></header>
}


export default App
