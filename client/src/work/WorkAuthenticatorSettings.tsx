import { LoadingState, Spinner } from '../components/ui/loading'
import { useState, type SubmitEvent } from 'react'
import { ShieldCheck, ShieldOff } from 'lucide-react'
import { ApiError, request } from '../api'
import { useAccount } from '../auth/AccountContext'
import { Button } from '../components/ui/button'
import { t, useLocale } from '../i18n'
import { useLoad } from '../learning/useLoad'
import { authenticatorQr } from './authenticator-qr'
import './work-authenticator-settings.css'

type Setup = { setupToken: string; secret: string; otpauthUri: string }
type BackupCodes = { recoveryCodes: string[] }
type Status = { enabled: boolean; fresh: boolean }
type Operation = 'rotate' | 'remove'
const endpoint = '/api/v1/auth/step-up'

export function WorkAuthenticatorSettings() {
  useLocale()
  const { id } = useAccount()
  return <Authenticator key={id} owner={id} />
}

function Authenticator({ owner }: { owner: string }) {
  const status = useLoad(() => request<Status>(endpoint, undefined, true), owner)
  const [phase, setPhase] = useState<'password' | 'setup' | Operation>()
  const [setup, setSetup] = useState<Setup>()
  const [codes, setCodes] = useState<string[]>()
  const [codesSaved, setCodesSaved] = useState(false)
  const [enabledOverride, setEnabledOverride] = useState<boolean>()
  const [method, setMethod] = useState<'totp' | 'recovery'>('totp')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const enabled = enabledOverride ?? status.data?.enabled
  const qr = setup ? authenticatorQr(setup.otpauthUri) : null
  const post = <R,>(path: string, body: object) => request<R>(endpoint + path, { method: 'POST', body: JSON.stringify(body) }, true)

  function open(next?: typeof phase) { setPhase(next); setError(''); setNotice(''); setSetup(undefined); setMethod('totp') }
  async function submit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    const form = event.currentTarget
    const fields = new FormData(form)
    setBusy(true); setError(''); setNotice('')
    try {
      if (phase === 'password') {
        const next = await post<Setup>('/enroll', { password: fields.get('password') })
        form.reset()
        setSetup(next); setPhase('setup')
      } else if (phase === 'setup' && setup) {
        const next = await post<BackupCodes>('/enroll/confirm', { setupToken: setup.setupToken, code: String(fields.get('code')).trim() })
        setCodes(next.recoveryCodes); setEnabledOverride(true); open()
      } else if (phase === 'rotate' || phase === 'remove') {
        const payload = { method, code: String(fields.get('code')).trim() }
        if (phase === 'rotate') setCodes((await post<BackupCodes>('/recovery-codes', payload)).recoveryCodes)
        else { await post('/disable', payload); setEnabledOverride(false) }
        const removed = phase === 'remove'
        open()
        if (removed) setNotice('Authenticator removed.')
      }
    } catch (failed) {
      if (failed instanceof ApiError && failed.status === 429) setError('Too many attempts. Try again later.')
      else if (failed instanceof ApiError && failed.code && t(failed.code) !== failed.code) setError(t(failed.code))
      else if (failed instanceof ApiError && [400, 401, 403, 422].includes(failed.status)) setError(phase === 'password' ? 'Could not confirm your Work password.' : 'Could not verify the code. Check it and try again.')
      else setError('Could not update the authenticator. Try again.')
    } finally { setBusy(false) }
  }

  return <section className="work-authenticator" aria-labelledby="work-authenticator-title">
    <h3 id="work-authenticator-title">{t('Authenticator app')}</h3>
    {enabled === undefined && (status.error
      ? <><p role="alert">{t('Could not load authenticator status.')}</p><Button variant="secondary" onClick={status.reload}>{t('Try again')}</Button></>
      : <LoadingState label={t('Loading authenticator status:')} layout="form" />)}
    {enabled !== undefined && <p className="work-authenticator-status" data-enabled={enabled}>
      {enabled ? <ShieldCheck size={16} aria-hidden="true" /> : <ShieldOff size={16} aria-hidden="true" />}
      {t(enabled ? 'Authenticator enabled' : 'Authenticator not set up')}
    </p>}
    {notice && <p role="status">{t(notice)}</p>}
    {enabled !== undefined && !phase && !codes && <div className="work-authenticator-actions">
      {enabled ? <>
        <Button type="button" variant="secondary" onClick={() => open('rotate')}>{t('Replace backup codes')}</Button>
        <Button type="button" variant="outline" onClick={() => open('remove')}>{t('Remove authenticator')}</Button>
      </> : <Button type="button" onClick={() => open('password')}>{t('Set up authenticator')}</Button>}
    </div>}

    {phase && <form className="work-authenticator-form" onSubmit={event => void submit(event)} key={phase} aria-busy={busy}>
      {phase === 'password' && <label className="field"><span>{t('Work password')}</span><input autoFocus required type="password" name="password" autoComplete="current-password" maxLength={256} disabled={busy} /></label>}
      {phase === 'setup' && setup && <>
        {qr && <div className="work-authenticator-qr">
          <svg viewBox={'0 0 ' + qr.size + ' ' + qr.size} aria-hidden="true" shapeRendering="crispEdges"><rect width={qr.size} height={qr.size} fill="#fff" /><path d={qr.path} fill="#000" /></svg>
          <p>{t('Scan the QR code with your authenticator app, or enter the setup key manually.')}</p>
        </div>}
        <label className="field"><span>{t('Setup key')}</span><input type="text" readOnly value={setup.secret} spellCheck={false} autoComplete="off" /></label>
        {!qr && <p>{t('Enter the setup key in your app as a time-based account.')}</p>}
      </>}
      {(phase === 'rotate' || phase === 'remove') && <>
        <p>{t(phase === 'rotate' ? 'Replacing backup codes invalidates all previous codes.' : 'Removing the authenticator also invalidates your backup codes.')}</p>
        <label className="field"><span>{t('Verification method')}</span><select value={method} disabled={busy} onChange={event => { setMethod(event.target.value as typeof method); setError('') }}>
          <option value="totp">{t('Authenticator code')}</option><option value="recovery">{t('Backup code')}</option>
        </select></label>
      </>}
      {phase !== 'password' && <label className="field"><span>{t(method === 'totp' ? 'Authenticator code' : 'Backup code')}</span>
        <input key={method} autoFocus required name="code" inputMode={method === 'totp' ? 'numeric' : 'text'} pattern={method === 'totp' ? '[0-9]{6}' : undefined}
          maxLength={method === 'totp' ? 6 : 96} autoComplete="one-time-code" autoCapitalize="none" spellCheck={false} disabled={busy} />
      </label>}
      {error && <p role="alert">{t(error)}</p>}
      <div className="work-authenticator-actions">
        <Button type="submit" disabled={busy}>{busy && <Spinner data-icon="inline-start" />}{t(phase === 'password' ? 'Continue setup' : phase === 'setup' ? 'Verify and enable' : phase === 'rotate' ? 'Confirm replacement' : 'Confirm removal')}</Button>
        <Button type="button" variant="secondary" disabled={busy} onClick={() => open()}>{t('Cancel')}</Button>
      </div>
    </form>}

    {codes && <section className="work-authenticator-codes" aria-labelledby="work-backup-codes-title">
      <h4 id="work-backup-codes-title">{t('Backup codes')}</h4>
      <p>{t('Save these codes now. Each can be used once and will not be shown again.')}</p>
      <ul>{codes.map(code => <li key={code}><code>{code}</code></li>)}</ul>
      <label><input type="checkbox" checked={codesSaved} onChange={event => setCodesSaved(event.target.checked)} /> {t('I saved these codes')}</label>
      <Button type="button" variant="secondary" disabled={!codesSaved} onClick={() => { setCodes(undefined); setCodesSaved(false) }}>{t('Done')}</Button>
    </section>}
  </section>
}

