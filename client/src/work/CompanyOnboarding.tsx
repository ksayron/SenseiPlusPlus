import { LoadingState, Spinner } from '../components/ui/loading'
import { useState, type FormEvent } from 'react'
import { Link, useParams } from 'react-router-dom'
import { AuthGate } from '../auth/AuthGate'
import { useAccount } from '../auth/AccountContext'
import { resetCsrf } from '../api'
import { notifyAccounts } from '../auth/external'
import { t, useLocale } from '../i18n'
import { LanguagePicker } from '../i18n/LanguagePicker'
import { Button } from '../components/ui/button'
import { useLoad } from '../learning/useLoad'
import { request } from '../api'
import { CompanyField, CompanyNotice, CompanySection, Delivery } from './CompanyControls'
import { companySend, formValues, type Invitation } from './company-api'
import './work.css'

function CompanyFrame({ children }: { children: React.ReactNode }) {
  useLocale()
  return <main className="company-public"><header><Link to="/">Sensei++</Link><LanguagePicker /></header>{children}<Link to="/">{t('Open application')}</Link></main>
}
export function CompanyRequestPage() {
  useLocale()
  const [busy, setBusy] = useState(false), [error, setError] = useState(''), [sent, setSent] = useState(false)
  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault(); const body = formValues(e.currentTarget); setBusy(true); setError('')
    try { await companySend('/api/v1/auth/company/requests', body); setSent(true) } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  return <CompanyFrame><h1>{t('Company request')}</h1>{sent ? <p role="status">{t('Request submitted for Admin review. No company or Work account has been created.')}</p> : <form onSubmit={e => void submit(e)} className="company-form"><fieldset disabled={busy}>
    <CompanyField label="Company name" name="company" /><CompanyField label="Contact name" name="contact" /><CompanyField label="Contact email" name="email" type="email" maxLength={256} />
    <label className="field"><span>{t('Request details')}</span><textarea name="details" required maxLength={2000} rows={4} /></label>
    <Button type="submit">{t(busy ? 'Submitting…' : 'Submit company request')}</Button></fieldset></form>}<CompanyNotice error={error} /></CompanyFrame>
}
export function CompanyActivationPage() {
  useLocale()
  const { id = '' } = useParams(), [token] = useState(() => new URLSearchParams(window.location.hash.slice(1)).get('token') ?? '')
  const state = useLoad(() => companySend<Invitation>(`/api/v1/auth/company/invitations/${id}/preview`, { token }), id)
  return <CompanyFrame><h1>{t('Company invitation')}</h1>{state.error ? <CompanyNotice error={state.error} /> : !state.data ? <LoadingState label={t('Loading invitation…')} layout="form" /> : <>
    <p><strong>{state.data.company}</strong></p><p>{state.data.email}</p>
    {state.data.requiresOwnerSignIn ? <><p>{t('Sign in to the invited Personal account to accept or decline. Sending an invitation does not change Personal access.')}</p><AuthGate><AcceptInvitation invitation={state.data} token={token} /></AuthGate></> : <AcceptInvitation invitation={state.data} token={token} />}
  </>}</CompanyFrame>
}
function AcceptInvitation({ invitation, token }: { invitation: Invitation; token: string }) {
  useLocale()
  const [busy, setBusy] = useState(false), [error, setError] = useState(''), [declined, setDeclined] = useState(false)
  async function act(password: string, decline: boolean) {
    setBusy(true); setError('')
    try {
      await companySend(`/api/v1/auth/company/invitations/${invitation.id}/${decline ? 'decline' : 'accept'}`, { token, password })
      if (decline) setDeclined(true)
      else { resetCsrf(); notifyAccounts(); window.location.assign('/work') }
    } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  if (declined) return <p role="status">{t('Invitation declined. Personal access is unchanged.')}</p>
  return <section>
    {invitation.requiresOwnerSignIn && <p>{t('Accepting moves the corporate sign-in to Work. Private history stays protected and can be restored with a verified personal email.')}</p>}
    <form className="company-form" onSubmit={e => { e.preventDefault(); void act(String(new FormData(e.currentTarget).get('password') ?? ''), false) }}><fieldset disabled={busy}>
      {!invitation.requiresOwnerSignIn && <><CompanyField label="Choose password" name="password" type="password" maxLength={256} /><p>{t('At least 12 characters, including uppercase, lowercase, a number, and a symbol.')}</p></>}
      <Button type="submit">{busy && <Spinner data-icon="inline-start" />}{t(invitation.requiresOwnerSignIn ? 'Accept Work invitation' : 'Activate Work account')}</Button>
      {invitation.requiresOwnerSignIn && <Button variant="secondary" type="button" onClick={() => void act('', true)}>{t('Decline invitation')}</Button>}
    </fieldset></form><CompanyNotice error={error} />
  </section>
}
type Recovery = { required: boolean; email: string; deliveryState?: string; localActivationUrl?: string }
export function PrivateRecoveryPanel() {
  const account = useAccount(), state = useLoad(() => request<Recovery>('/api/v1/auth/company/recovery', undefined, true), account.id)
  const [delivery, setDelivery] = useState<Recovery>(), [busy, setBusy] = useState(false), [error, setError] = useState('')
  if (state.error) return <CompanySection title="Recover private history"><CompanyNotice error={state.error} /><Button variant="secondary" onClick={state.reload}>{t('Try again')}</Button></CompanySection>
  if (!state.data?.required) return null
  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault(); setBusy(true); setError('')
    try { setDelivery(await companySend<Recovery>('/api/v1/auth/company/recovery', formValues(e.currentTarget))) } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  return <CompanySection title="Recover private history"><p>{t('Choose a personal email for the private history from your former Personal account. Company managers cannot access these records.')}</p>
    <form className="company-form" onSubmit={e => void submit(e)}><fieldset disabled={busy}><CompanyField label="Personal email" name="email" type="email" maxLength={256} /><Button type="submit">{t('Verify personal email')}</Button></fieldset></form><Delivery value={delivery ?? state.data} /><CompanyNotice error={error} />
  </CompanySection>
}
export function CompanyInboxPage() {
  useLocale()
  const account = useAccount(), state = useLoad(() => request<Invitation[]>('/api/v1/auth/company/invitations', undefined, true), account.id)
  const [delivery, setDelivery] = useState<Recovery>(), [error, setError] = useState(''), [busy, setBusy] = useState(false)
  async function verify() { setBusy(true); setError(''); try { setDelivery(await companySend('/api/v1/auth/company/email', {})) } catch (e) { setError((e as Error).message) } finally { setBusy(false) } }
  const work = account.accountType === 'Work'
  return <div className="work-page">
    <section className="company-section" aria-labelledby="invitation-inbox-heading">
      <h2 id="invitation-inbox-heading">{t('Invitation inbox')}</h2>
      <p>{t('Company invitations for {email}', { email: account.email })}</p>
      {state.error ? <><p role="alert">{t('Could not load company invitations.')}</p><Button variant="secondary" onClick={state.reload}>{t('Try again')}</Button></>
        : !state.data ? <LoadingState label={t('Loading company invitations:')} layout="form" />
        : state.data.length === 0 && <><p>{t('No pending invitations.')}</p><p>{t('If you expected an invitation, ask the sender to check the email address above.')}</p></>}
      <CompanyNotice error={error} />
    {state.data?.map(i => <section className="company-section" key={i.id}><h2>{i.company}</h2><p>{t(i.state)}</p><Delivery value={i} />{!i.localActivationUrl && <p>{t('Open the invitation link delivered to your email.')}</p>}</section>)}
      <Link to={work ? '/work' : '/'}>{t(work ? 'Back to Work' : 'Back to Home')}</Link>
    </section>
    {account.accountType !== 'Work' && <CompanySection title="Company email verification"><p>{t('A verified email on an Admin-approved company domain joins that company automatically. Private history remains protected.')}</p><Button disabled={busy} onClick={() => void verify()}>{t('Verify company email')}</Button>{delivery && <Delivery value={delivery} />}</CompanySection>}
    <PrivateRecoveryPanel />
  </div>
}
export function CompanyTokenPage({ recovery = false }: { recovery?: boolean }) {
  useLocale()
  const account = useAccount(), { id = '' } = useParams(), [token] = useState(() => new URLSearchParams(window.location.hash.slice(1)).get('token') ?? '')
  const [busy, setBusy] = useState(false), [error, setError] = useState(''), [done, setDone] = useState(false)
  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault(); setBusy(true); setError('')
    try {
      if (account.id !== id) throw new Error('Sign in to the account that requested this link.')
      await companySend(recovery ? '/api/v1/auth/company/recovery/complete' : '/api/v1/auth/company/email/confirm', { token, password: new FormData(e.currentTarget).get('password') ?? '' })
      if (recovery) setDone(true)
      else { resetCsrf(); notifyAccounts(); window.location.assign('/') }
    } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  return <CompanyFrame><h1>{t(recovery ? 'Recover private history' : 'Verify company email')}</h1>{done ? <><p role="status">{t('Private history is available with the personal email and password. Sign out of Work before signing in to Personal.')}</p><Link to="/sign-out">{t('Sign out')}</Link></> : <form className="company-form" onSubmit={e => void submit(e)}><fieldset disabled={busy}>{recovery && <><CompanyField label="Personal account password" name="password" type="password" maxLength={256} /><p>{t('At least 12 characters, including uppercase, lowercase, a number, and a symbol.')}</p></>}<Button type="submit">{t(recovery ? 'Restore Personal account' : 'Confirm email and join company')}</Button></fieldset></form>}<CompanyNotice error={error} /></CompanyFrame>
}
