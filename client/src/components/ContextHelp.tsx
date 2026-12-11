import { Popover } from '@base-ui/react/popover'
import { CircleHelp } from 'lucide-react'
import type { ReactNode } from 'react'
import { intlLocale } from '../i18n'
import './context-help.css'

/** A non-hover-only help bubble. Base UI owns expanded state, Escape, outside dismissal and focus return. */
export function ContextHelp({subject,children}:{subject:string;children:ReactNode}){
  const label=(intlLocale().startsWith('ru')?'Справка: ':'Help: ')+subject
  return <Popover.Root><Popover.Trigger type="button" className="context-help-trigger" aria-label={label}><CircleHelp size={16} aria-hidden="true"/></Popover.Trigger>
    <Popover.Portal><Popover.Positioner className="context-help-position" side="bottom" sideOffset={5} collisionPadding={10}><Popover.Popup className="context-help-popup" aria-label={label}>{children}</Popover.Popup></Popover.Positioner></Popover.Portal>
  </Popover.Root>
}
