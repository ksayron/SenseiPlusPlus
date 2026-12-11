import './operation-feedback.css'
import { type ReactNode } from 'react'
import { Toast } from '@base-ui/react/toast'
import { CheckCircle2, CircleAlert, X } from 'lucide-react'
import { Dialog, DialogContent, DialogHeader, DialogTitle, DialogDescription } from '../components/ui/dialog'
import { getLocale, t } from '../i18n'

export const enRu = (en:string, ru:string) => getLocale() === 'ru' ? ru : en
export const notifications = Toast.createToastManager()
export function feedback(title:string) { notifications.add({ title, type:'success', priority:'low', timeout:5000 }) }
export function feedbackError(title:string) { notifications.add({ title, type:'error', priority:'high', timeout:8500 }) }
function ToastList() {
  const {toasts} = Toast.useToastManager()
  return <Toast.Portal><Toast.Viewport className="v2-org-toasts" aria-label={enRu('Notifications','Уведомления')}>
    {toasts.map(toast => <Toast.Root key={toast.id} toast={toast} className="v2-org-toast" data-tone={toast.type}>{toast.type==='error'?<CircleAlert size={17} aria-hidden="true"/>:<CheckCircle2 size={17} aria-hidden="true"/>}<Toast.Content><Toast.Title /></Toast.Content><Toast.Close aria-label={t('Close')}><X size={15}/></Toast.Close></Toast.Root>)}
  </Toast.Viewport></Toast.Portal>
}
export function FeedbackHost(){return <Toast.Provider toastManager={notifications} limit={3}><ToastList/></Toast.Provider>}
export function TaskDialog({open,onOpenChange,title,description,children}:{open:boolean;onOpenChange:(open:boolean)=>void;title:string;description?:string;children:ReactNode}){
  return <Dialog open={open} onOpenChange={onOpenChange}><DialogContent className="v2-org-dialog">
    <DialogHeader><DialogTitle>{title}</DialogTitle>{description && <DialogDescription>{description}</DialogDescription>}</DialogHeader>{children}
  </DialogContent></Dialog>
}
