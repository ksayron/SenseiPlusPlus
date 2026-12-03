import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { createBrowserRouter, RouterProvider } from 'react-router-dom'
import '@fontsource/nunito/latin-400.css'
import '@fontsource/nunito/latin-600.css'
import '@fontsource/nunito/latin-700.css'
import '@fontsource/nunito/latin-800.css'
import '@fontsource/nunito/cyrillic-400.css'
import '@fontsource/nunito/cyrillic-600.css'
import '@fontsource/nunito/cyrillic-700.css'
import '@fontsource/nunito/cyrillic-800.css'
import '@fontsource/dm-mono/latin-400.css'
import '../../client/src/theme/foundation.css'
import '../../client/src/styles.css'
import '../../client/src/theme/sky.css'
import '../../client/src/learning/learning.css'
import './admin.css'
import { loadAppearance } from '../../client/src/theme/appearance'
import { applyTheme } from '../../client/src/theme/palettes'
import App from './App'

applyTheme(loadAppearance())
const router = createBrowserRouter([{ path: '*', element: <App /> }], { basename: import.meta.env.BASE_URL })
createRoot(document.getElementById('root')!).render(<StrictMode><RouterProvider router={router} /></StrictMode>)
