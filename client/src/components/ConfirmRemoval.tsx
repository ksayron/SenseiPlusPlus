import { useRef, useState, type RefObject } from 'react'
import { getOwnerId } from '../api'
import { t } from '../i18n'
import {
  AlertDialog, AlertDialogTrigger, AlertDialogContent, AlertDialogHeader, AlertDialogTitle,
  AlertDialogDescription, AlertDialogFooter, AlertDialogAction, AlertDialogCancel,
} from './ui/alert-dialog'
import { Button } from './ui/button'
import { Spinner } from './ui/loading'

type Props = {
  target: string
  trigger: string
  label?: string
  title: string
  description: string
  confirm: string
  disabled: boolean
  fallback: RefObject<HTMLElement | null>
  onConfirm: () => Promise<unknown>
}

// A refreshed project or a new offline export requires a fresh decision. The
// caller still owns the versioned mutation, authentication, and recovery UI.
export function ConfirmRemoval(props: Props) {
  return <RemovalDialog key={props.target} {...props} />
}

function RemovalDialog({ trigger, label, title, description, confirm, disabled, fallback, onConfirm }: Props) {
  const [open, setOpen] = useState(false)
  const [pending, setPending] = useState(false)
  const owner = useRef('')
  const started = useRef(false)
  const cancel = useRef<HTMLButtonElement>(null)
  const triggerRef = useRef<HTMLButtonElement>(null)
  async function remove() {
    if (started.current || disabled || !open) return
    if (!owner.current || owner.current !== getOwnerId()) { setOpen(false); return }
    started.current = true
    setPending(true)
    try { await onConfirm() }
    finally {
      setOpen(false)
      setPending(false)
      // If the row was unmounted by a successful mutation, its trigger cannot
      // receive focus. Use the local section, never a row at the old index.
      requestAnimationFrame(() => {
        if (!triggerRef.current?.isConnected && document.activeElement === document.body) fallback.current?.focus()
      })
    }
  }
  return <AlertDialog open={open} onOpenChange={next => {
    if (pending) return
    if (next) { started.current = false; owner.current = getOwnerId() }
    setOpen(next)
  }}>
    <AlertDialogTrigger ref={triggerRef} disabled={disabled || pending} aria-label={label}
      render={<Button variant="destructive" type="button" />}>{trigger}</AlertDialogTrigger>
    <AlertDialogContent initialFocus={cancel} finalFocus={() => started.current ? fallback.current : triggerRef.current}>
      <AlertDialogHeader>
        <AlertDialogTitle>{title}</AlertDialogTitle>
        <AlertDialogDescription>{description}</AlertDialogDescription>
      </AlertDialogHeader>
      <AlertDialogFooter>
        <AlertDialogCancel ref={cancel} disabled={pending}>{t('Cancel')}</AlertDialogCancel>
        <AlertDialogAction type="button" variant="destructive" aria-busy={pending}
          className="h-auto min-h-10 whitespace-normal" disabled={disabled || pending} onClick={() => void remove()}>
          {pending && <Spinner data-icon="inline-start" />}{confirm}
        </AlertDialogAction>
      </AlertDialogFooter>
    </AlertDialogContent>
  </AlertDialog>
}
