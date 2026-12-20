import { LoadingState, Spinner } from '../components/ui/loading'
import { feedback, feedbackError } from '../work/ConsoleFeedbackV2'
import { ContextHelp } from '../components/ContextHelp'
import { useCallback, useState, type FormEvent } from 'react'
import { ApiError, request } from '../api'
import { all } from '../learning/api'
import { dateTime, t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { CompanyNotice } from './CompanyControls'
import { companySend } from './company-api'
import { useLiveProject } from './useLiveProject'

const exceptions = ['Teams', 'Slack', 'Zoom', 'https://teams.microsoft.com', 'https://teams.cloud.microsoft', 'https://app.slack.com', 'https://meet.google.com']
type Settings = { verification?: { exceptions: string[]; version: number }; instruction: string; guidelines: string; useCodeStyleFile: boolean; allowRepositoryContext: boolean; wikiLinks: { title: string; url: string }[] }
type Rules = { schemaVersion: number; organizationId: string; projectId: string; revision: number; settings: Settings; createdBy: string | null; createdAt: string | null }
type Resource = { rules: Rules; versionToken: string }
const revisionLabel = (rules: Rules) => t('Rules revision {revision}').replace('{revision}', String(rules.revision))

export function ProjectReviewRules({ base, manage, disabled, onSaved }: { base: string; manage: boolean; disabled: boolean; onSaved: () => void }) {
  useLocale()
  const load = useCallback(async () => {
    const current = await request<Resource>(`${base}/review-rules`, undefined, true)
    if (!current.rules?.settings || !Array.isArray(current.rules.settings.wikiLinks)) throw new Error('Invalid rules response.')
    const history = manage ? await all<Rules>(`${base.slice(8)}/review-rules/history`) : []
    return { current, history }
  }, [base, manage])
  const state = useLiveProject(load, `${base}:${manage}`)
  return <section className="review-rules" aria-label={t('Project review rules')}>
    <h3>{t('Project review rules')}</h3>
    {!state.data ? <>
      <CompanyNotice error={state.error ? 'Could not load review rules. Refresh to try again.' : undefined} />
      {state.checking ? <LoadingState label={t('Loading review rules…')} layout="form" /> : <Button variant="secondary" onClick={state.reload}>{t('Refresh rules')}</Button>}
    </> : <>
      {manage ? <RulesEditor key={base} resource={state.data.current} disabled={disabled || state.checking} saved={() => { state.reload(); onSaved() }} refresh={state.reload} />
        : <RulesDetails rules={state.data.current.rules} />}
      {manage && state.data.history.length > 0 && <details className="rules-history"><summary>{t('Rules version history')}</summary>
        {[...state.data.history].reverse().map(rules => <details key={rules.revision}><summary>{revisionLabel(rules)}{rules.createdAt && ` · ${dateTime(rules.createdAt)}`}</summary><RulesDetails rules={rules} /></details>)}
      </details>}
    </>}
  </section>
}

function RulesDetails({ rules }: { rules: Rules }) {
  const settings = rules.settings
  return <div className="rules-details">
    <p>{revisionLabel(rules)}</p>
    <dl><dt>{t('Review instruction')}</dt><dd>{settings.instruction || t('Not configured')}</dd>
      <dt>{t('Additional review guidelines')}</dt><dd>{settings.guidelines || t('Not configured')}</dd>
      <dt>{t('Repository rule file')}</dt><dd>{settings.useCodeStyleFile ? 'CODESTYLE.md' : t('Not enabled')}</dd>
      <dt>{t('Additional repository reading')}</dt><dd>{settings.allowRepositoryContext ? t('Allowed') : t('Denied')}</dd></dl>
    {settings.verification && <p>{t('Verified reviews')} · {t('Allowed apps and sites')} — {settings.verification.exceptions.join(', ') || t('None approved')}</p>}
    {settings.wikiLinks.length > 0 && <><div className="context-help-heading"><h4>{t('Wiki references')}</h4><ContextHelp subject={t('Wiki references')}>{t('Links are saved as references. Article contents are not loaded in this version.')}</ContextHelp></div><ul>{settings.wikiLinks.map(link => <li key={link.url}>{link.title} — {link.url}</li>)}</ul></>}
  </div>
}

function RulesEditor({ resource, disabled, saved, refresh }: { resource: Resource; disabled: boolean; saved: () => void; refresh: () => void }) {
  const [baseline, setBaseline] = useState(resource), [draft, setDraft] = useState(resource.rules.settings)
  const [saving, setSaving] = useState(false), [error, setError] = useState('')
  // A successful save can arrive before its subsequent GET; that older GET is not a conflict.
  const stale = resource.versionToken !== baseline.versionToken && resource.rules.revision >= baseline.rules.revision
  const busy = disabled || saving
  async function save(event: FormEvent) {
    event.preventDefault()
    if (busy || stale) return
    setSaving(true); setError('')
    try {
      const value = await companySend<Resource>(`/api/v1/organizations/${resource.rules.organizationId}/projects/${resource.rules.projectId}/review-rules`, draft, baseline.versionToken, 'PUT')
      setBaseline(value); setDraft(value.rules.settings); feedback(t('Review rules saved on the server.')); saved()
    } catch (failure) {
      const detail = failure instanceof ApiError && [412, 428].includes(failure.status)
        ? 'Rules or project access changed. The draft is retained. Compare the current rules before reloading.'
        : failure instanceof ApiError && failure.status === 400 ? 'Review rules were rejected. Check text limits and use distinct HTTPS wiki URLs without credentials.'
          : 'Could not confirm the rules save. The draft is retained. Refresh and compare the current rules before trying again.'
      setError(detail); feedbackError(t(detail))
      refresh()
    } finally { setSaving(false) }
  }
  function download() {
    const url = URL.createObjectURL(new Blob([JSON.stringify(resource.rules, null, 2)], { type: 'application/json' }))
    const anchor = document.createElement('a'); anchor.href = url; anchor.download = `project-review-rules-${resource.rules.revision}.json`; anchor.click()
    window.setTimeout(() => URL.revokeObjectURL(url), 1000)
  }
  return <>
    <p>{revisionLabel(resource.rules)}</p>
    
    <CompanyNotice error={error} />
    {stale && <div className="rules-conflict" role="status"><p>{t('Current project data differs from this draft. Reloading discards unsaved rule changes.')}</p>
      <details><summary>{t('Compare current rules')}</summary><RulesDetails rules={resource.rules} /></details>
      <Button variant="secondary" disabled={busy} onClick={() => { setBaseline(resource); setDraft(resource.rules.settings); setError('') }}>{t('Discard draft and load current rules')}</Button>
    </div>}
    <form className="company-form rules-form" onSubmit={event => void save(event)}><fieldset disabled={busy || stale}>
      <label className="field"><span>{t('Review instruction')}</span><textarea rows={5} maxLength={16000} value={draft.instruction} onChange={event => setDraft({ ...draft, instruction: event.target.value })} /></label>
      <label className="field"><span>{t('Additional review guidelines')}</span><textarea rows={5} maxLength={32000} value={draft.guidelines} onChange={event => setDraft({ ...draft, guidelines: event.target.value })} /></label>
      <label className="rules-check"><input type="checkbox" checked={draft.useCodeStyleFile} onChange={event => setDraft({ ...draft, useCodeStyleFile: event.target.checked })} /><span>{t('Use root CODESTYLE.md from HEAD')}</span></label><ContextHelp subject={t('Repository rule file')}>{t('Web settings take priority over CODESTYLE.md. Repository rules use the HEAD commit captured when a pass starts.')}</ContextHelp>
      <label className="rules-check"><input type="checkbox" checked={draft.allowRepositoryContext} onChange={event => setDraft({ ...draft, allowRepositoryContext: event.target.checked })} /><span>{t('Allow additional repository reading')}</span></label>
      <p>{t('When reading is denied, the agent requests context from the developer. Exclusions and sending restrictions still apply to provided context.')}</p>
      <label className="rules-check"><input type="checkbox" checked={!!draft.verification} onChange={e => setDraft({ ...draft, verification: e.target.checked ? { version: 1, exceptions: [] } : undefined })} /><span>{t('Verified reviews')}</span></label>
      {draft.verification && <>
        <p>{t('Requires Windows and the Sensei++ Verified Reviews extension for Chrome. During the pilot, flags can trigger follow-ups. Scores stay unchanged.')}</p>
        <h4>{t('Allowed apps and sites')}</h4>
        {exceptions.map(tool => <label key={tool} className="rules-check"><input type="checkbox" checked={draft.verification!.exceptions.includes(tool)} onChange={event => {
          const list = draft.verification!.exceptions
          setDraft({ ...draft, verification: { version: 1, exceptions: event.target.checked ? [...list, tool] : list.filter(x => x !== tool) } })
        }} /><span>{tool}</span></label>)}
      </>}
      <h4>{t('Wiki references')}</h4>
      {draft.wikiLinks.map((link, index) => <div className="rules-wiki" key={index}>
        <label className="field"><span>{t('Reference title')}</span><input value={link.title} required maxLength={200} onChange={event => setDraft({ ...draft, wikiLinks: draft.wikiLinks.map((item, i) => i === index ? { ...item, title: event.target.value } : item) })} /></label>
        <label className="field"><span>{t('Article HTTPS URL')}</span><input type="url" value={link.url} required maxLength={2048} onChange={event => setDraft({ ...draft, wikiLinks: draft.wikiLinks.map((item, i) => i === index ? { ...item, url: event.target.value } : item) })} /></label>
        <Button type="button" variant="ghost" aria-label={t('Remove reference {number}').replace('{number}', String(index + 1))} onClick={() => setDraft({ ...draft, wikiLinks: draft.wikiLinks.filter((_, i) => i !== index) })}>{t('Remove reference')}</Button>
      </div>)}
      <Button type="button" variant="secondary" disabled={draft.wikiLinks.length >= 20} onClick={() => setDraft({ ...draft, wikiLinks: [...draft.wikiLinks, { title: '', url: '' }] })}>{t('Add wiki reference')}</Button>
      <Button type="submit">{saving && <Spinner data-icon="inline-start" />}{t('Save review rules')}</Button>
    </fieldset></form>
    <Button variant="secondary" disabled={busy} onClick={download}>{t('Download rules for local demo')}</Button>
    <p>{t('The local demo reads this rules file and saves a local snapshot. It does not run a model review or send code.')}</p>
  </>
}
