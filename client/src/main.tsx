import { lazy, StrictMode, Suspense } from 'react'
import { createRoot } from 'react-dom/client'
import App from './App'
import { RouteRecovery } from './SectionBoundary'
import { FeedbackHost } from './work/ConsoleFeedbackV2'
import { PersonalRoute } from './auth/PersonalRoute'
import { AuthGate, SignOutPage } from './auth/AuthGate'
import { ExternalAuthenticationResult } from './auth/ExternalAuthentication'
import '@fontsource/dm-mono/latin-400.css'
import './theme/foundation.css'
import './styles.css'
import './theme/professional.css'
import './theme/professional-pages.css'
import { applyTheme } from './theme/palettes'
import { loadAppearance } from './theme/appearance'
import { createBrowserRouter, Navigate, RouterProvider } from 'react-router-dom'
import { registerPwa } from './offline/pwa'
import { startSync } from './offline/sync'

import { Spinner } from './components/ui/loading'

const GuestInterviewPage = lazy(() => import('./interviews/InterviewsPage').then(m => ({ default: m.GuestInterviewPage })))
const AgentConsentPage = lazy(() => import('./agent/AgentPages').then(m => ({ default: m.AgentConsentPage })))
const ConnectionsRedirect = lazy(() => import('./agent/AgentPages').then(m => ({ default: m.ConnectionsRedirect })))
const CompanyRequestPage = lazy(() => import('./work/CompanyOnboarding').then(m => ({ default: m.CompanyRequestPage })))
const CompanyActivationPage = lazy(() => import('./work/CompanyOnboarding').then(m => ({ default: m.CompanyActivationPage })))
const CompanyTokenPage = lazy(() => import('./work/CompanyOnboarding').then(m => ({ default: m.CompanyTokenPage })))

const router = createBrowserRouter([{ errorElement: <RouteRecovery />, children: [
  { path: '/company/request', element: <CompanyRequestPage /> },
  { path: '/company/activate/:id', element: <CompanyActivationPage /> },
  { path: '/company/recover/:id', element: <AuthGate><CompanyTokenPage recovery /></AuthGate> },
  { path: '/company/verify/:id', element: <AuthGate><CompanyTokenPage /></AuthGate> },
  { path: '/auth/result', element: <ExternalAuthenticationResult /> },
  { path: '/interview-room/:id', element: <GuestInterviewPage /> },
  { path: '/candidate-interview-room/:id', element: <GuestInterviewPage candidate /> },
  { path: '/agent/authorize', element: <AuthGate><PersonalRoute><AgentConsentPage /></PersonalRoute></AuthGate> },
  { path: '/agent/connect', element: <AuthGate><AgentConsentPage automatic /></AuthGate> },
  { path: '/agent/work/authorize', element: <AuthGate><AgentConsentPage work /></AuthGate> },
  { path: '/connections', element: <ConnectionsRedirect /> },
  { path: '/sign-out', element: <AuthGate><SignOutPage /></AuthGate> },
  { path: '/evidence/*', element: <Navigate to="/profile" replace /> },
  { path: '/reflect/*', element: <Navigate to="/profile" replace /> },
  { path: '/experience/*', element: <Navigate to="/profile" replace /> },
  { path: '*', element: <AuthGate><App /></AuthGate> },
] }])
applyTheme(loadAppearance())
registerPwa()
startSync()

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <Suspense fallback={<Spinner />}><RouterProvider router={router} /></Suspense>
    <FeedbackHost/>
  </StrictMode>,
)
