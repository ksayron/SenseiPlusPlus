import { useRef, useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { ArrowUpRight, ChevronDown, CircleAlert, CircleDot, FileText, RefreshCw, UserRound } from 'lucide-react'
import { useAccount } from '../auth/AccountContext'
import { ApiError, request } from '../api'
import { useLoad } from '../learning/useLoad'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { LoadingState } from '../components/ui/loading'
import { Select, SelectContent, SelectGroup, SelectItem, SelectTrigger, SelectValue } from '../components/ui/select'
import { dateTime, t, useLocale } from '../i18n'
import { enRu } from './ConsoleFeedbackV2'
import { useGitLabDirectory, type Issue, type Repository } from './useGitLabDirectory'
import './work-issues.css'

const repositoryKey = (repo: Repository) => repo.instanceId + ':' + repo.id
const settings = '/settings?section=integrations&integration=gitlab'

function Filter({ name, value, items, change }: {
  name: string; value: string; items: { value: string; label: string }[]; change: (value: string) => void
}) {
  return <div className="work-issue-filter">
    <span aria-hidden="true">{name}</span>
    <Select items={items} value={value} onValueChange={next => { if (next) change(next) }}>
      <SelectTrigger aria-label={name}><SelectValue /></SelectTrigger>
      <SelectContent><SelectGroup>{items.map(item =>
        <SelectItem key={item.value} value={item.value}>{item.label}</SelectItem>)}</SelectGroup></SelectContent>
    </Select>
  </div>
}

// Remember filters only. Issue data is fetched again whenever the screen opens.
type IssueFilter = { selected:string; mine:boolean; page:number }
const selections = new Map<string,IssueFilter>()
window.addEventListener('sensei-owner-change',()=>selections.clear())
window.addEventListener('sensei-session-expired',()=>selections.clear())

export function WorkIssues({ company, project, detail = false, canReadReports = false }: { company: string; project: string; detail?: boolean; canReadReports?: boolean }) {
  useLocale()
  const key = JSON.stringify([useAccount().id,company,project])
  const [restored] = useState(()=>selections.get(key))
  const initial = useRef(!restored)
  const root = '/api/v1/organizations/' + company + '/gitlab'
  const directory = useGitLabDirectory(company, project, initial)
  const [useFirst, setUseFirst] = useState(!restored)
  // Never replay the initial issue page after the user has switched a repo, filter or page.
  const leaveFirst = () => { initial.current = false; setUseFirst(false) }
  const [selected, setSelected] = useState(restored?.selected ?? '')
  const [mine, setMine] = useState(restored?.mine ?? true)
  const [page, setPage] = useState(restored?.page ?? 1)
  useEffect(()=>{
    if (selected || !mine || page!==1) selections.set(key,{selected,mine,page})
    else selections.delete(key)
  },[key,selected,mine,page])
  const refresh = directory.reload
  useEffect(() => {
    const timer = setInterval(() => { if (!document.hidden) refresh() }, 60_000)
    return () => clearInterval(timer)
  }, [refresh])

  if (directory.checking) return <LoadingState className={directory.data ? 'spp-quiet' : undefined} label={t('Checking GitLab repository access…')} />
  if (directory.error || !Array.isArray(directory.data?.projects)) return <div className="v2-empty work-issue-notice">
    <p role="alert"><CircleAlert size={18} aria-hidden="true" />{t('Could not check GitLab repository access.')}</p>
    <Button variant="outline" onClick={refresh}><RefreshCw data-icon="inline-start" />{t('Try again')}</Button>
  </div>
  const found = directory.data.connected ? directory.data.projects.find(p => p.id === project) : undefined
  const repos = found?.repositories.filter(r => r.instanceId && Number.isSafeInteger(r.id)) ?? []
  const repo = selected ? repos.find(r => repositoryKey(r) === selected) : repos[0]
  const reset = () => { setSelected(''); setMine(true); setPage(1); refresh() }
  if (!repo) return <div className="v2-empty work-issue-notice">
    <p role="status">{directory.data.incomplete ? t('Some GitLab access checks could not be completed.')
      : selected ? enRu('The selected repository is no longer available.', 'Выбранный репозиторий больше недоступен.')
      : t('No GitLab repositories are visible to this account in this project.')}</p>
    <div className="work-issue-actions">
      {!directory.data.connected && <Link to={settings}>{t('Connect GitLab')}</Link>}
      <Button variant="outline" onClick={reset}><RefreshCw data-icon="inline-start" />{t('Refresh GitLab access')}</Button>
    </div>
  </div>
  const filter = new URLSearchParams({ instance: repo.instanceId, repository: String(repo.id), mine: String(mine), page: String(page) })
  const url = root + '/projects/' + encodeURIComponent(project) + '/issues?' + filter
  const all = enRu('All open issues', 'Все открытые задачи')
  const items = repos.map(r => ({ value: repositoryKey(r), label: repos.some(other => other !== r && other.path === r.path)
    ? r.remote.replace(/^https:\/\//, '').replace(/\.git$/, '') : r.path }))
  return <section className="v2-directory work-issues" aria-label={enRu('GitLab issues', 'Задачи GitLab')}>
    <IssuePage key={url} url={url} repo={repo} retry={reset} page={page} setPage={n=>{ leaveFirst(); setPage(n) }}
      seed={useFirst && repo === found?.repositories[0] ? directory.data.initialIssues : undefined}
      reports={canReadReports ? { company, project } : undefined}
      showAll={mine ? () => { leaveFirst(); setMine(false); setPage(1) } : undefined}>
      {detail && <h2>{found?.name}</h2>}
      <div className="work-issue-toolbar">
        <Filter name={enRu('Repository', 'Репозиторий')} items={items} value={repositoryKey(repo)}
          change={value => { leaveFirst(); setSelected(value); setPage(1) }} />
        <Filter name={enRu('Issue filter', 'Фильтр задач')} value={mine ? 'mine' : 'all'}
          items={[{ value: 'mine', label: enRu('Assigned to me', 'Мои задачи') }, { value: 'all', label: all }]}
          change={value => { leaveFirst(); setMine(value === 'mine'); setPage(1) }} />
        <Button variant="outline" onClick={refresh}><RefreshCw data-icon="inline-start" />{t('Refresh')}</Button>
      </div>
      {directory.data.incomplete && <p role="status">{t('Some GitLab access checks could not be completed.')}</p>}
    </IssuePage>
  </section>
}

// A query change remounts this subtree. Never mix results across users, repositories or filters.
function IssuePage({ url, repo, seed, reports, page, setPage, showAll, retry, children }: {
  url: string; repo: Repository; seed?: Issue[] | null; reports?: { company: string; project: string }; page: number; setPage: (n: number) => void; showAll?: () => void; retry: () => void; children: React.ReactNode
}) {
  const [expanded, setExpanded] = useState<number>()
  const [rows, setRows] = useState<Issue[]>()
  const [error, setError] = useState<'denied' | 'failed'>()
  useEffect(() => {
    const abort = new AbortController()
    const result = seed == null ? Promise.resolve().then(()=>{
      abort.signal.throwIfAborted()
      return request<Issue[]>(url, { cache:'no-store', signal:abort.signal }, true)
    }) : Promise.resolve(seed)
    result.then(items => {
      const prefix = repo.remote.replace(/\.git$/, '') + '/-/issues/'
      if (!Array.isArray(items) || !prefix.startsWith('https://') || items.some(i =>
        !Number.isSafeInteger(i.iid) || i.iid <= 0 || i.url !== prefix + i.iid || !Array.isArray(i.assignees))) throw Error()
      if (!abort.signal.aborted) setRows(items)
    }).catch(e => {
      if (!abort.signal.aborted) setError(e instanceof ApiError && [401, 403, 404].includes(e.status) ? 'denied' : 'failed')
    })
    return () => abort.abort()
  }, [url, repo.remote, seed])
  if (error) return <div className="v2-empty work-issue-notice">
    <p role="alert"><CircleAlert size={18} aria-hidden="true" />{error === 'denied' ? enRu('GitLab repository access is unavailable.', 'Нет доступа к репозиторию GitLab.')
      : enRu('Could not load GitLab issues.', 'Не удалось загрузить задачи GitLab.')}</p>
    <Button variant="outline" onClick={retry}><RefreshCw data-icon="inline-start" />{t('Try again')}</Button>
  </div>
  return <>
    {children}
    {!rows ? <LoadingState label={enRu('Loading GitLab issues…', 'Загрузка задач GitLab…')} />
      : rows.length ? <ul className="work-issue-list">{rows.map(row => <li key={row.iid}>
        <div>
          <a className="v2-row-title" href={row.url} target="_blank" rel="noreferrer">
            <span>#{row.iid}</span> {row.title}<ArrowUpRight aria-hidden="true" size={15} />
          </a>
          {row.updatedAt && <time dateTime={row.updatedAt}>{enRu('Updated', 'Обновлено')}: {dateTime(row.updatedAt)}</time>}
        </div>
        <div className="work-issue-people"><UserRound aria-hidden="true" size={15} />
          <span>{row.assignees.length ? row.assignees.map(user => '@' + user).join(', ') : enRu('Unassigned', 'Нет исполнителя')}</span>
        </div>
        <Badge variant="outline"><CircleDot aria-hidden="true" />{enRu('Open', 'Открыта')}</Badge>
        {reports && <>
          <Button className="work-issue-toggle" variant="outline" size="sm" aria-expanded={expanded === row.iid}
            onClick={() => setExpanded(expanded === row.iid ? undefined : row.iid)}>
            {enRu('Recent related reviews', 'Последние проверки по задаче')}
            <ChevronDown data-icon="inline-end" aria-hidden="true" />
          </Button>
          {expanded === row.iid && <div className="work-issue-reviews">
            <RelatedReports {...reports} repo={repo} iid={row.iid} />
          </div>}
        </>}
      </li>)}</ul>
      : <div className="v2-empty work-issue-notice"><p role="status">{page > 1 ? enRu('No more issues.', 'Больше задач нет.')
          : showAll ? enRu('No open issues assigned to you.', 'Вам не назначены открытые задачи.')
          : enRu('No open issues.', 'Открытых задач нет.')}</p>
        {page === 1 && showAll && <Button variant="outline" size="sm" onClick={showAll}>{enRu('Show all open issues', 'Показать все открытые задачи')}</Button>}</div>}
    {rows && (page > 1 || rows.length === 25) && <footer>
      <Button variant="outline" size="sm" disabled={page === 1} onClick={() => setPage(page - 1)}>{enRu('Previous', 'Назад')}</Button>
      <span>{enRu('Page', 'Страница')} {page}</span>
      <Button variant="outline" size="sm" disabled={rows.length < 25 || page >= 1000} onClick={() => setPage(page + 1)}>{enRu('Next', 'Далее')}</Button>
    </footer>}
  </>
}

function RelatedReports({ company, project, repo, iid }: { company: string; project: string; repo: Repository; iid: number }) {
  const query = new URLSearchParams({ instance: repo.instanceId, repository: String(repo.id), iid: String(iid) })
  const path = '/api/v1/organizations/' + company + '/projects/' + project + '/reports/recent-for-issue?' + query
  const result = useLoad(() => request<{ id: string; title: string; mode: string }[]>(path, { cache: 'no-store' }, true), path)
  if (result.error) return <p role="alert">{enRu('Could not verify review access.', 'Не удалось проверить доступ к проверкам.')}</p>
  if (!result.data) return <LoadingState label={t('Loading reports:')} />
  if (!result.data.length) return <p role="status">{enRu('No recent related reviews available.', 'Нет доступных недавних проверок по этой задаче.')}</p>
  return <ul className="spp-enter">{result.data.map(item => <li key={item.id}>
    <Link to={'/work?' + new URLSearchParams({ project, report: item.id })}><FileText size={15} aria-hidden="true" />{item.title}</Link>
    {item.mode === 'HOTFIX' && <Badge variant="secondary">{t('HOTFIX / unchecked')}</Badge>}
  </li>)}</ul>
}
