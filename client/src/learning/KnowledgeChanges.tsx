import { LoadingState } from '../components/ui/loading'
import { Link } from 'react-router-dom'
import { request } from '../api'
import { Button } from '../components/ui/button'
import { date, number, t, useLocale } from '../i18n'
import { useLoad } from './useLoad'
import './knowledge-changes.css'

export type KnowledgeActivity = {
  id: string; kind: 'practice' | 'codeCheck' | 'reading'; title: string; receivedAt: string; path: string
  impacts: { conceptId: string; name: string; before: number | null; after: number | null; score: number | null; applied: boolean }[]
}
const percent = (value: number | null) => value === null ? t('Not assessed') : number(value, { style: 'percent', maximumFractionDigits: 0 })

export function KnowledgeChangeList({ activities }: { activities: KnowledgeActivity[] }) {
  useLocale()
  return <ol className="knowledge-changes">{activities.map(activity => <li key={activity.id}>
    <div className="knowledge-change-source"><span>{t(activity.kind === 'practice' ? 'Practice' : activity.kind === 'reading' ? 'Reading' : 'Work experience')}</span><time dateTime={activity.receivedAt}>{date(activity.receivedAt, { month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit' })}</time></div>
    <Link className="knowledge-change-title" to={activity.path}>{activity.title === 'New practice case' ? t(activity.title) : activity.title}</Link>
    <ul className="knowledge-change-topics">{activity.impacts.map(impact => <li key={impact.conceptId}>
      <Link to={`/profile/concepts/${impact.conceptId}`}>{impact.name}</Link>
      <strong aria-label={t('Knowledge estimate: {before} to {after}', { before: percent(impact.before), after: percent(impact.after) })}>{percent(impact.before)} → {percent(impact.after)}</strong>
      {(!impact.applied || activity.kind === 'practice' && impact.score === null) && <small>{t(impact.score === null ? 'Insufficient context to assess' : 'No new independent contribution')}</small>}
    </li>)}</ul>
  </li>)}</ol>
}

export function PracticeKnowledgeChanges({ attemptId, sessionId }: { attemptId?: string; sessionId?: string }) {
  useLocale()
  const query = new URLSearchParams(attemptId ? { attemptId } : sessionId ? { sessionId } : {}).toString()
  const state = useLoad(() => request<KnowledgeActivity[]>(`/api/v1/learning/knowledge-changes?${query}`, undefined, true), query)
  return <section className="practice-knowledge-changes" aria-label={t('Knowledge changes from this practice')}>
    <h3>{t('Knowledge changes from this practice')}</h3>
    {state.error ? <p role="alert">{t('Could not load knowledge changes.')} <Button variant="ghost" onClick={state.reload}>{t('Try again')}</Button></p>
      : !state.data ? <LoadingState label={t('Loading knowledge changes…')} />
      : state.data.length ? <KnowledgeChangeList activities={state.data} />
      : <p>{t('No recorded knowledge changes for this practice.')}</p>}
  </section>
}
