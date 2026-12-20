import { Toast } from '@base-ui/react/toast'
import { CircleAlert, CircleCheck, X } from 'lucide-react'
import type { ReactNode } from 'react'
import en from './i18n/en.json'
import ru from './i18n/ru.json'
import './toast.css'

function Notices() {
  const { toasts } = Toast.useToastManager()
  const labels = document.documentElement.lang === 'ru' ? ru : en
  return <Toast.Portal>
    <Toast.Viewport className="agent-notices" aria-label={labels.Notifications}>
      {toasts.map(toast => <Toast.Root key={toast.id} toast={toast} className="agent-notice" data-tone={toast.type}>
        {toast.type === 'error' ? <CircleAlert size={19} aria-hidden /> : <CircleCheck size={19} aria-hidden />}
        <Toast.Content><Toast.Title /></Toast.Content>
        <Toast.Close aria-label={labels.Close}><X size={16} aria-hidden /></Toast.Close>
      </Toast.Root>)}
    </Toast.Viewport>
  </Toast.Portal>
}

export function ToastProvider({ children }: { children: ReactNode }) {
  return <Toast.Provider limit={2}>{children}<Notices /></Toast.Provider>
}
