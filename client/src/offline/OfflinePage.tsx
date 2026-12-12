import { ConfirmRemoval } from '../components/ConfirmRemoval'
import { Spinner } from '../components/ui/loading'
import { t, useLocale, intlLocale } from '../i18n'
import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { CloudOff, Download, RefreshCw } from 'lucide-react'
import { ApiError } from '../api'
import { useAccount } from '../auth/AccountContext'
import { Button } from '../components/ui/button'
import { download, isSynchronizing, synchronize } from './sync'
import { exportWorkspace, forget, update } from './store'
import { localCommand, project, resolveOperation } from './runtime'
import { versionToken } from './policy'
import type { Assessment } from './types'
import { useWorkspace } from './useWorkspace'
import './offline.css'

export function OfflineStatus() {
  useLocale();
  const value = useWorkspace()
  const [online, setOnline] = useState(navigator.onLine)
  useEffect(() => {
    const update = () => setOnline(navigator.onLine)
    window.addEventListener('online', update); window.addEventListener('offline', update)
    return () => { window.removeEventListener('online', update); window.removeEventListener('offline', update) }
  }, [])
  if (!value?.enabled || !value.activePack) return null
  const pending = value.operations.filter(x => x.receipt?.status !== 'accepted').length
  const conflicted = value.operations.some(x => x.receipt?.status === 'conflict' || x.receipt?.status === 'rejected')
  if (online && !pending && !conflicted && !isSynchronizing()) return null
  return <div className="offline-status" role="status">
    {isSynchronizing() ? <Spinner /> : <CloudOff size={18} aria-hidden="true" />}
    <span>{isSynchronizing() ? <span className="sr-only">{t("Syncing…")}</span> : conflicted ? t("Sync needs review") : !online ? t("Offline learning") : pending ? t("Changes waiting to sync") : t("Confirmed by server")}{pending ? t(" · {v0} operations saved on this device · progress is provisional", { v0: pending }) : ''}</span>
    <Link to="/settings#accessability">{t("Offline library")}</Link>
  </div>
}
export function OfflinePage({ embedded = false }: { embedded?: boolean }) {
  useLocale();
  const heading = useRef<HTMLHeadingElement>(null)
  const Heading = embedded ? 'h3' : 'h2'
  const ConflictHeading = embedded ? 'h4' : 'h3'
  const account = useAccount(), value = useWorkspace()
  const [busy, setBusy] = useState(false), [error, setError] = useState('')
  const [receipt, setReceipt] = useState<Awaited<ReturnType<typeof exportWorkspace>>>()
  const exported = !!receipt && receipt.owner === account.id && receipt.deviceId === value?.deviceId && receipt.sequence === value.sequence
  const [storageEstimate, setStorageEstimate] = useState<StorageEstimate>()
  useEffect(() => { void navigator.storage?.estimate?.().then(setStorageEstimate).catch(() => undefined) }, [value?.sequence, value?.activePack])
  const [shellReady, setShellReady] = useState(!!navigator.serviceWorker?.controller)
  useEffect(() => {
    if (!('serviceWorker' in navigator)) return
    const ready = () => setShellReady(!!navigator.serviceWorker.controller)
    navigator.serviceWorker.addEventListener('controllerchange', ready)
    void navigator.serviceWorker.getRegistration().then(registration => { if (registration?.active) setShellReady(true) })
    return () => navigator.serviceWorker.removeEventListener('controllerchange', ready)
  }, [])
  async function perform(action: () => Promise<unknown>) {
    setBusy(true); setError('')
    try { await action() } catch (e) { setError(e instanceof ApiError && e.status === 401 ? 'Sign in again to sync. Downloaded learning and pending work are still on this device.' : e instanceof Error ? e.message : 'The operation failed. Your saved work is retained.') }
    finally { setBusy(false) }
  }
  const projection = value?.activePack ? project(value) : null
  const pack = value?.packs.find(x => x.manifest.sha256 === value.activePack)
  const problems = value?.operations.filter(x => x.receipt?.status === 'conflict' || x.receipt?.status === 'rejected') ?? []
  const pending = value?.operations.length ?? 0
  return <div className="offline-library">
    <section className="learning-panel">
      <Heading ref={heading} tabIndex={-1}>{t("Offline library")}</Heading>
      <p>{t("Download published materials for this account. Saved learning data remains on this device when the server is unavailable.")}</p>
      <p>{t("Offline storage is optional and belongs to this account. Anyone with access to this browser profile may be able to read it.")}</p>
      {(error || value?.error) && <p role="alert" className="learning-error">{t(error || value?.error)}</p>}
      <div className="learning-actions">
        <Button className="primary-button" disabled={busy} onClick={() => void perform(() => download(account))}>{busy && <Spinner data-icon="inline-start" />}{!busy && <Download size={16} />}{pack ? t("Update downloaded library") : t("Enable and download")}</Button>
        {pack && <Button variant="secondary" disabled={busy || isSynchronizing()} onClick={() => void perform(() => synchronize())}><RefreshCw size={16} /> {t(" Sync now")}</Button>}
        <Button variant="ghost" onClick={() => window.dispatchEvent(new Event('sensei-online-sign-in'))}>{t("Sign in to sync")}</Button>
      </div>
      {value && value.packs.length > 1 && <label className="field"><span>{t("Preferred saved download")}</span><select value={value.activePack} disabled={busy} onChange={event => { const digest = event.target.value; void perform(() => update(account.id, current => { if (current.packs.some(x => x.manifest.sha256 === digest)) current.activePack = digest })) }}>
        {value.packs.map((saved, index) => <option key={saved.manifest.sha256} value={saved.manifest.sha256}>{saved.downloadedAt ? new Date(saved.downloadedAt).toLocaleString(intlLocale()) : t("Saved download {v0}", { v0: index + 1 })} · {saved.manifest.exerciseVersions.length} {t("Exercises")}</option>)}
      </select><small>{t("Earlier downloads remain available after ordinary withdrawal. A curriculum reset removes retired content when this device reconnects.")}</small></label>}
      {pack && <dl className="offline-facts">
        <div><dt>{t("Availability")}</dt><dd>{shellReady ? t("Ready for offline use") : t("Learning pack saved; offline app launch is not ready yet. Open the installed build before disconnecting.")}</dd></div>
        <div><dt>{t("Downloaded content")}</dt><dd>{projection?.pack.exercises.length} {t(" exercises · ")}{projection?.pack.materials.length} {t(" materials · ")}{pack.manifest.locale}</dd></div>
        <div><dt>{t("Content storage")}</dt><dd>{Math.ceil(value!.packs.reduce((sum, x) => sum + x.manifest.size, 0) / 1024)} {t(" KiB · ")}{value!.packs.length} {t(" retained versions")}</dd></div>
        {storageEstimate?.quota != null && <div><dt>{t("Browser storage for this site")}</dt><dd>{((storageEstimate.usage ?? 0) / 1048576).toFixed(1)} {t(" MiB used of ")}{(storageEstimate.quota / 1048576).toFixed(0)} {t(" MiB")}</dd></div>}
        <div><dt>{t("Last server confirmation")}</dt><dd>{value?.lastSync ? new Date(value.lastSync).toLocaleString(intlLocale()) : t("Not synchronized yet")} · {pending} {t(" pending operations")}</dd></div>
      </dl>}
      {pack && <><p>{value?.persistent ? t("Persistent browser storage was granted.") : t("The browser may clear device storage. Keep an export of unsynchronized work and sync when you can.")} {t(" External reference links need a connection.")}</p><Link to="/practice/session-setup">{t("Start downloaded practice")}</Link></>}
    </section>
    {projection && <section className="learning-panel">
      <Heading>{t("Your learning priorities")}</Heading>
      <p>{t("Self-assessment guides practice selection. It does not replace exercise results or prove competence.")}</p>
      <div className="offline-preferences">
        {projection.pack.topics.filter(t => !projection.deletedConceptIds.includes(t.concept.id)).map(topic => {
          const id = topic.concept.id, preference = projection.preferences.find(x => x.conceptId === id), review = projection.reviews.find(x => x.conceptId === id)
          return <div className="offline-preference" key={id}>
            <div><Link to={`/learn/topics/${id}`}>{topic.concept.name}</Link><small>{review ? t("Next review: {v0} · step {v1}{v2}", { v0: new Date(review.dueAt).toLocaleDateString(intlLocale()), v1: review.stage + 1, v2: projection.provisional ? t(' · provisional') : '' }) : t("No objective review scheduled yet")}</small></div>
            <label className="inline-choice"><input type="checkbox" key={`interest-${preference?.interestVersion ?? 0}`} defaultChecked={preference?.interested ?? false} disabled={busy} onChange={e => { const interested = e.target.checked; void perform(() => localCommand('profile.interest', id, { conceptId: id, interested }, preference?.interestVersion ? versionToken(preference.interestVersion) : null)) }} /> {t(" Interested")}</label>
            <label>{t("Self-assessment")}<select aria-label={t("Self-assessment for {v0}", { v0: topic.concept.name })} key={`assessment-${preference?.assessmentVersion ?? 0}`} defaultValue={preference?.selfAssessment ?? ''} disabled={busy} onChange={e => { const selfAssessment = e.target.value as Assessment; void perform(() => localCommand('profile.assessment', id, { conceptId: id, selfAssessment }, preference?.assessmentVersion ? versionToken(preference.assessmentVersion) : null)) }}><option value="" disabled>{t("Not set")}</option><option value="Unfamiliar">{t("Unfamiliar")}</option><option value="PartlyFamiliar">{t("Partly familiar")}</option><option value="Confident">{t("Confident")}</option></select></label>
          </div>
        })}
      </div>
      <p>{t("Review intervals: ")}{projection.manifest.reviewIntervals.join(' / ')} {t(" days. An unassisted correct answer advances a due review, an error returns to the first step. Self-review and assistance do not advance it. Device dates are provisional; the server confirms interval advances.")}</p>
    </section>}
    {!!problems.length && <section className="learning-panel">
      <Heading>{t("Review synchronization conflicts")}</Heading>
      <p>{t("The server version is preserved. Your original input and dependent operations remain available in the export, including after you resolve a conflict.")}</p>
      {problems.map(operation => <article className="offline-conflict" key={operation.operationId}>
        <ConflictHeading>{operation.kind} · {operation.receipt?.code}</ConflictHeading>
        <details><summary>{t("Inspect my saved edit")}</summary><pre>{JSON.stringify(operation.payload, null, 2)}</pre></details>
        <details><summary>{t("Inspect server version")}</summary><pre>{JSON.stringify(operation.kind.startsWith('goal.') ? value?.server.goals.find(x => x.id === operation.targetId) : operation.kind.startsWith('profile.') ? value?.server.preferences.find(x => x.conceptId === operation.targetId) : operation.kind.startsWith('roadmap.') ? value?.server.roadmaps.find(x => x.enrollment?.id === operation.targetId) : value?.server.sessions.find(x => x.id === operation.targetId), null, 2) ?? t("This resource was removed or is unavailable.")}</pre></details>
        <div className="learning-actions">
          {['goal.save', 'profile.assessment', 'profile.interest', 'roadmap.update'].includes(operation.kind) && <Button disabled={busy} onClick={() => void perform(() => resolveOperation(operation.operationId, true))}>{t("Apply my edit to the current version")}</Button>}
          <Button variant="secondary" disabled={busy} onClick={() => void perform(() => resolveOperation(operation.operationId, false))}>{t("Use server version for this edit and its dependents")}</Button>
        </div>
      </article>)}
    </section>}
    {pack && <section className="learning-panel">
      <Heading>{t("Keep a copy of your work")}</Heading>
      <p>{t("The export includes your answers, local changes and synchronization receipts. Store it privately. Removing device data does not delete synchronized server history.")}</p>
      <Button variant="secondary" disabled={busy} onClick={() => void perform(async () => { setReceipt(await exportWorkspace(account.id)) })}>{t("Export device data")}</Button>
      {exported && <p role="status">{t("Export downloaded. Check that the file is saved before removing device data.")}</p>}
      {value && value.owner === account.id && (!pending || exported) && <div className="offline-removal">
        <ConfirmRemoval target={JSON.stringify([account.id, value.deviceId, value.activePack, value.sequence, exported])}
          disabled={busy || isSynchronizing()} fallback={heading}
          trigger={t(pending ? 'Remove exported device data' : 'Remove device data')}
          title={t('Remove this account’s data from this device?')}
          description={t('Remove all downloaded learning and local work for this account? Check your export before continuing.')}
          confirm={t('Remove device data')}
          onConfirm={() => perform(() => forget(account.id, value, exported ? receipt.sequence : null))} />
      </div>}
    </section>}
  </div>
}
