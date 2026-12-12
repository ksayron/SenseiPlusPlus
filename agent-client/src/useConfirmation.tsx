import { AlertDialog } from '@base-ui/react/alert-dialog'
import { useLayoutEffect, useRef, useState } from 'react'
import * as api from './api'
import en from './i18n/en.json'

type Message = keyof typeof en
type Request = {
  title: string
  description: Message
  action: Message
  subject?: string
  proceed: (ensureCurrent: () => void) => Promise<void> | void
  // Only the local "stop checking" acknowledgement is available offline.
  forgetReceipt?: string
}
export type Ask = (request: Request) => void

export function useConfirmation(t: (key: Message) => string, mode: 'Work' | 'Personal', profile: api.Profile, scope: string) {
  const [request, setRequest] = useState<Request & { scope: string } | null>(null)
  const [pending, setPending] = useState(false)
  const [error, setError] = useState<Message>()
  const lock = useRef(false)
  const current = useRef(scope)
  const opener = useRef<HTMLElement | null>(null)
  const cancel = useRef<HTMLButtonElement>(null)
  useLayoutEffect(() => {
    current.current = scope
    return () => { current.current = '' }
  }, [scope])

  const ask: Ask = next => {
    if (request || lock.current) return
    opener.current = document.activeElement instanceof HTMLElement ? document.activeElement : null
    setError(undefined)
    setRequest({ ...next, scope })
  }

  async function accept() {
    if (!request || lock.current || error) return
    lock.current = true
    setPending(true)
    const ensureCurrent = () => {
      if (request.scope !== current.current || api.pendingOperation() !== (request.forgetReceipt ?? null)) {
        throw new api.AgentError('confirmation_changed')
      }
    }
    try {
      ensureCurrent()
      if (!request.forgetReceipt) {
        const state = await api.query<api.AgentState>('state')
        const account = mode === 'Work' ? state.workProfile : state.profile
        if (!account || account.signedIn !== profile.signedIn || account.issuer !== profile.issuer ||
          account.ownerId !== profile.ownerId || account.organizationId !== profile.organizationId) {
          throw new api.AgentError('confirmation_changed')
        }
        ensureCurrent()
      }
      await request.proceed(ensureCurrent)
      setRequest(null)
    } catch (e) {
      setError(e instanceof api.AgentError && e.code === 'confirmation_changed'
        ? 'The account or check changed. Close this dialog and review the current selection.'
        : 'Could not load the current data. Close this dialog and check the local agent connection.')
    } finally {
      lock.current = false
      setPending(false)
    }
  }

  const dialog = <AlertDialog.Root open={!!request} onOpenChange={(open, details) => {
    if (lock.current) details.cancel()
    else if (!open) setRequest(null)
  }}>
    <AlertDialog.Portal>
      <AlertDialog.Backdrop className="agent-confirm-backdrop" />
      <AlertDialog.Popup className="agent-confirm" initialFocus={cancel} finalFocus={() =>
        opener.current?.isConnected && !opener.current.matches(':disabled')
          ? opener.current : document.getElementById('agent-workspace') ?? document.getElementById('agent-startup')}>
        {request && <>
          <AlertDialog.Title>{request.title}</AlertDialog.Title>
          <AlertDialog.Description>
            {request.subject && <strong>{request.subject}</strong>}
            {t(request.description)}
          </AlertDialog.Description>
          {error && <p role="alert">{t(error)}</p>}
          <div className="agent-confirm-actions" aria-busy={pending}>
            <AlertDialog.Close type="button" ref={cancel} disabled={pending}>{t(error ? 'Close' : 'Cancel')}</AlertDialog.Close>
            {!error && <button type="button" className="agent-destructive" disabled={pending} onClick={() => void accept()}>
              {t(request.action)}
            </button>}
          </div>
        </>}
      </AlertDialog.Popup>
    </AlertDialog.Portal>
  </AlertDialog.Root>
  return { ask, dialog }
}
