import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import App from './App'
import { PersonalRoute } from './auth/PersonalRoute'
import { AgentConsentPage, ConnectionsRedirect } from './agent/AgentPages'
import { AuthGate, SignOutPage } from './auth/AuthGate'
import { ExternalAuthenticationResult } from './auth/ExternalAuthentication'
import { GuestInterviewPage } from './interviews/InterviewsPage'
import '@fontsource/nunito/latin-400.css'
import '@fontsource/nunito/latin-600.css'
import '@fontsource/nunito/latin-700.css'
import '@fontsource/nunito/latin-800.css'
import '@fontsource/nunito/cyrillic-400.css'
import '@fontsource/nunito/cyrillic-600.css'
import '@fontsource/nunito/cyrillic-700.css'
import '@fontsource/nunito/cyrillic-800.css'
import '@fontsource/dm-mono/latin-400.css'
import './theme/foundation.css'
import './styles.css'
import './theme/sky.css'
import { applyTheme } from './theme/palettes'
import { loadAppearance } from './theme/appearance'
import { createBrowserRouter, Navigate, RouterProvider } from 'react-router-dom'
import { registerPwa } from './offline/pwa'
import { startSync } from './offline/sync'
import { CompanyRequestPage, CompanyActivationPage, CompanyInboxPage, CompanyTokenPage } from './work/CompanyOnboarding'

const router = createBrowserRouter([
  { path: '/company/request', element: <CompanyRequestPage /> },
  { path: '/company/activate/:id', element: <CompanyActivationPage /> },
  { path: '/company/invitations', element: <AuthGate><CompanyInboxPage /></AuthGate> },
  { path: '/company/recover/:id', element: <AuthGate><CompanyTokenPage recovery /></AuthGate> },
  { path: '/company/verify/:id', element: <AuthGate><CompanyTokenPage /></AuthGate> },
  { path: '/auth/result', element: <ExternalAuthenticationResult /> },
  { path: '/interview-room/:id', element: <GuestInterviewPage /> },
  { path: '/candidate-interview-room/:id', element: <GuestInterviewPage candidate /> },
  { path: '/agent/authorize', element: <AuthGate><PersonalRoute><AgentConsentPage /></PersonalRoute></AuthGate> },
  { path: '/agent/work/authorize', element: <AuthGate><AgentConsentPage work /></AuthGate> },
  { path: '/connections', element: <ConnectionsRedirect /> },
  { path: '/sign-out', element: <AuthGate><SignOutPage /></AuthGate> },
  { path: '/evidence/*', element: <Navigate to="/profile" replace /> },
  { path: '/reflect/*', element: <Navigate to="/profile" replace /> },
  { path: '/experience/*', element: <Navigate to="/profile" replace /> },
  { path: '*', element: <AuthGate><App /></AuthGate> },
])
applyTheme(loadAppearance())
registerPwa()
startSync()

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <RouterProvider router={router} />
  </StrictMode>,
)
