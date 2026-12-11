import { useRef, useState, type ReactNode } from 'react'
import { AccountConfirmation } from '../auth/ExternalAuthentication'
import type { AuthenticationMethods } from '../auth/external'
import { ApiError, getOwnerId, request } from '../api'
import { t } from '../i18n'

export function useConfirmedAction(onMutationError?: (message:string)=>void) {
  const [busy, setBusy] = useState(false), [error, setError] = useState('')
  const [methods, setMethods] = useState<AuthenticationMethods | null>(null)
  const pending = useRef<{ owner: string; perform: () => Promise<void> } | null>(null)
  async function perform(action: () => Promise<void>) {
    setBusy(true); setError('')
    try { await action(); pending.current = null; setMethods(null) }
    catch (e) {
      const code = e instanceof ApiError ? e.code : '', translated = code ? t(code) : ''
      const detail=translated && translated !== code ? translated : t('Could not save this change. Reload and try again.');setError(detail);onMutationError?.(detail)
    }
    finally { setBusy(false) }
  }
  async function run(action: () => Promise<void>) {
    const owner = getOwnerId()
    setBusy(true); setError('')
    try { await request('/api/v1/auth/reauthentication', undefined, true) }
    catch {
      if (owner !== getOwnerId()) { setError(t('Account changed. Reload this page.')); setBusy(false); return }
      try { pending.current = { owner, perform: action }; setMethods(await request<AuthenticationMethods>('/api/v1/auth/methods', undefined, true)) }
      catch { setError(t('Sign in again to confirm this change.')) }
      setBusy(false); return
    }
    if (owner !== getOwnerId()) { setError(t('Account changed. Reload this page.')); setBusy(false); return }
    await perform(action)
  }
  const confirmation: ReactNode = methods && <AccountConfirmation methods={methods} returnPath={window.location.pathname + window.location.search} onCancel={() => { setMethods(null); pending.current = null }} onConfirmed={async () => {
    const saved = pending.current
    if (!saved || saved.owner !== getOwnerId()) { setError(t('Account changed. Reload this page.')); setMethods(null); return }
    await perform(saved.perform)
  }} />
  return { run, busy, error, setError, confirmation }
}
