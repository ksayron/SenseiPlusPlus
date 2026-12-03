import { useResource } from './resource'
import { useState, type FormEvent } from 'react'
import { admin } from './api'
import { Button, Empty, ErrorNotice, Field, Loading, PageHeading } from './common'
import type { AccessInput, Role, User } from './contracts'
import { dateTime, useAdminText } from './i18n'

export function UsersPage() {
  const t = useAdminText(), [search, setSearch] = useState(''), resource = useResource(() => admin.users(search), search)
  const [selected, setSelected] = useState<User | null>(null), [busy, setBusy] = useState(false), [error, setError] = useState(''), [notice, setNotice] = useState('')
  async function save(user: User, input: AccessInput) { setBusy(true); setError(''); setNotice(''); try { const result = await admin.access(user, input); setSelected(result); setNotice('Changes saved.'); resource.reload() } catch (e) { setError(e instanceof Error ? e.message : 'Could not load this page.') } finally { setBusy(false) } }
  return <><PageHeading title={t('Users')}>{t('Manage account access while preserving learning history.')}</PageHeading><ErrorNotice message={error || resource.error} retry={resource.reload} />{notice && <p role="status" className="admin-notice">{t(notice)}</p>}
    <div className="admin-toolbar"><Field label={t('Search name or email')}><input type="search" value={search} onChange={e => setSearch(e.target.value)} /></Field></div>
    {resource.loading && !resource.data ? <Loading /> : <div className="admin-table-wrap" tabIndex={0}><table><caption className="sr-only">{t('Users')}</caption><thead><tr><th>{t('Account details')}</th><th>{t('Role')}</th><th>{t('Access')}</th><th>{t('Joined')}</th><th>{t('Actions')}</th></tr></thead><tbody>{resource.data?.map(user => <tr key={user.id} className={selected?.id === user.id ? 'is-selected' : ''}><td><strong>{user.displayName}</strong><small>{user.email}</small></td><td>{t(user.role)}</td><td><span className={`admin-badge ${user.banned || user.suspended ? 'admin-badge-muted' : 'admin-badge-success'}`}>{t(user.banned ? 'Banned' : user.suspended ? 'Suspended' : 'Available')}</span>{user.banned && user.banUntil && <small>{dateTime(user.banUntil)}</small>}</td><td>{dateTime(user.createdAt)}</td><td><Button variant="secondary" disabled={busy} onClick={() => { setSelected(user); setError(''); setNotice('') }}>{t('Open account')}</Button></td></tr>)}</tbody></table>{resource.data?.length === 0 && <Empty>{t('No accounts match this search.')}</Empty>}</div>}
    {selected ? <AccessEditor key={`${selected.id}:${selected.versionToken}`} user={selected} busy={busy} onSave={input => void save(selected, input)} onClose={() => setSelected(null)} /> : <p className="admin-note">{t('Choose an account to manage its role and access.')}</p>}
  </>
}
function AccessEditor({ user, busy, onSave, onClose }: { user: User; busy: boolean; onSave: (input: AccessInput) => void; onClose: () => void }) {
  const t = useAdminText(), [role, setRole] = useState<Role>(user.role), [suspended, setSuspended] = useState(user.suspended), [banned, setBanned] = useState(user.banned)
  const [indefinite, setIndefinite] = useState(!user.banUntil), [reason, setReason] = useState(user.reason), [confirmRevoke, setConfirmRevoke] = useState(false)
  const initialExpiry = user.banUntil && Date.parse(user.banUntil) > Date.now() ? new Date(user.banUntil) : new Date(Date.now() + 86400000)
  const localDate = new Date(initialExpiry.getTime() - initialExpiry.getTimezoneOffset() * 60000).toISOString().slice(0, 16)
  const [until, setUntil] = useState(localDate)
  const access = (): AccessInput => ({ role, suspended, banned, banUntil: banned && !indefinite ? new Date(until).toISOString() : null, reason })
  function submit(event: FormEvent<HTMLFormElement>) { event.preventDefault(); onSave(access()) }
  return <section className="admin-inline-editor"><div className="admin-section-heading"><h2>{user.displayName}</h2><Button variant="ghost" disabled={busy} onClick={onClose}>{t('Close')}</Button></div><p>{user.email}</p><form className="admin-form" onSubmit={submit}><fieldset disabled={busy}><div className="admin-grid-two"><Field label={t('Role')}><select value={role} onChange={e => setRole(e.target.value as Role)}>{['Learner', 'Editor', 'Admin'].map(x => <option key={x} value={x}>{t(x)}</option>)}</select></Field><div className="admin-access-toggles"><label className="admin-check"><input type="checkbox" checked={suspended} onChange={e => setSuspended(e.target.checked)} />{t('Suspend account')}</label><label className="admin-check"><input type="checkbox" checked={banned} onChange={e => setBanned(e.target.checked)} />{t('Ban account')}</label></div></div>
      {banned && <div className="admin-ban-options"><label className="admin-check"><input type="checkbox" checked={indefinite} onChange={e => setIndefinite(e.target.checked)} />{t('Indefinite ban')}</label>{!indefinite && <Field label={t('Ban expires')}><input type="datetime-local" required value={until} onChange={e => setUntil(e.target.value)} /></Field>}</div>}
      <Field label={t('Reason')}><textarea value={reason} maxLength={2000} rows={3} onChange={e => setReason(e.target.value)} /></Field><p className="admin-note">{t('Clearing the ban allows sign-in again if the account is not suspended.')}</p><div className="admin-actions"><Button type="submit">{t(busy ? 'Saving…' : 'Update access')}</Button><Button type="button" variant="secondary" onClick={() => setConfirmRevoke(true)}>{t('Revoke sessions')}</Button></div></fieldset></form>
    {confirmRevoke && <div className="admin-confirm"><h3>{t('Revoke all sessions for this account?')}</h3><p>{t('The user will need to sign in again on every connected device.')}</p><div className="admin-actions"><Button disabled={busy} onClick={() => onSave({ role: user.role, suspended: user.suspended, banned: user.banned, banUntil: user.banUntil, reason: user.reason, revokeSessions: true })}>{t('Revoke sessions')}</Button><Button variant="secondary" disabled={busy} onClick={() => setConfirmRevoke(false)}>{t('Cancel')}</Button></div></div>}
  </section>
}
