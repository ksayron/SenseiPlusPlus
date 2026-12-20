import { ContextHelp } from './ContextHelp'
import { useEffect, useState } from 'react'
import * as api from './api'
import type { HotfixDraft, Profile } from './api'
import { ExternalContextView } from './ExternalContextPicker'
import type { ExternalContextSnapshot } from './api'
import en from './i18n/en.json'
import { WorkReportAttributes } from './WorkReportAttributes'

type T = (key: keyof typeof en) => string
export function HotfixPanel({ draft, profile, t, changed, activity, dirty }: { draft: HotfixDraft; profile: Profile; t: T; changed: (d: HotfixDraft) => void; activity: (b: boolean) => void; dirty: (b: boolean) => void }) {
  const [presentation, setPresentation] = useState(draft.presentation), [busy, setBusy] = useState(false), [error, setError] = useState('')
  const [preview, setPreview] = useState<{ contextFreshness?: { changed: boolean } | null; digest: string; payload: { externalContext?: ExternalContextSnapshot | null; mode: string; fingerprint: string; organizationId?: string; projectId?: string; repositoryId?: string; checkRevision?: number; presentation: { title: string; summary: string } } } | null>(null), [confirmed, setConfirmed] = useState(false)
  useEffect(() => { setPresentation(draft.presentation); setPreview(null); setConfirmed(false) }, [draft.id, draft.presentation])
  useEffect(() => {
    if (draft.delivery?.state !== 'Waiting') return
    const timer = setInterval(() => { void api.query<HotfixDraft>('work.hotfix.get', { id: draft.id }).then(changed).catch(() => {}) }, 15000)
    return () => clearInterval(timer)
  }, [draft.delivery?.state, draft.id, changed])
  const modified = JSON.stringify(presentation) !== JSON.stringify(draft.presentation)
  useEffect(() => { dirty(modified); return () => dirty(false) }, [modified, dirty])
  async function action(method: string) {
    setBusy(true); activity(true); setError('')
    try {
      if (modified) changed(await api.run<HotfixDraft>('work.hotfix.update', { id: draft.id, revision: draft.revision, presentation }))
      if (method === 'hotfix.preview') { setPreview(await api.run('work.hotfix.preview', { id: draft.id })); setConfirmed(false) }
      if (method === 'hotfix.send') { changed(await api.run<HotfixDraft>('work.hotfix.send', { id: draft.id, digest: preview?.digest, confirmedUnchecked: confirmed })); setPreview(null) }
    } catch (e) { if (!api.pendingOperation()) setError(e instanceof api.AgentError ? e.code : 'request_failed') }
    finally { setBusy(false); activity(false) }
  }
  let link: string | null = null
  if (draft.receipt && profile.issuer) { try { const u = new URL(draft.receipt.path, profile.issuer); if (u.origin === new URL(profile.issuer).origin && u.pathname === '/work') link = u.href } catch { /* No unverified receipt link. */ } }
  return <section className="technical-review hotfix-panel" aria-labelledby="hotfix-heading">
    <h2 id="hotfix-heading">{t('HOTFIX / unchecked')}</h2><p>{t('This report bypasses code review and the questionnaire. No model request is required.')}</p>
    {error && <p className="error-banner" role="alert">{t('Could not complete the report action. Retry after checking access and model availability.')} <code>{error}</code></p>}
    <fieldset className="report-fields" disabled={busy || draft.attempted}>
      <label htmlFor="hotfix-title">{t('Report title')}</label><input id="hotfix-title" maxLength={240} value={presentation.title} onChange={e => { setPresentation({ ...presentation, title: e.target.value }); setPreview(null) }} />
      <label htmlFor="hotfix-summary">{t('Implementation summary')}</label><textarea id="hotfix-summary" rows={4} maxLength={2000} value={presentation.summary} onChange={e => { setPresentation({ ...presentation, summary: e.target.value }); setPreview(null) }} />
    </fieldset>
    {draft.delivery && draft.delivery.state !== 'Sent' && <p role="status">{t(draft.delivery.error === 'work_report_reauthorization_required' ? 'Sign back in with the same Work account and grant report submission permission. The agent will retry delivery automatically.' : draft.delivery.error === 'work_report_access_denied' ? 'Work report access denied. Ask your organization lead to verify permissions.' : draft.delivery.state === 'Blocked' ? 'Report retained locally. Delivery stopped after permanent access revocation.' : 'Report saved on this device. Delivery retries while the agent is running.')} {t('Sending confirmed on this device')}: {draft.delivery.confirmedAt ? new Date(draft.delivery.confirmedAt).toLocaleString() : t('Not recorded')}</p>}
    {!draft.receipt && <div className="actions"><button disabled={busy || !presentation.title.trim() || !presentation.summary.trim()} onClick={() => void action('save')}>{t('Save HOTFIX draft')}</button><button disabled={busy || !presentation.title.trim() || !presentation.summary.trim()} onClick={() => void action('hotfix.preview')}>{t('Preview unchecked report')}</button></div>}
    {preview && <section className="report-preview"><h3>{t('Work preview')}</h3><h4>{preview.payload.presentation.title}</h4><p className="report-prose">{preview.payload.presentation.summary}</p>{preview.payload.externalContext && <><ExternalContextView snapshot={preview.payload.externalContext} t={t} /><p role="status">{t(preview.contextFreshness?.changed ? 'GitLab requirements changed after this review. Sending uses the approved older snapshot.' : 'This report uses the approved snapshot even if GitLab content changes before delivery.')}</p></>}<WorkReportAttributes payload={preview.payload} server={profile.issuer} repository={draft.binding?.repository} t={t} /><p>{t('The summary and unchecked HOTFIX marker remain available.')}</p><ContextHelp label={t('About the confirmation timestamp')}>{t('Sending confirmation time is recorded on this device when sending is confirmed.')}</ContextHelp><label className="check-label"><input type="checkbox" checked={confirmed} onChange={e => setConfirmed(e.target.checked)} />{t('Send this report without code review or questionnaire results.')}</label><button className="primary" disabled={busy || !confirmed} onClick={() => void action('hotfix.send')}>{t('Send unchecked HOTFIX')}</button><button disabled={busy} onClick={() => { setPreview(null); setConfirmed(false) }}>{t('Cancel')}</button></section>}
    {link && <a href={link} target="_blank" rel="noreferrer">{t('Open Work card')}</a>}
  </section>
}
