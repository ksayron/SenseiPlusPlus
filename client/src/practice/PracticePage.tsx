import { ArrowRight } from 'lucide-react'
import { Link, NavLink, Route, Routes, useLocation } from 'react-router-dom'
import { t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { request } from '../api'
import { CodeChecks } from '../learning/CodeChecks'
import { SessionSetup } from '../learning/LearningPage'
import { SessionPage } from '../learning/SessionPage'
import { KnowledgeChangeList } from '../learning/KnowledgeChanges'
import { useLoad } from '../learning/useLoad'
import type { DeveloperProfile } from '../profile/ProfilePage'
import './practice.css'

export function PracticePage() {
  useLocale()
  const location = useLocation()
  return <div className="learning practice-page">
    <nav className="learning-nav" aria-label={t('Practice')}>
      <Link to="/practice" aria-current={location.pathname.startsWith("/practice/code-checks") ? undefined : "page"}>{t('Practice sessions')}</Link>
      <NavLink to="/practice/code-checks">{t('Code checks')}</NavLink>
    </nav>
    <Routes>
      <Route path="/practice" element={<PracticeHome />} />
      <Route path="/practice/code-checks" element={<CodeChecks />} />
      <Route path="/practice/session-setup" element={<SessionSetup />} />
      <Route path="/practice/sessions/:id" element={<SessionPage />} />
      <Route path="/practice/sessions/:id/summary" element={<SessionPage summary />} />
    </Routes>
  </div>
}

function PracticeHome() {
  const state = useLoad(() => request<DeveloperProfile>('/api/v1/profile', undefined, true), 'practice-impact')
  const activities = [
    { title: 'Code analysis', description: 'Find a defect or predict how a code fragment executes.', query: 'type=BugSpotting&type=Prediction' },
    { title: 'Sequences and relationships', description: 'Arrange steps and match related elements.', query: 'type=Ordering&type=Matching' },
    { title: 'Mini-test', description: 'Three exercises with code analysis, ordering or matching.', query: 'count=3' },
  ]
  return <>
    <section className="practice-exercises" aria-labelledby="practice-exercises-title">
      <h2 id="practice-exercises-title">{t('Practical exercises')}</h2>
      <ul>{activities.map(activity => <li key={activity.title}>
        <div><h3>{t(activity.title)}</h3><p>{t(activity.description)}</p></div>
        <Link to={`/practice/session-setup?${activity.query}`} aria-label={t('Start: {activity}', { activity: t(activity.title) })}>{t('Start')}<ArrowRight size={18} /></Link>
      </li>)}</ul>
    </section>
    <section className="practice-impact" aria-labelledby="practice-impact-title">
      <h2 id="practice-impact-title">{t('Changes to topic estimates')}</h2>
      <p>{t('Compare the effect of code-understanding checks and practice results on topic estimates.')}</p>
      {state.error ? <p role="alert">{t('Could not load knowledge changes.')} <Button variant="ghost" onClick={state.reload}>{t('Try again')}</Button></p>
        : !state.data ? <p role="status">{t('Loading knowledge changes…')}</p>
        : state.data.recentChanges.length ? <KnowledgeChangeList activities={state.data.recentChanges} />
        : <p>{t('Complete a practice exercise or sync a code check to see changes here.')}</p>}
      <Link to="/practice/code-checks">{t('All checks')}<ArrowRight size={16} /></Link>
    </section>
  </>
}
