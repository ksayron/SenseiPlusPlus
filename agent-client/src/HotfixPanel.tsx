import { useEffect, useState } from 'react'
import * as api from './api'
import type { HotfixDraft, Profile } from './api'
import en from './i18n/en.json'
import { WorkReportAttributes } from './WorkReportAttributes'

type T = (key: keyof typeof en) => string
export function HotfixPanel({ draft, profile, t, changed, activity, dirty }: { draft: HotfixDraft; profile: Profile; t: T; changed: (d: HotfixDraft) => void; activity: (b: boolean) => void; dirty: (b: boolean) => void }) {
  const [presentation, setPresentation] = useState(draft.presentation), [busy, setBusy] = useState(false), [error, setError] = useState('')
  const [preview, setPreview] = useState<{ digest: string; payload: { mode: string; fingerprint: string; organizationId?: string; projectId?: string; repositoryId?: string; checkRevision?: number; presentation: { title: string; summary: string } } } | null>(null), [confirmed, setConfirmed] = useState(false)
  useEffect(() => { setPresentation(draft.presentation); setPreview(null); setConfirmed(false) }, [draft.id, draft.presentation])
  const modified = JSON.stringify(presentation) !== JSON.stringify(draft.presentation)
  useEffect(() => { dirty(modified); return () => dirty(false) }, [modified, dirty])
  async function action(method: string) {
    setBusy(true); activity(true); setError('')
    try {
      if (modified) changed(await api.run<HotfixDraft>('work.hotfix.update', { id: draft.id, revision: draft.revision, presentation }))
      if (method === 'hotfix.preview') { setPreview(await api.run('work.hotfix.preview', { id: draft.id })); setConfirmed(false) }
      if (method === 'hotfix.send') { changed(await api.run<HotfixDraft>('work.hotfix.send', { id: draft.id, digest: preview?.digest, confirmedUnchecked: confirmed })); setPreview(null) }
    } catch (e) { setError(e instanceof api.AgentError ? e.code : 'request_failed') }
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
    {!draft.receipt && <div className="actions"><button disabled={busy || !presentation.title.trim() || !presentation.summary.trim()} onClick={() => void action('save')}>{t('Save HOTFIX draft')}</button><button disabled={busy || !presentation.title.trim() || !presentation.summary.trim()} onClick={() => void action('hotfix.preview')}>{t('Preview unchecked report')}</button></div>}
    {preview && <section className="report-preview"><h3>{t('Work preview')}</h3><h4>{preview.payload.presentation.title}</h4><p className="report-prose">{preview.payload.presentation.summary}</p><WorkReportAttributes payload={preview.payload} server={profile.issuer} repository={draft.binding?.repository} t={t} /><p>{t('The summary and unchecked HOTFIX marker remain available.')}</p><label className="check-label"><input type="checkbox" checked={confirmed} onChange={e => setConfirmed(e.target.checked)} />{t('Send this report without code review or questionnaire results.')}</label><button className="primary" disabled={busy || !confirmed} onClick={() => void action('hotfix.send')}>{t('Send unchecked HOTFIX')}</button><button disabled={busy} onClick={() => { setPreview(null); setConfirmed(false) }}>{t('Cancel')}</button></section>}
    {link && <a href={link} target="_blank" rel="noreferrer">{t('Open Work card')}</a>}
  </section>
}
