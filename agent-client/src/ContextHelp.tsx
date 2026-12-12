import { Popover } from '@base-ui/react/popover'
import { CircleHelp } from 'lucide-react'
import type { ReactNode } from 'react'

export function ContextHelp({ label, children }: { label: string; children: ReactNode }) {
  return <Popover.Root>
    <Popover.Trigger type="button" className="context-help-trigger" aria-label={label}>
      <CircleHelp size={18} aria-hidden />
    </Popover.Trigger>
    <Popover.Portal>
      <Popover.Positioner className="context-help-position" side="bottom" sideOffset={6} collisionPadding={10}>
        <Popover.Popup className="context-help-popup" aria-label={label}>{children}</Popover.Popup>
      </Popover.Positioner>
    </Popover.Portal>
  </Popover.Root>
}
