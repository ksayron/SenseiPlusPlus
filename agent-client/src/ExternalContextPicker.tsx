import { Dialog } from '@base-ui/react/dialog'
import { Loading } from './Loading'
import { useNotify } from './useNotify'
import { ContextHelp } from './ContextHelp'
import { Check, Plus, X } from 'lucide-react'
import type { TaskSelection } from './taskSelection'
import { useEffect, useState } from 'react'
import * as api from './api'
import type { ExternalContextSnapshot, ExternalContextSource, ExternalContextProvider, WorkTarget } from './api'
import en from './i18n/en.json'

type Issue = {iid:number; title:string; locator:string; instanceId:string}
type T = (key: keyof typeof en) => string
export function ExternalContextPicker({ root, target, task, onChange, activity, blocked, t }: {
  root: string; target: WorkTarget; task: TaskSelection; blocked: boolean; onChange: (value: TaskSelection) => void;
  activity: (value: boolean) => void; t: T
}) {
  const notify = useNotify()
  const [providers, setProviders] = useState<ExternalContextProvider[] | null>(null)
  const [instance, setInstance] = useState(''), [locator, setLocator] = useState('')
  const { sources } = task
  const [urlOpen, setUrlOpen] = useState(false)
  const [urlError, setUrlError] = useState('')
  const busy = blocked
  const [error, setError] = useState(''), [reload, setReload] = useState(0), [loading, setLoading] = useState(true)
  const selection = { projectId: target.repository.projectId, repositoryId: target.repository.repositoryId, recipientRevision: target.model.recipientRevision }
  useEffect(() => {
    let alive = true
    api.query<ExternalContextProvider[]>('work.context.providers', { root, selection: { projectId: target.repository.projectId, repositoryId: target.repository.repositoryId, recipientRevision: target.model.recipientRevision } })
      .then(value => { if (alive) { setProviders(value); setInstance(value[0]?.instanceId ?? ''); setLoading(false) } })
      .catch(() => { if (alive) { setError('Could not load task context. Check GitLab connection and source access, then retry.'); setLoading(false) } })
    return () => { alive = false }
  }, [root, target.repository.projectId, target.repository.repositoryId, target.model.recipientRevision, reload])
  const [mine, setMine] = useState(true), [page, setPage] = useState(1), [issues, setIssues] = useState<Issue[] | null>(null)
  const [issueError,setIssueError] = useState(''), [issueRetry,setIssueRetry] = useState(0)
  function diagnostic(e: unknown): keyof typeof en {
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
  const selectedIssue = (issue: Issue) => sources.find(s =>
    s.reference.instanceId === issue.instanceId && s.reference.kind === 'issue' &&
    s.url.replace('/-/work_items/', '/-/issues/') === issue.locator.replace('/-/work_items/', '/-/issues/'))
  function remove(source: ExternalContextSource) {
    onChange({ note: '', sources: sources.filter(s => key(s) !== key(source)) })
  }
  async function load(issue?: Issue) {
    activity(true); setError(''); setUrlError('')
    try {
      const provider = providers?.find(x => x.instanceId === (issue?.instanceId ?? instance))
      if (!provider) throw new api.AgentError('external_context_instance_mismatch')
      const result = await api.run<ExternalContextSource[]>('work.context.resolve', { root, selection, provider: provider.provider, resolve: { instanceId: provider.instanceId, locator: issue?.locator ?? locator } })
      // GitLab may return linked discussion sources. Never silently add them.
      const matches = issue ? result.filter(s => s.reference.kind === 'issue' && s.reference.instanceId === issue.instanceId &&
        (s.url === issue.locator || s.reference.resourceId === String(issue.iid))) : result.filter(s => s.reference.kind === 'issue')
      if (matches.length !== 1) throw new api.AgentError('external_context_invalid_locator')
      const source = matches[0]
      onChange({ note: '', sources: [...sources.filter(s => key(s) !== key(source)), source] })
      if (!issue) { setLocator(''); setUrlOpen(false) }
    } catch (e) {
      const message = diagnostic(e)
      if (issue) setError(message)
      else setUrlError(message)
      notify('error', t(message))
    }
    finally { activity(false) }
  }
  return <div id="agent-context" tabIndex={-1} className="external-context">
    <div className="task-heading"><h3>{t('Task context (optional)')}</h3><ContextHelp label={t('About task access')}>{t('The Work report retains this exact text for its lifetime. Recipients also need current GitLab source access.')}</ContextHelp></div>
      {error && <p>{t(error as keyof typeof en)}</p>}
      {loading ? <Loading label={t('Loading task context…')} /> : !providers ? <button disabled={busy} onClick={() => { setError(''); setLoading(true); setReload(x => x + 1) }}>{t('Reload GitLab instances')}</button> : !providers.length ? <p>{t('No GitLab instances configured. Open company GitLab settings to add one.')}</p> : <>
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
          </> : issues === null ? <Loading label={t('Loading issues…')} /> : issues.length ?
            <ul className="issue-list">{issues.map(i => <li key={i.iid}>
              <button disabled={busy} aria-pressed={!!selectedIssue(i)} onClick={() => {
                const existing = selectedIssue(i)
                if (existing) remove(existing)
                else void load(i)
              }}><span>#{i.iid}</span> <span>{i.title}</span>{selectedIssue(i) ? <Check size={16} aria-hidden /> : <Plus size={16} aria-hidden />}</button>
            </li>)}</ul> : <>
              <p>{t(mine ? 'No open issues assigned to you in this repository.' : 'No more open issues in this repository.')}</p>
              {mine && <div className="context-actions"><button disabled={busy} onClick={() => { setPage(1); setMine(false) }}>{t('Show all open issues')}</button></div>}
            </>}
          {(page > 1 || (issues?.length === 25 && page < 1000)) && <div className="context-actions">
            {page > 1 && <button disabled={busy} onClick={() => setPage(p => p - 1)}>{t('Previous issue page')}</button>}
            {issues?.length === 25 && page < 1000 && <button disabled={busy} onClick={() => setPage(p => p + 1)}>{t('Next issue page')}</button>}
          </div>}
        </section>
        <Dialog.Root open={urlOpen} onOpenChange={(open, details) => {
          if (busy) { details.cancel(); return }
          setUrlError(''); setUrlOpen(open)
        }}>
          <Dialog.Trigger type="button" disabled={busy}>{t('Use a GitLab URL instead')}</Dialog.Trigger>
          <Dialog.Portal>
            <Dialog.Backdrop className="agent-confirm-backdrop" />
            <Dialog.Popup className="agent-confirm gitlab-url-dialog">
              <Dialog.Title>{t('Use a GitLab URL instead')}</Dialog.Title>
              <form onSubmit={e => { e.preventDefault(); if (!busy) void load() }}>
                {providers.length > 1 && <label>{t('GitLab server')}<select value={instance} disabled={busy} onChange={e => setInstance(e.target.value)}>{providers.map(p => <option key={p.instanceId} value={p.instanceId}>{p.instance}</option>)}</select></label>}
                <label>{t('Source URL')}<input type="url" required value={locator} maxLength={2000} disabled={busy} onChange={e => { setLocator(e.target.value); setUrlError('') }} /></label>
                {urlError && <p>{t(urlError as keyof typeof en)}</p>}
                {busy && <Loading label={t('Loading task context…')} />}
                <div className="agent-confirm-actions"><Dialog.Close type="button" disabled={busy}>{t('Cancel')}</Dialog.Close>
                  <button className="primary" type="submit" disabled={busy || !instance || !locator.trim()}>{t('Load source')}</button>
                </div>
              </form>
            </Dialog.Popup>
          </Dialog.Portal>
        </Dialog.Root>
      </>}
      {!!sources.length && <div className="selected-sources">
        <strong role="status">{t('Selected sources')}: {sources.length}</strong>
        {sources.map(source => <div className="selected-source" key={key(source)}>
          <div className="external-context-source">
            <a href={source.url} target="_blank" rel="noreferrer">{source.title}</a>
            {!!source.limitations.length && <ContextHelp label={t('About task access')}>{t('Source coverage is limited. Only selected text is included.')}</ContextHelp>}
          </div>
          <button type="button" disabled={busy} aria-label={t('Remove source') + ': ' + source.title} onClick={() => remove(source)}><X size={16} /></button>
        </div>)}
      </div>}

  </div>
}

export function ExternalContextView({ snapshot, t }: { snapshot: ExternalContextSnapshot; t: T }) {
  return <section className="external-context"><div className="task-heading"><h3>{t('Approved task context')}</h3><ContextHelp label={t('About task access')}>{t('The Work report retains this exact text for its lifetime. Recipients also need current GitLab source access.')}</ContextHelp></div>
    {snapshot.sources.map((source, i) => <details key={i}><summary>{source.title}</summary><a href={source.url} target="_blank" rel="noreferrer">{source.url}</a><p>{source.author || t('Author unavailable')} · {source.revision}</p><pre>{source.text}</pre>{!!source.limitations.length && <p>{t('Source coverage is limited. Only selected text is included.')}</p>}</details>)}
  </section>
}
