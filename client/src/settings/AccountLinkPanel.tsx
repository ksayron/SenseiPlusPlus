import { LoadingState } from '../components/ui/loading'
import { useConfirmedAction } from './useConfirmedAction'
import { useEffect, useState, type FormEvent } from 'react'
import { useAccount } from '../auth/AccountContext'
import { request } from '../api'
import { Button } from '../components/ui/button'
import { useLoad } from '../learning/useLoad'
import { date, t, useLocale } from '../i18n'
import './account-link.css'

type LinkState = { id: string | null; peerName: string | null; peerEmail: string | null; peerType: string | null; version: number; versionToken: string }
type Challenge = { id: string; state: string; initiatorEmail: string; candidateEmail: string | null; initiatorType: string; expiresAt: string; versionToken: string; code?: string }
const path = '/api/v1/auth/account-link'
export function AccountLinkPanel() {
  useLocale()
  const account = useAccount(), action = useConfirmedAction()
  const state = useLoad(() => request<LinkState>(path, undefined, true), account.id)
  const [challenge, updateChallenge] = useState<Challenge | null>(null), [claim, setClaim] = useState('')
  const storageKey = `sensei:account-link-request:${account.id}`
  function setChallenge(value: Challenge | null) {
    updateChallenge(value)
    try { if (value) sessionStorage.setItem(storageKey, value.id); else sessionStorage.removeItem(storageKey) } catch { /* State remains usable without browser storage. */ }
  }
  useEffect(() => {
    let active = true, saved: string | null = null
    try { saved = sessionStorage.getItem(storageKey) } catch { /* Browser storage may be disabled. */ }
    if (saved && /^[0-9a-f-]{36}$/i.test(saved)) void request<Challenge>(`${path}/requests/${saved}`, undefined, true).then(row => {
      if (active) updateChallenge(row.state === 'Completed' ? null : row)
    }).catch(() => { try { sessionStorage.removeItem(storageKey) } catch { /* Ignore unavailable storage. */ } })
    return () => { active = false }
  }, [storageKey])
  const [removing, setRemoving] = useState(false), [notice, setNotice] = useState('')
  async function start() {
    setNotice(''); const row = await request<Challenge>(`${path}/requests`, { method: 'POST' }, true); setChallenge(row)
  }
  async function propose(e: FormEvent) {
    e.preventDefault(); await action.run(async () => {
      setChallenge(await request<Challenge>(`${path}/claim`, { method: 'POST', body: JSON.stringify({ code: claim.trim() }) }, true)); setClaim('')
    })
  }
  async function refresh() {
    if (!challenge) return
    try {
      const row = await request<Challenge>(`${path}/requests/${challenge.id}`, undefined, true)
      setChallenge(row.state === 'Completed' ? null : { ...row, code: challenge.code }); state.reload()
    } catch { action.setError(t('Could not refresh the link request. Try again.')) }
  }
  const link = state.data
  return <section className="account-link-panel" aria-labelledby="account-link-title">
    <h2 id="account-link-title">{t('Personal and Work account link')}</h2>
    {state.error ? <><p role="alert">{t('Could not load the account link.')}</p><Button variant="secondary" onClick={state.reload}>{t('Try again')}</Button></> : !link ? <LoadingState label={t('Loading account link…')} layout="form" /> : link.id ? <>
      <p><strong>{link.peerName}</strong> · {link.peerEmail}</p>
      <p>{t('Linking keeps account logins and data separate. Each Personal save requires confirmation.')}</p>
      {removing ? <div className="link-confirmation"><h3>{t('Unlink accounts?')}</h3><p>{t('Saved Personal records remain. New transfers stop and review access is revoked.')}</p><div className="link-actions">
        <Button disabled={action.busy} onClick={() => void action.run(async () => {
          await request(`${path}/${link.id}`, { method: 'DELETE', headers: { 'If-Match': `"${link.versionToken}"` } }, true)
          setRemoving(false); setChallenge(null); state.reload(); setNotice('Accounts unlinked.')
        })}>{t('Unlink accounts')}</Button><Button variant="ghost" disabled={action.busy} onClick={() => setRemoving(false)}>{t('Cancel')}</Button></div></div>
        : <Button variant="secondary" disabled={action.busy} onClick={() => setRemoving(true)}>{t('Unlink accounts')}</Button>}
    </> : <>
      <p>{t('Link one Personal account to one Work account. Linking does not transfer data or give the company access to Personal history.')}</p>
      <Button disabled={action.busy} onClick={() => void action.run(start)}>{t('Start account link')}</Button>
      <form className="link-code-form" onSubmit={e => void propose(e)}><label className="field"><span>{t('Code from the other account')}</span><input value={claim} onChange={e => setClaim(e.target.value)} autoComplete="off" spellCheck={false} maxLength={64} required disabled={action.busy} /></label>
        <Button type="submit" variant="secondary" disabled={action.busy || claim.trim().length !== 64}>{t('Propose account link')}</Button></form>
    </>}
    {challenge && <div className="link-request"><h3>{t('Account link request')}</h3>
      <p>{challenge.initiatorEmail}{challenge.candidateEmail && <> → {challenge.candidateEmail}</>}</p>
      {challenge.code && challenge.state === 'Pending' && <><label className="field"><span>{t('Link code')}</span><input readOnly value={challenge.code} onFocus={e => e.currentTarget.select()} /></label>
        <p>{t('In a separate browser session, sign in to the other account and enter this code in Settings. Return here to review and confirm the proposed pair.')}</p></>}
      {challenge.state === 'Claimed' && <p>{t('The account that started this request must confirm the proposed pair.')}</p>}
      {challenge.state === 'Expired' && <p role="status">{t('This link request expired. Start a new request.')}</p>}
      <p>{t('Expires {time}', { time: date(challenge.expiresAt, { hour: '2-digit', minute: '2-digit' }) })}</p>
      <div className="link-actions"><Button variant="secondary" disabled={action.busy} onClick={() => void refresh()}>{t('Refresh request')}</Button>
        {challenge.state === 'Claimed' && challenge.initiatorType === account.accountType && <Button disabled={action.busy} onClick={() => void action.run(async () => {
          await request(`${path}/requests/${challenge.id}/confirm`, { method: 'POST', headers: { 'If-Match': `"${challenge.versionToken}"` } }, true)
          setChallenge(null); state.reload(); setNotice('Accounts linked.')
        })}>{t('Confirm account link')}</Button>}</div>
    </div>}
    {notice && <p role="status">{t(notice)}</p>}{action.error && <p role="alert">{action.error}</p>}{action.confirmation}
  </section>
}
