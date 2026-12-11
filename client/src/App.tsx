import { Settings as SettingsIcon } from 'lucide-react'
import './shell-v2.css'
import { CompanyInboxPage } from './work/CompanyOnboarding'
import { WorkPage } from './work/WorkPage'
import { AccountMenu } from './components/AccountMenu'
import { t, useLocale } from './i18n'
import { type ReactNode, useCallback, useEffect, useRef, useState } from 'react'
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
import { LearningPage } from './learning/LearningPage'
import { WorkProfilePage } from './work/WorkProfilePage'
import { ProfilePage, type DeveloperProfile } from './profile/ProfilePage'
import { ConceptPage } from './profile/ConceptKnowledge'
import { SettingsPage } from './settings/SettingsPage'
import { PracticePage } from './practice/PracticePage'
import { InterviewsPage } from './interviews/InterviewsPage'
import { interviews } from './interviews/api'
import { KnowledgeChangeList } from './learning/KnowledgeChanges'
import { all } from './learning/api'
import type { Topic } from './learning/contracts'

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
  const [concepts, setConcepts] = useState<Concept[]>([])
  const [profile, setProfile] = useState<DeveloperProfile | null>(null)
  const [online, setOnline] = useState<boolean | null>(null)
  const [loading, setLoading] = useState(true)
  const reload = useCallback(async () => {
    setLoading(true)
    try {
      await api.health()
      setOnline(true)
      const [conceptResult, profileResult] = await Promise.allSettled([
        all<Topic>('learning/topics'),
        isWork ? Promise.resolve(null) : request<DeveloperProfile>('/api/v1/profile', undefined, true),
      ])
      if (conceptResult.status === 'fulfilled') setConcepts(conceptResult.value.map(topic => topic.concept))
      if (profileResult.status === 'fulfilled') setProfile(profileResult.value)
    } catch {
      setOnline(false)
    } finally {
      setLoading(false)
    }
  }, [account.id, isWork])

  useEffect(() => { setProfile(null); setConcepts([]); void reload() }, [reload, location.search])
  useEffect(() => {
    const updated = () => { void reload() }
    window.addEventListener('sensei-profile-updated', updated)
    return () => window.removeEventListener('sensei-profile-updated', updated)
  }, [reload])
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
  const activeConcepts = concepts.filter((item) => item.isActive)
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
    <div className="app-shell shell-v2" data-work-view={view === 'work'}>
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
          <div className={`status-dot ${online ? 'status-dot--online' : ''}`} />
          <div>
            <strong>{t(online === null ? 'Checking connection…' : online ? 'Server connected' : 'Server unavailable')}</strong>
          </div>
        </div>
        </div>
      </aside>

      <main className="main-area" id="main-content" ref={mainRef} tabIndex={-1}>
        <header className="topbar">
          <div className="breadcrumbs"><span>{isWork ? t('Work') : locale === 'ru' ? 'Личное пространство' : 'Personal'}</span><ChevronRight size={13} aria-hidden="true" /><strong>{t(view === 'work' ? 'Workspace' : title.label)}</strong></div>
          <div className="topbar-actions">
            <AccountMenu key={location.pathname} email={account.email} displayName={profile?.account.displayName || account.displayName || account.email}
              avatar={isWork ? account.avatar : profile?.account.avatar} appearance={appearance} onToggleAppearance={toggleAppearance} />
          </div>
        </header>

        <div className="content-frame">
          {!learningDetail && view !== 'practice' && view !== 'work' && <section className="page-heading reveal">
            <div>
              <h1 ref={headingRef} tabIndex={-1}>{t(isWork && view === 'interviews' ? 'Candidate interviews' : title.title)}</h1>
            </div>
          </section>}

          {online === false && view !== 'learn' && <OfflineNotice onRetry={() => void reload()} />}

          {isWork && view === 'work' && <WorkPage key={account.id} />}
          {view === 'interviews' && (!isWork || canConductInterviews) && <InterviewsPage key={account.id} work={isWork} />}
          {view === 'invitations' && <CompanyInboxPage key={account.id} />}
          {view === 'settings' && <SettingsPage key={account.id} appearance={appearance} onToggleAppearance={toggleAppearance} />}
          {isWork && view === 'profile' && <WorkProfilePage key={account.id} />}
          {!isWork && view === 'profile' && (location.pathname.startsWith('/profile/concepts/') ? <Routes key={account.id}><Route path="/profile/concepts/:id" element={<ConceptPage />} /></Routes> : <ProfilePage key={account.id} />)}
          {!isWork && view === 'practice' && <PracticePage />}
          {!isWork && view === 'home' && (
            <Dashboard
              loading={loading}
              concepts={activeConcepts}
              profile={profile}
              onNavigate={setView}
            />
          )}
          {view === 'learn' && <LearningPage />}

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

function Dashboard({ loading, concepts, profile, onNavigate }: {
  loading: boolean
  concepts: Concept[]
  profile: DeveloperProfile | null
  onNavigate: (view: View) => void
}) {
  useLocale();
  const focusConcept = concepts[0]

  return (
    <div className="dashboard-grid professional-dashboard">
      <section className="professional-focus">
        <div className="professional-focus-copy">
          <h2>{focusConcept ? t("Read about {v0}.", { v0: focusConcept.name }) : t("Browse learning materials")}</h2>
          <p>{focusConcept ? focusConcept.description : t("Choose a concept to explore")}</p>
          <Button onClick={() => onNavigate('learn')}>
            {t("Topic library")} <ArrowRight size={17} />
          </Button>
        </div>
      </section>

      <section className="professional-metrics">
        <Metric icon={<BookOpen size={19} />} value={loading ? '—' : concepts.length} label={t("active concepts")} />
        <Metric icon={<ShieldCheck size={19} />} value={loading ? '—' : profile?.statistics.assessedTopics ?? '—'} label={t("Topics assessed")} />
      </section>

      <section className="professional-tools" aria-labelledby="practice-path-title">
        <h2 id="practice-path-title">{t("Learning tools")}</h2>
        <ul>
          <li><Link to="/learn" aria-label={t("Open learning materials")}><BookOpen size={18} aria-hidden="true" /><div><strong>{t("Open learning materials")}</strong><p>{focusConcept?.name ?? t("Choose a concept to explore")}</p></div><ArrowRight size={16} aria-hidden="true" /></Link></li>
          <li><Link to="/practice/code-checks" aria-label={t("Check your code")}><ShieldCheck size={18} aria-hidden="true" /><div><strong>{t("Check your code")}</strong><p>{t("Answer questions about your changes and sync the result from VS Code.")}</p></div><ArrowRight size={16} aria-hidden="true" /></Link></li>
          <li><Link to="/profile" aria-label={t("Review your knowledge")}><UserRound size={18} aria-hidden="true" /><div><strong>{t("Review your knowledge")}</strong><p>{t("See your topic estimates and choose what to practise next.")}</p></div><ArrowRight size={16} aria-hidden="true" /></Link></li>
        </ul>
        <Link className="professional-library-link" to="/learn/materials">{t("Explore all topics")} <ArrowRight size={16} aria-hidden="true" /></Link>
      </section>

      <section className="panel profile-panel reveal reveal--4">
        <PanelHeader label={t("Recent knowledge changes")} action={t("View profile")} onAction={() => onNavigate('profile')} />
        {profile?.recentChanges.length ? <KnowledgeChangeList activities={profile.recentChanges.slice(0, 3)} />
          : <p>{t("Sync a code check from VS Code to see topic estimates. Reading does not change them.")}</p>}
      </section>

    </div>
  )
}

function Metric({ icon, value, label }: { icon: ReactNode; value: string | number; label: string }) {
  useLocale();
  return <div className="professional-metric"><span aria-hidden="true">{icon}</span><strong>{value}</strong><p>{label}</p></div>
}

function PanelHeader({ label, action, onAction }: { label: string; action: string; onAction: () => void }) {
  useLocale();
  return <header className="panel-header"><div><h2>{label}</h2></div><Button variant="ghost" onClick={onAction}>{action} <ArrowRight size={15} /></Button></header>
}


export default App
