import { useEffect, useRef, useState, type FormEvent } from 'react'
import { ApiError, getOwnerId, request } from '../api'
import { AccountConfirmation } from '../auth/ExternalAuthentication'
import type { AuthenticationMethods } from '../auth/external'
import { Button } from '../components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '../components/ui/dialog'
import { t, useLocale } from '../i18n'

type Status = { enabled: boolean; fresh: boolean }
type Challenge = { kind: 'factor' } | { kind: 'password'; methods: AuthenticationMethods }
type Pending = {
  owner: ReturnType<typeof getOwnerId>
  action: () => Promise<void>
  explain: (failure: unknown) => string
}
const stepUp = '/api/v1/auth/step-up'
const recentDenied = (failure: unknown): failure is ApiError => failure instanceof ApiError && failure.status === 403 &&
  (!failure.code || ['access_denied', 'recent_authentication_required', 'work_step_up_required'].includes(failure.code))

async function status(): Promise<Status> {
  const result = await request<Status>(stepUp, undefined, true)
  if (typeof result?.enabled !== 'boolean' || typeof result.fresh !== 'boolean')
    throw new Error('Invalid step-up status')
  return result
}

export function useWorkConfirmedAction(onMutationError?: (message:string)=>void) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [challenge, setChallenge] = useState<Challenge | null>(null)
  const pending = useRef<Pending | null>(null)
  useEffect(() => () => { pending.current = null }, [])

  function mutationError(message:string){setError(message);onMutationError?.(message)}
  const current = (operation: Pending) => pending.current === operation && operation.owner === getOwnerId()
  function cancel() {
    pending.current = null
    setChallenge(null)
  }

  async function ask(operation: Pending, info: Status) {
    if (!current(operation)) return false
    if (info.enabled) {
      if (info.fresh) return false
      setChallenge({ kind: 'factor' })
      return true
    }
    const methods = await request<AuthenticationMethods>('/api/v1/auth/methods', undefined, true)
    if (!current(operation)) return false
    setChallenge({ kind: 'password', methods })
    return true
  }

  async function run(action: Pending['action'], explain: Pending['explain'] = failure => {
    const code = failure instanceof ApiError ? failure.code : ''
    return code && t(code) !== code ? t(code) : t('Could not save this change. Reload and try again.')
  }, requirePassword = true) {
    if (pending.current) return
    const operation = { owner: getOwnerId(), action, explain }
    pending.current = operation
    setBusy(true); setError('')
    let waiting = false
    try {
      const info = await status()
      if (!current(operation)) return
      if (info.enabled && !info.fresh) {
        waiting = await ask(operation, info)
        return
      }
      if (!info.enabled && requirePassword) {
        try { await request('/api/v1/auth/reauthentication', undefined, true) }
        catch (failure) {
          if (!recentDenied(failure)) throw failure
          waiting = await ask(operation, await status())
          if (waiting) return
        }
      }
      if (!current(operation)) return
      try { await operation.action() }
      catch (failure) {
        if (!current(operation)) return
        if (!(failure instanceof ApiError) || !['work_step_up_required','recent_authentication_required'].includes(failure.code ?? '')) { mutationError(operation.explain(failure)); return }
        const latest = await status()
        if (!current(operation)) return
        if (latest.enabled && !latest.fresh || !latest.enabled && failure.code === 'recent_authentication_required') {
          waiting = await ask(operation, latest)
        } else mutationError(operation.explain(failure))
      }
    } catch {
      if (current(operation)) setError(t('Sign in again to confirm this change.'))
    } finally {
      if (pending.current === operation && !waiting) pending.current = null
      setBusy(false)
    }
  }

  async function confirmed() {
    const operation = pending.current
    if (!operation || !current(operation)) {
      cancel()
      setError(t('Account changed. Reload this page.'))
      return
    }
    setChallenge(null); setBusy(true); setError('')
    try { await operation.action() }
    catch (failure) { if (current(operation)) mutationError(operation.explain(failure)) }
    finally {
      if (pending.current === operation) pending.current = null
      setBusy(false)
    }
  }

  const confirmation = challenge && <Dialog open onOpenChange={open => { if (!open && !busy && challenge.kind === 'password') cancel() }}>
    {challenge.kind === 'factor' ? <FactorConfirmation onConfirmed={confirmed} onCancel={cancel} />
      : <DialogContent aria-label={t('Confirm your account')} className="v2-org-dialog" showCloseButton={false}>
        <AccountConfirmation methods={challenge.methods} returnPath={window.location.pathname + window.location.search}
          onConfirmed={confirmed} onCancel={cancel} />
      </DialogContent>}
  </Dialog>
  return { run, busy: busy || !!challenge, error, setError, confirmation }
}

function FactorConfirmation({ onConfirmed, onCancel }: { onConfirmed: () => Promise<void>; onCancel: () => void }) {
  useLocale()
  const [mode, setMode] = useState<'totp' | 'recovery'>('totp')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const executing = useRef(false)
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (executing.current) return
    const code = String(new FormData(event.currentTarget).get('code') ?? '').trim()
    if (!code) return
    executing.current = true
    setError(''); setBusy(true)
    try {
      await request(stepUp + '/verify', { method: 'POST', body: JSON.stringify({ code, method: mode }) }, true)
      await onConfirmed()
    } catch (failure) {
      setError(failure instanceof ApiError && failure.status === 429 ? t('Too many attempts. Try again later.')
        : failure instanceof ApiError && [400, 403].includes(failure.status) ? t('The verification code was not accepted.')
          : t('Could not confirm your account.'))
    } finally { executing.current = false; setBusy(false) }
  }
  return <DialogContent className="v2-org-dialog" showCloseButton={false} onKeyDown={event => { if (event.key === 'Escape' && !busy) onCancel() }}>
    <DialogHeader><DialogTitle>{t('Confirm your account')}</DialogTitle>
      <DialogDescription>{t('Verify with your authenticator app or a recovery code before continuing.')}</DialogDescription></DialogHeader>
    <form className="editor-form" onSubmit={event => void submit(event)}>
      <label className="field"><span>{t(mode === 'totp' ? 'Authenticator code' : 'Recovery code')}</span>
        <input key={mode} name="code" type="text" inputMode={mode === 'totp' ? 'numeric' : 'text'} autoComplete="one-time-code"
          pattern={mode === 'totp' ? '[0-9]{6}' : undefined} maxLength={mode === 'totp' ? 6 : 128} required disabled={busy} />
      </label>
      {error && <p role="alert" className="auth-error">{error}</p>}
      <div className="company-inline">
        <Button type="submit" disabled={busy}>{t('Confirm and continue')}</Button>
        <Button type="button" variant="ghost" disabled={busy} onClick={onCancel}>{t('Cancel')}</Button>
      </div>
    </form>
    <Button type="button" variant="outline" disabled={busy} onClick={() => { setError(''); setMode(mode === 'totp' ? 'recovery' : 'totp') }}>
      {t(mode === 'totp' ? 'Use a recovery code' : 'Use an authenticator code')}
    </Button>
  </DialogContent>
}
