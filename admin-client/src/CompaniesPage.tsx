import { useState, type FormEvent } from 'react'
import { request } from '../../client/src/api'
import { useLoad } from '../../client/src/learning/useLoad'
import { CompanyField, CompanyNotice, CompanySection, Delivery } from '../../client/src/work/CompanyControls'
import type { Invitation } from '@sensei/web-contracts'
import { companySend, formValues } from '../../client/src/work/company-api'
import { Button } from './common'
import { useAdminText } from './i18n'
import '../../client/src/work/work.css'

type Company = { id: string; name: string }
type CompanyRequest = { id: string; company: string; contact: string; email: string; details: string; state: string; review: string; versionToken: string }
type Domain = { domain: string; organizationId: string; evidence: string; approvedAt: string; active: boolean }
const base = '/api/v1/admin/companies'
export function CompaniesPage() {
  const t = useAdminText(), [selected, setSelected] = useState('')
  const state = useLoad(async () => ({ companies: await request<Company[]>(base), requests: await request<CompanyRequest[]>(`${base}/requests`), domains: await request<Domain[]>(`${base}/domains`) }), 'companies')
  const [error, setError] = useState(''), [busy, setBusy] = useState(false), [delivery, setDelivery] = useState<Invitation>()
  const invitations = useLoad(() => selected ? request<Invitation[]>(`${base}/${selected}/invitations`) : Promise.resolve([]), selected)
  async function create(e: FormEvent<HTMLFormElement>) {
    e.preventDefault(); setBusy(true); setError('')
    try { const result = await companySend<Company & { invitation: Invitation }>(base, formValues(e.currentTarget)); setSelected(result.id); setDelivery(result.invitation); state.reload() }
    catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  async function review(e: FormEvent<HTMLFormElement>, row: CompanyRequest) {
    e.preventDefault(); setBusy(true); setError('')
    const data = new FormData(e.currentTarget)
    try { const result = await companySend<{ invitation?: Invitation }>(`${base}/requests/${row.id}/review`, { approve: data.get('decision') === 'Approve', notes: data.get('notes') }, row.versionToken); setDelivery(result.invitation); state.reload() }
    catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  async function approveDomain(e: FormEvent<HTMLFormElement>) {
    e.preventDefault(); setBusy(true); setError('')
    try { await companySend(`${base}/${selected}/domains`, formValues(e.currentTarget)); state.reload() }
    catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  async function revoke(domain: string) {
    setBusy(true); setError(''); try { await companySend(`${base}/domains/${encodeURIComponent(domain)}`, undefined, undefined, 'DELETE'); state.reload() } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  async function reissue(i: Invitation) {
    setBusy(true); setError(''); try { setDelivery(await companySend(`${base}/${selected}/invitations/${i.id}/reissue`, {}, i.versionToken)); invitations.reload() } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  return <div className="work-page"><h1>{t('Companies')}</h1><CompanyNotice error={error || state.error || invitations.error} />{delivery && <section className="company-section"><h2>{t('Account activation')}</h2><p>{delivery.email}</p><Delivery value={delivery} /></section>}
    <CompanySection title="Company requests">{state.data?.requests.length === 0 && <p>{t('No company requests.')}</p>}<ul className="company-rows">{state.data?.requests.map(r => <li key={r.id}><h3>{r.company}</h3><span>{r.contact} · {r.email}</span><p className="company-user-text">{r.details}</p><strong>{t(r.state)}</strong>{r.state === 'Pending' ? <form className="company-form" onSubmit={e => void review(e, r)}><fieldset disabled={busy}><label className="field"><span>{t('Review decision')}</span><select aria-label={t('Review decision')} name="decision"><option value="Approve">{t('Approve')}</option><option value="Reject">{t('Reject')}</option></select></label><CompanyField label="Review notes" name="notes" maxLength={2000} /><p>{t('Approval creates the company and provisions its initial Work manager.')}</p><Button type="submit">{t('Record review')}</Button></fieldset></form> : <p>{r.review}</p>}</li>)}</ul></CompanySection>
    <CompanySection title="Create company"><form className="company-form" onSubmit={e => void create(e)}><fieldset disabled={busy}><CompanyField label="Company name" name="name" /><CompanyField label="Manager name" name="managerName" /><CompanyField label="Manager email" name="managerEmail" type="email" maxLength={256} /><Button type="submit">{t('Create company and manager')}</Button></fieldset></form></CompanySection>
    <CompanySection title="Registered companies"><label className="field"><span>{t('Company')}</span><select aria-label={t('Company')} value={selected} onChange={e => { setSelected(e.target.value); setDelivery(undefined) }}><option value="">{t('Select company')}</option>{state.data?.companies.map(c => <option value={c.id} key={c.id}>{c.name}</option>)}</select></label>
      {selected && <><h3>{t('Invitations and activation')}</h3><ul className="company-rows">{invitations.data?.map(i => <li key={i.id}><strong>{i.displayName}</strong><span>{i.email} · {t(i.state)}</span>{i.state === 'Pending' && <Button variant="secondary" disabled={busy} onClick={() => void reissue(i)}>{t('Reissue activation link')}</Button>}</li>)}</ul>
      <h3>{t('Company domains')}</h3><p>{t('Verify company control outside Sensei++, then record the evidence. Approval automatically enrolls verified emails on this exact domain. Public email services cannot be approved.')}</p>
      <form className="company-form" onSubmit={e => void approveDomain(e)}><fieldset disabled={busy}><CompanyField label="Company domain" name="domain" maxLength={253} /><CompanyField label="Ownership evidence" name="evidence" maxLength={2000} /><label className="company-checkbox"><input type="checkbox" required /><span>{t('Company control of this domain has been verified.')}</span></label><Button type="submit">{t('Approve company domain')}</Button></fieldset></form>
      <ul className="company-rows">{state.data?.domains.filter(d => d.organizationId === selected).map(d => <li key={d.domain}><strong>{d.domain}</strong><p>{d.evidence}</p><span>{t(d.active ? 'Approved' : 'Revoked')}</span>{d.active && <Button variant="secondary" disabled={busy} onClick={() => void revoke(d.domain)}>{t('Revoke domain approval')}</Button>}</li>)}</ul></>}
    </CompanySection>
  </div>
}
