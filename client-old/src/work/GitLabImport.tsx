import { useEffect, useMemo, useRef, useState } from 'react'
import { useLocation, useSearchParams } from 'react-router-dom'
import { ApiError, request } from '../api'
import { Button } from '../components/ui/button'
import { t } from '../i18n'
import { useLoad } from '../learning/useLoad'
import { companySend, type Project } from './company-api'

type Repository = { id: number; name: string; group: string; path: string }
type GroupMapping = { groupPath: string; projectId: string }
type Catalog = { repositories: Repository[]; truncated: boolean; groupMappings?: GroupMapping[] }
type Result = { registered: number; linked: number; mappedGroups?: number }
const defaultInstance = '00000000-0000-0000-0000-000000000000'
const errors: Record<string, string> = {
  gitlab_configuration_required: 'Connect your GitLab account for this company before importing.',
  gitlab_connection_required: 'Connect your GitLab account for this company before importing.',
  gitlab_reconnect_required: 'Connect your GitLab account for this company before importing.',
  gitlab_import_selection_changed: 'GitLab repository availability changed. Run discovery again.',
  gitlab_import_repository_conflict: 'A registered repository conflicts with the selected GitLab project. No changes were made.',
}

export function GitLabImport({ company, projects, onImported }: { company: string; projects: Project[]; onImported: () => void }) {
  const [params] = useSearchParams()
  const initial = params.get('gitlabImport')
  const instance = params.get('gitlabInstance') ?? initial ?? defaultInstance
  const base = '/api/v1/organizations/' + company + '/gitlab'
  const { hash } = useLocation()
  const heading = useRef<HTMLHeadingElement>(null)
  useEffect(() => {
    if (hash === '#gitlab-import-heading') heading.current?.scrollIntoView?.()
  }, [hash, instance, initial])
  return <section className="company-section gitlab-import" aria-labelledby="gitlab-import-heading">
    <h3 ref={heading} id="gitlab-import-heading">{t('Import from GitLab')}</h3>
    <ImportPicker key={base + ':' + instance + ':' + (initial ?? '')} base={base} instance={instance} projects={projects} onImported={onImported} discoverOnOpen={instance === initial} />
  </section>
}

function ImportPicker({ base, instance, projects, onImported, discoverOnOpen }: {
  base: string; instance: string; projects: Project[]; onImported: () => void; discoverOnOpen: boolean
}) {
  const query = '?instance=' + encodeURIComponent(instance)
  const endpoint = base + '/repository-import' + query
  const [scan, setScan] = useState(discoverOnOpen ? 1 : 0)
  const discovery = useLoad(async () => {
    if (scan === 0) return { catalog: null }
    try { return { catalog: await request<Catalog>(endpoint, undefined, true) } }
    catch (e) { return { catalog: null, error: importError(e) } }
  }, endpoint + ':' + scan)
  const [destinations, setDestinations] = useState<Record<string, string>>({})
  const [excluded, setExcluded] = useState<Set<number>>(new Set())
  const [wholeGroups, setWholeGroups] = useState<Set<string>>(new Set())
  const [removeGroup, setRemoveGroup] = useState('')
  const [removed, setRemoved] = useState(false)
  const [result, setResult] = useState<Result | null>(null)
  const [error, setError] = useState('')
  const [importing, setImporting] = useState(false)
  const catalog = discovery.data?.catalog
  const groups = useMemo(() => {
    const grouped = new Map<string, Repository[]>()
    for (const repo of catalog?.repositories ?? []) {
      const entries = grouped.get(repo.group) ?? []
      entries.push(repo)
      grouped.set(repo.group, entries)
    }
    return grouped
  }, [catalog])
  const mappings = (catalog?.repositories ?? []).filter(repo => destinations[repo.group] && !excluded.has(repo.id))
    .map(repo => ({ repositoryId: repo.id, projectId: destinations[repo.group] }))

  const groupMappings = [...wholeGroups].filter(groupPath => !!destinations[groupPath])
    .map(groupPath => ({ groupPath, projectId: destinations[groupPath] }))
  const canSubmit = (mappings.length > 0 || groupMappings.length > 0) && mappings.length + groupMappings.length <= 100
  function scanAgain() {
    setScan(scan + 1); setDestinations({}); setExcluded(new Set()); setWholeGroups(new Set()); setRemoveGroup('')
  }

  async function save(removedGroupPath?: string) {
    setImporting(true); setError(''); setResult(null); setRemoved(false)
    try {
      const payload = removedGroupPath ? { removedGroupPaths: [removedGroupPath] } :
        { mappings, ...(groupMappings.length > 0 && { groupMappings }) }
      const saved = await companySend<Result>(endpoint, payload)
      if (removedGroupPath) {
        setRemoved(true)
        setRemoveGroup('')
        discovery.reload()
      } else {
        setResult(saved)
        if (groupMappings.length) discovery.reload()
      }
      onImported()
    }
    catch (e) { setError(importError(e)) }
    finally { setImporting(false) }
  }
  return <>
    <p>{t('Select which GitLab repositories to link to your existing Sensei projects. This does not grant repository access.')}</p>
    <Button variant="outline" disabled={importing || scan > 0 && !discovery.data}
      onClick={() => { scanAgain(); setError(''); setResult(null); setRemoved(false) }}>
      {t('Discover GitLab repositories')}
    </Button>
    {scan > 0 && !discovery.data && <p role="status">{t('Loading GitLab connection:')}</p>}
    {(error || discovery.data?.error) && <p role="alert">{t(error || discovery.data?.error)}</p>}
    {catalog && groups.size === 0 && <p>{t('No active GitLab group repositories found for this account.')}</p>}
    {catalog?.truncated && <p>{t('Showing the first 300 GitLab projects.')}</p>}
    {catalog?.groupMappings && catalog.groupMappings.length > 0 && <section>
      <h4>{t('Mapped GitLab groups')}</h4>
      <ul className="company-rows">{catalog.groupMappings.map(mapping => <li key={mapping.groupPath}>
        <strong>{mapping.groupPath}</strong><span>{projects.find(project => project.id === mapping.projectId)?.name}</span>
        {removeGroup === mapping.groupPath ? <>
          <p>{t('Remove this group from automatic discovery? Existing repository links are kept.')}</p>
          <Button variant="outline" disabled={importing} onClick={() => void save(mapping.groupPath)}>{t('Confirm removal')}</Button>
          <Button variant="ghost" disabled={importing} onClick={() => setRemoveGroup('')}>{t('Cancel')}</Button>
        </> : <Button variant="outline" disabled={importing} onClick={() => setRemoveGroup(mapping.groupPath)}>{t('Remove group mapping')}</Button>}
      </li>)}</ul>
    </section>}
    {groups.size > 0 && <form onSubmit={e => { e.preventDefault(); if (canSubmit) void save() }}>
      <fieldset disabled={importing}>
        {[...groups].map(([group, repos]) => {
          const whole = wholeGroups.has(group) && !!destinations[group]
          const hasExclusion = repos.some(repo => excluded.has(repo.id))
          return <fieldset key={group}>
          <legend>{group}</legend>
          <label className="field"><span>{t('Choose a Sensei project')}</span>
            <select value={destinations[group] ?? ''} onChange={e => {
              setDestinations({ ...destinations, [group]: e.target.value })
              const next = new Set(wholeGroups); next.delete(group); setWholeGroups(next)
            }}>
              <option value="">{t('Choose a Sensei project')}</option>
              {projects.map(project => <option key={project.id} value={project.id}>{project.name}</option>)}
            </select>
          </label>
          <label className="company-checkbox">
            <input type="checkbox" checked={whole} disabled={!destinations[group] || hasExclusion}
              onChange={e => { const next = new Set(wholeGroups); if (e.target.checked) next.add(group); else next.delete(group); setWholeGroups(next) }} />
            <span>{t('Map the whole GitLab group')}</span>
          </label>
          {whole && <p>{t('Members only see repositories GitLab already lets them access, including repositories added later.')}</p>}
          {destinations[group] && hasExclusion && <p>{t('Select every listed repository before mapping the whole group.')}</p>}
          <ul className="company-rows">{repos.map(repo => <li key={repo.id}><label>
            <input type="checkbox" disabled={!destinations[group] || whole} checked={!!destinations[group] && !excluded.has(repo.id)}
              onChange={e => { const next = new Set(excluded); if (e.target.checked) next.delete(repo.id); else next.add(repo.id); setExcluded(next) }} />
            {' '}{repo.name} ({repo.path})
          </label></li>)}</ul>
        </fieldset>
        })}
        {mappings.length + groupMappings.length > 100 && <p role="alert">{t('Select up to 100 repositories and groups in total.')}</p>}
        <Button type="submit" disabled={!canSubmit}>{t(groupMappings.length ? 'Save GitLab group mappings' : 'Import selected repositories')}</Button>
      </fieldset>
    </form>}
    {result && <p role="status">{t('Registered: {registered}. Linked: {linked}.', result)}{result.mappedGroups ? ' ' + t('GitLab groups mapped: {count}.', { count: result.mappedGroups }) : ''}</p>}
    {removed && <p role="status">{t('GitLab group mapping removed.')}</p>}
  </>
}
function importError(e: unknown) {
  return e instanceof ApiError && e.code && errors[e.code] || 'Could not load or import GitLab repositories. Try again.'
}
