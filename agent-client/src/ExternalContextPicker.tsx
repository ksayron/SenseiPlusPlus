import { useEffect, useState } from 'react'
import * as api from './api'
import type { ExternalContextSnapshot, ExternalContextSource, ExternalContextProvider, WorkTarget } from './api'
import en from './i18n/en.json'

type Issue = {iid:number; title:string; locator:string; instanceId:string}
type T = (key: keyof typeof en) => string
const kinds: Record<string, keyof typeof en> = { issue: 'Issue', merge_request: 'Merge request', discussion: 'Discussion', wiki: 'Wiki page', document: 'Repository document' }
export function ExternalContextPicker({ root, target, approved, onChange, activity, t }: {
  root: string; target: WorkTarget; approved: ExternalContextSnapshot | null; onChange: (value: ExternalContextSnapshot | null) => void;
  activity: (value: boolean) => void; t: T
}) {
  const [providers, setProviders] = useState<ExternalContextProvider[] | null>(null)
  const [saved, setSaved] = useState<{ id: string; approvedAt: string; titles: string[] }[]>([]), [savedId, setSavedId] = useState('')
  const [instance, setInstance] = useState(''), [locator, setLocator] = useState('')
  const [sources, setSources] = useState<ExternalContextSource[]>([])
  const [selected, setSelected] = useState<Record<string, { start: number; length: number }>>({})
  const [highlight, setHighlight] = useState<Record<string, { start: number; length: number }>>({})
  const [busy, setBusy] = useState(false), [error, setError] = useState(''), [reload, setReload] = useState(0), [loading, setLoading] = useState(true)
  const selection = { projectId: target.repository.projectId, repositoryId: target.repository.repositoryId, recipientRevision: target.model.recipientRevision }
  useEffect(() => {
    let alive = true
    api.query<ExternalContextProvider[]>('work.context.providers', { root, selection: { projectId: target.repository.projectId, repositoryId: target.repository.repositoryId, recipientRevision: target.model.recipientRevision } })
      .then(value => { if (alive) { setProviders(value); setInstance(value[0]?.instanceId ?? ''); setLoading(false) } })
      .catch(() => { if (alive) { setError('Could not load task context. Check GitLab connection and source access, then retry.'); setLoading(false) } })
    api.query<{ id: string; approvedAt: string; titles: string[] }[]>('work.context.saved', { root, selection: { projectId: target.repository.projectId, repositoryId: target.repository.repositoryId, recipientRevision: target.model.recipientRevision } }).then(value => { if (alive) setSaved(value) }).catch(() => { /* Loading new sources remains available. */ })
    return () => { alive = false }
  }, [root, target.repository.projectId, target.repository.repositoryId, target.model.recipientRevision, reload])
  const [mine, setMine] = useState(true), [page, setPage] = useState(1), [issues, setIssues] = useState<Issue[] | null>(null)
  const [issueError,setIssueError] = useState(''), [issueRetry,setIssueRetry] = useState(0)
  function diagnostic(e: unknown) {
    const code = e instanceof api.AgentError ? e.code : ''
    if (code === 'external_context_connectionrequired') return 'Renew your GitLab connection in Work → Integrations → GitLab.'
    if (code === 'external_context_denied') return 'GitLab denied access to this source.'
    if (code === 'external_context_unavailable') return 'GitLab is unavailable. Retry or continue without task context.'
    if (['external_context_invalid_locator','invalid_external_context_url','unsupported_external_context_url','external_context_instance_mismatch'].includes(code)) return 'Use a supported GitLab URL from the selected server.'
    return 'Could not load task context. Check GitLab connection and source access, then retry.'
  }
  useEffect(()=>{
    let alive=true;setIssues(null);setIssueError('')
    api.query<Issue[]>('work.context.issues',{root,selection,mine,page}).then(rows=>{
      if(!alive)return
      if(!Array.isArray(rows))throw new Error('Invalid issue list')
      setIssues(rows)
    }).catch(e=>{if(alive)setIssueError(diagnostic(e))})
    return ()=>{alive=false}
  },[root,target.repository.projectId,target.repository.repositoryId,target.model.recipientRevision,mine,page,issueRetry])
  const key = (source: ExternalContextSource) => JSON.stringify(source.reference)
  const selectionTooLarge = Object.keys(selected).length > 20 || Object.values(selected).reduce((total, range) => total + range.length, 0) > 120000
  async function load(issue?: Issue) {
    setBusy(true); activity(true); setError('')
    try {
      const provider = providers?.find(x => x.instanceId === (issue?.instanceId ?? instance))
      if (!provider) return
      const result = await api.run<ExternalContextSource[]>('work.context.resolve', { root, selection, provider: provider.provider, resolve: { instanceId: provider.instanceId, locator: issue?.locator ?? locator } })
      setSources(previous => [...previous.filter(x => !result.some(y => key(y) === key(x))), ...result])
      setSelected(previous => { const next = { ...previous }; result.forEach(source => { delete next[key(source)] }); return next })
      onChange(null)
    } catch (e) { setError(diagnostic(e)) }
    finally { setBusy(false); activity(false) }
  }
  async function reuse() {
    setBusy(true); activity(true); setError('')
    try { onChange(await api.run<ExternalContextSnapshot>('work.context.reuse', { root, selection, contextId: savedId })) }
    catch { setError('Could not load task context. Check GitLab connection and source access, then retry.') }
    finally { setBusy(false); activity(false) }
  }
  async function approve() {
    setBusy(true); activity(true); setError('')
    try {
      const value = await api.run<ExternalContextSnapshot>('work.context.capture', { root, selection, capture: { sources: sources.filter(x => selected[key(x)]).map(source => ({ reference: source.reference, expectedHash: source.hash, ...selected[key(source)] })) } })
      onChange(value)
    } catch (e) {
      setError(e instanceof api.AgentError && e.code === 'external_context_contains_credentials' ? 'Source contains recognized credentials. Select another excerpt.' : e instanceof api.AgentError && e.code === 'external_context_changed_during_capture' ? 'Source changed during approval. Load it again and review the new text.' : 'Could not load task context. Check GitLab connection and source access, then retry.')
    } finally { setBusy(false); activity(false) }
  }
  return <div id="agent-context" tabIndex={-1} className="external-context">
    <h3>{t('Task context (optional)')}</h3>
    {approved ? <>
      <p role="status" className="context-approved">{t('Approved snapshot')} · {approved.sources.length} · {new Date(approved.approvedAt).toLocaleString()}</p>
      <ul>{approved.sources.map(source => <li key={key(source)}><a href={source.url} target="_blank" rel="noreferrer">{source.title}</a></li>)}</ul>
      <p>{t('Selected task context is sent with the staged code to the company model. The final Work report retains the approved snapshot.')}</p>
      <div className="context-actions"><button disabled={busy} onClick={() => onChange(null)}>{t('Clear task context')}</button></div>
    </> : <>
      <p>{t('Select source text before sending it to the company model. GitLab task status is unchanged.')}</p>
      {!!saved.length && <div className="saved-context"><label>{t('Saved task snapshots')}<select value={savedId} disabled={busy} onChange={e => setSavedId(e.target.value)}><option value="">{t('Select a saved snapshot')}</option>{saved.map(x => <option key={x.id} value={x.id}>{x.titles[0]} · {new Date(x.approvedAt).toLocaleString()}</option>)}</select></label><button disabled={busy || !savedId} onClick={() => void reuse()}>{t('Reuse this snapshot')}</button></div>}
      {error && <p role="alert">{t(error as keyof typeof en)}</p>}
      {loading ? <p role="status">{t('Loading task context…')}</p> : !providers ? <button disabled={busy} onClick={() => { setError(''); setLoading(true); setReload(x => x + 1) }}>{t('Reload GitLab instances')}</button> : !providers.length ? <p>{t('No GitLab instances configured. Open company GitLab settings to add one.')}</p> : <>
        <section className="issue-picker" aria-label={t('Open repository issues')}>
          <div className="issue-header">
            <h4>{t('Open repository issues')}</h4>
            <label>{t('Show issues')}
              <select value={mine ? 'mine' : 'all'} disabled={busy} onChange={e => { setPage(1); setMine(e.target.value === 'mine') }}>
                <option value="mine">{t('Assigned to me')}</option>
                <option value="all">{t('All open issues')}</option>
              </select>
            </label>
          </div>
          {issueError ? <>
            <p role="alert">{t(issueError as keyof typeof en)}</p>
            <div className="context-actions"><button disabled={busy} onClick={() => setIssueRetry(x => x + 1)}>{t('Retry issue list')}</button></div>
          </> : issues === null ? <p role="status">{t('Loading issues…')}</p> : issues.length ?
            <ul className="issue-list">{issues.map(i => <li key={i.iid}>
              <button disabled={busy} onClick={() => void load(i)}><span>#{i.iid}</span> <span>{i.title}</span></button>
            </li>)}</ul> : <>
              <p>{t(mine ? 'No open issues assigned to you in this repository.' : 'No more open issues in this repository.')}</p>
              {mine && <div className="context-actions"><button disabled={busy} onClick={() => { setPage(1); setMine(false) }}>{t('Show all open issues')}</button></div>}
            </>}
          {(page > 1 || (issues?.length === 25 && page < 1000)) && <div className="context-actions">
            {page > 1 && <button disabled={busy} onClick={() => setPage(p => p - 1)}>{t('Previous issue page')}</button>}
            {issues?.length === 25 && page < 1000 && <button disabled={busy} onClick={() => setPage(p => p + 1)}>{t('Next issue page')}</button>}
          </div>}
        </section>
        <details className="context-url"><summary>{t('Use a GitLab URL instead')}</summary>
        <label>{t('GitLab server')}<select value={instance} disabled={busy} onChange={e => setInstance(e.target.value)}>{providers.map(p => <option key={p.instanceId} value={p.instanceId}>{p.instance}</option>)}</select></label>
        <form onSubmit={e => { e.preventDefault(); void load() }}><label>{t('Source URL')}<input type="url" required value={locator} maxLength={2000} disabled={busy} onChange={e => setLocator(e.target.value)} /></label><button type="submit" disabled={busy || !instance || !locator.trim()}>{t('Load source')}</button></form></details>
        {busy && <p role="status">{t('Loading task context…')}</p>}
        {!!sources.length && <>
          <p>{t('Select sources or highlight an excerpt. Unselected sources are excluded.')}</p>
          {sources.map(source => { const id = key(source), range = selected[id]; return <details className="external-context-source" key={id}>
            <summary>{source.title} · {t(kinds[source.reference.kind] ?? 'Source')}</summary>
            <label className="external-context-select"><input type="checkbox" checked={!!range} disabled={busy} onChange={e => { setSelected(previous => { const next = { ...previous }; if (e.target.checked) next[id] = { start: 0, length: source.text.length }; else delete next[id]; return next }); onChange(null) }} />{t('Include source')}</label>
            <a href={source.url} target="_blank" rel="noreferrer">{source.url}</a>
            <p>{source.author || t('Author unavailable')} · {t('Source version')}: {source.revision}</p>
            {!!source.limitations.length && <p>{t('Source coverage is limited. Only selected text is included.')}</p>}
            <textarea aria-label={t('Source text')} readOnly value={source.text} rows={8} onSelect={e => { const el = e.currentTarget; setHighlight(previous => ({ ...previous, [id]: { start: el.selectionStart, length: el.selectionEnd - el.selectionStart } })) }} />
            <div className="context-actions">
              <button disabled={busy || !highlight[id]?.length} onClick={() => { setSelected(previous => ({ ...previous, [id]: highlight[id] })); onChange(null) }}>{t('Use highlighted excerpt')}</button>
              {range && <span role="status">{t('Selected characters')}: {range.length} / {source.text.length}</span>}
            </div>
          </details> })}
          {selectionTooLarge && <p role="alert">{t('Select at most 20 sources and 120,000 characters. Use shorter excerpts to reduce the selection.')}</p>}
          <div className="context-actions approval-actions">
            <button className="primary" disabled={busy || selectionTooLarge || !Object.keys(selected).length} onClick={() => void approve()}>{t('Approve selected context')}</button>
          </div>
        </>}
      </>}
    </>}
    {!approved && <p className="context-scope">{t('Without task context, the review cannot assess requirements that were not provided.')}</p>}
  </div>
}

export function ExternalContextView({ snapshot, t }: { snapshot: ExternalContextSnapshot; t: T }) {
  return <section className="external-context"><h3>{t('Approved task context')}</h3><p>{t('The Work report retains this exact text for its lifetime. Recipients also need current GitLab source access.')}</p>
    {snapshot.sources.map((source, i) => <details key={i}><summary>{source.title}</summary><a href={source.url} target="_blank" rel="noreferrer">{source.url}</a><p>{source.author || t('Author unavailable')} · {source.revision}</p><pre>{source.text}</pre>{!!source.limitations.length && <p>{t('Source coverage is limited. Only selected text is included.')}</p>}</details>)}
  </section>
}
