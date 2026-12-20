import { lazy, Suspense } from 'react'
import { createPortal } from 'react-dom'
import { Link, NavLink, Navigate, Route, Routes, useLocation } from 'react-router-dom'
import { t, useLocale } from '../i18n'
import { CodeChecks } from '../learning/CodeChecks'
import { ScenarioHome, ScenarioIntroduction, ScenarioWorkspace } from './ScenarioPages'
import './practice.css'
import './session-layout.css'

const SandboxPage = lazy(()=>import('./lab/SandboxPage'))
const Assembly = lazy(()=>import('./lab/PracticeLab'))
export function PracticePage() {
  const locale=useLocale()
  const location = useLocation()
  if(location.pathname==='/practice/sandbox')
    return createPortal(<div className="practice-lab-full"><Suspense fallback={null}><SandboxPage returnTo={"/practice"+location.search} /></Suspense></div>,document.body)
  if(location.pathname==='/practice/scenarios/message-ack/build')
    return createPortal(<div className="practice-lab-full"><Suspense fallback={null}><Assembly assembly /></Suspense></div>,document.body)
  return <div className="learning practice-page">
    <nav className="learning-nav" aria-label={t('Practice')}>
      <Link to="/practice" aria-current={location.pathname.startsWith('/practice/code-checks') ? undefined : 'page'}>{t('Practice sessions')}</Link>
      <NavLink to="/practice/code-checks">{t('Code checks')}</NavLink>
      <NavLink to={"/practice/sandbox"+location.search}>{locale==="ru"?"Песочница":"Sandbox"}</NavLink>
    </nav>
    <Routes>
      <Route path="/practice/lab" element={<Navigate to="/practice/scenarios/message-ack" replace />} />
      <Route path="/practice" element={<ScenarioHome />} />
      <Route path="/practice/code-checks" element={<CodeChecks />} />
      <Route path="/practice/scenarios/:key" element={<ScenarioIntroduction />} />
      <Route path="/practice/runs/:id" element={<ScenarioWorkspace />} />
      <Route path="/practice/session-setup" element={<Navigate to="/practice" replace />} />
      <Route path="/practice/sessions/*" element={<Navigate to="/practice" replace />} />
    </Routes>
  </div>
}
