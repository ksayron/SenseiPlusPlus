import { useResource } from './resource'
import { useState, type FormEvent } from 'react'
import { admin } from './api'
import { Button, Empty, ErrorNotice, Field, Loading, PageHeading } from './common'
import type { Dashboard } from './contracts'
import { intlLocale } from '../../client/src/i18n'
import { useAdminText } from './i18n'

const today = () => new Date().toISOString().slice(0, 10)
const monthAgo = () => new Date(Date.now() - 29 * 86400000).toISOString().slice(0, 10)
const count = (value: number) => new Intl.NumberFormat(intlLocale()).format(value)
const percent = (value: number | null) => value === null ? '—' : new Intl.NumberFormat(intlLocale(), { style: 'percent', maximumFractionDigits: 1 }).format(value)
export function AnalyticsPage() {
  const t = useAdminText(), topics = useResource(admin.topics)
  const [filters, setFilters] = useState({ from: monthAgo(), to: today(), topic: '' })
  const report = useResource(() => admin.analytics(filters.from, filters.to, filters.topic), JSON.stringify(filters)), data = report.data
  function filter(event: FormEvent<HTMLFormElement>) { event.preventDefault(); const f = new FormData(event.currentTarget); setFilters({ from: String(f.get('from')), to: String(f.get('to')), topic: String(f.get('topic')) }) }
  return <><PageHeading title={t('Analytics')}>{t('Platform and topic totals, with checked answers kept separate from self-review.')}</PageHeading>
    <form className="admin-toolbar" onSubmit={filter}><Field label={t('From')}><input name="from" type="date" defaultValue={filters.from} required /></Field><Field label={t('To')}><input name="to" type="date" defaultValue={filters.to} required /></Field><Field label={t('Topic')}><select name="topic" defaultValue=""><option value="">{t('All topics')}</option>{topics.data?.map(x => <option key={x.id} value={x.id}>{x.name}{!x.isActive ? ` · ${t('Archived')}` : ''}</option>)}</select></Field><Button type="submit" disabled={report.loading}>{t('Apply filters')}</Button></form>
    <ErrorNotice message={report.error || topics.error} retry={() => { report.reload(); topics.reload() }} />
    {report.loading ? <Loading /> : data && <>
      <dl className="admin-stat-band"><div><dt>{t('Registered users')}</dt><dd>{count(data.users.registered)}</dd><small>+{count(data.users.new)} {t('New users')}</small></div><div><dt>{t('Active learners')}</dt><dd>{count(data.learning.activeLearners)}</dd></div><div><dt>{t('Sessions started')}</dt><dd>{count(data.learning.started)}</dd></div><div><dt>{t('Sessions completed')}</dt><dd>{count(data.learning.completed)}</dd></div></dl>
      <p className="admin-note">{t('User counts are platform-wide. Topic filters apply to learning measures.')}</p>
      <div className="admin-report-layout"><section className="admin-report-main"><h2>{t('Sessions over time')}</h2><SessionChart data={data.series} /></section><section className="admin-report-side"><h2>{t('Content catalogue')}</h2><dl className="admin-summary-list">{[
        ['Active topics', data.content.activeTopics], ['Archived topics', data.content.archivedTopics], ['Drafts', data.content.drafts], ['Published revisions', data.content.publishedRevisions], ['Withdrawn', data.content.withdrawnRevisions], ['Banned', data.users.currentlyBanned], ['Suspended', data.users.suspended],
      ].map(([label, value]) => <div key={label}><dt>{t(String(label))}</dt><dd>{count(Number(value))}</dd></div>)}</dl></section></div>
      <section className="admin-section"><h2>{t('Learning outcomes')}</h2><dl className="admin-outcomes">{[
        ['Objective attempts', count(data.learning.objectiveAttempts)], ['Correct objective answers', count(data.learning.correctObjective)], ['Objective accuracy', percent(data.learning.objectiveAccuracy)], ['Unassisted accuracy', percent(data.learning.unassistedAccuracy)], ['Assisted attempts', count(data.learning.assistedAttempts)], ['Answer-aware retries', count(data.learning.answerAwareRetries)], ['Flashcard self-reviews', count(data.learning.selfReviews)], ['Hint uses', count(data.learning.hintUses)],
      ].map(([label, value]) => <div key={label}><dt>{t(label)}</dt><dd>{value}</dd></div>)}</dl></section>
      <div className="admin-grid-two admin-section"><section><h2>{t('Popular topics')}</h2><div className="admin-table-wrap" tabIndex={0}><table><thead><tr><th>{t('Topic')}</th><th>{t('Sessions')}</th><th>{t('Exercises')}</th></tr></thead><tbody>{data.topics.map(x => <tr key={x.id}><td>{x.name}</td><td>{count(x.sessions)}</td><td>{count(x.items)}</td></tr>)}</tbody></table>{!data.topics.length && <Empty>{t('No activity in this period.')}</Empty>}</div></section>
      <section><h2>{t('Popular materials')}</h2><div className="admin-table-wrap" tabIndex={0}><table><thead><tr><th>{t('Material title')}</th><th>{t('Views')}</th></tr></thead><tbody>{data.materials.map(x => <tr key={x.id}><td>{x.title}</td><td>{count(x.views)}</td></tr>)}</tbody></table>{!data.materials.length && <Empty>{t('No activity in this period.')}</Empty>}</div></section></div>
      <footer className="admin-report-notes"><p>{t('Dates use UTC and server receipt time. Offline activity appears when synchronized.')}</p>{data.coverage.undatedHistoricalCompletions > 0 && <p>{count(data.coverage.undatedHistoricalCompletions)} · {t('Older completions have no reliable date and are excluded from the dated chart.')}</p>}<p>{t('Staff action history starts with rollout.')}</p></footer>
    </>}
  </>
}
function SessionChart({ data }: { data: Dashboard['series'] }) {
  const t = useAdminText(), width = 720, height = 244, left = 44, right = 16, top = 16, bottom = 38
  const maximum = Math.max(1, ...data.flatMap(x => [x.started, x.completed])), scale = Math.max(1, Math.ceil(maximum / 4)), ceiling = scale * 4
  const x = (index: number) => left + index / Math.max(1, data.length - 1) * (width - left - right)
  const y = (value: number) => height - bottom - value / ceiling * (height - top - bottom)
  const path = (key: 'started' | 'completed') => data.map((d, i) => `${i ? 'L' : 'M'}${x(i)},${y(d[key])}`).join(' ')
  return <figure className="admin-chart"><svg viewBox={`0 0 ${width} ${height}`} role="img" aria-label={t('Sessions over time')}><title>{t('Sessions over time')}</title>{[0, 1, 2, 3, 4].map(n => <g key={n}><line x1={left} x2={width - right} y1={y(n * scale)} y2={y(n * scale)} className="admin-grid-line" /><text x={left - 9} y={y(n * scale) + 4} textAnchor="end">{count(n * scale)}</text></g>)}
    <path d={path('started')} className="admin-chart-started" /><path d={path('completed')} className="admin-chart-completed" />
    {data.filter((_, i) => i === 0 || i === data.length - 1 || i === Math.floor(data.length / 2)).map(d => { const index = data.indexOf(d); return <text key={d.date} x={x(index)} y={height - 10} textAnchor={index === 0 ? 'start' : index === data.length - 1 ? 'end' : 'middle'}>{new Intl.DateTimeFormat(intlLocale(), { month: 'short', day: 'numeric', timeZone: 'UTC' }).format(new Date(`${d.date}T00:00:00Z`))}</text> })}
    {data.length <= 35 && data.map((d, i) => <g key={d.date}><circle cx={x(i)} cy={y(d.started)} r={3} className="admin-point-started"><title>{d.date}: {t('Started')} {d.started}</title></circle><circle cx={x(i)} cy={y(d.completed)} r={3} className="admin-point-completed"><title>{d.date}: {t('Completed')} {d.completed}</title></circle></g>)}
    </svg><figcaption><span className="admin-legend-started">{t('Started')}</span><span className="admin-legend-completed">{t('Completed')}</span></figcaption><details><summary>{t('Details')}</summary><div className="admin-table-wrap" tabIndex={0}><table><thead><tr><th>{t('When')}</th><th>{t('Started')}</th><th>{t('Completed')}</th><th>{t('Active learners')}</th></tr></thead><tbody>{data.map(d => <tr key={d.date}><td>{d.date}</td><td>{d.started}</td><td>{d.completed}</td><td>{d.activeLearners}</td></tr>)}</tbody></table></div></details></figure>
}
