import { LoadingState } from '../components/ui/loading'
import type { ReactNode } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { ChevronRight, Search } from 'lucide-react'
import { t, useLocale, plural } from '../i18n'
import type { Topic } from './contracts'
import { all } from './api'
import { useLoad } from './useLoad'
import { parentId, rootTopics } from './readingGraph'
import { conceptName, conceptDescription, conceptSearchText } from './readingLabels'
import { topicUnderstanding, useUnderstanding } from './understanding'
import { UnderstandingMeter, UnderstandingStatus } from './TopicUnderstanding'

const topicUrl = (topic: Topic) => `/learn/topics/${topic.concept.id}`

export function ReadingList({ topics, allTopics }: { topics: Topic[]; allTopics: Topic[] }) {
  useLocale()
  const { estimates, error } = useUnderstanding()
  const scores = estimates && !error ? topicUnderstanding(allTopics, estimates) : undefined
  return <ul className="reading-list">{[...topics].sort((a, b) => a.concept.key.localeCompare(b.concept.key, 'en')).map(topic => {
    const count = allTopics.filter(child => parentId(child) === topic.concept.id).length
    return <li key={topic.concept.id}><Link to={topicUrl(topic)}>
      <div className="reading-list-copy"><strong>{conceptName(topic.concept)}</strong><p>{conceptDescription(topic.concept)}</p>
        <span>{count ? plural(count, 'тема', 'темы', 'тем', `${count} topics`) : topic.materialVersions.length ? t('Reading materials') : t('No published material yet')}</span>
      </div><UnderstandingMeter topic={conceptName(topic.concept)} value={scores?.get(topic.concept.id)} /><ChevronRight size={20} aria-hidden="true" />
    </Link></li>
  })}</ul>
}

export function TopicLibrary() {
  useLocale()
  const [query, setQuery] = useSearchParams()
  const search = query.get('search') ?? ''
  const state = useLoad(() => all<Topic>('learning/topics'), 'reading-library')
  const topics = state.data ?? []
  const normalized = search.trim().toLocaleLowerCase()
  const visible = normalized ? topics.filter(topic => conceptSearchText(topic.concept).includes(normalized)) : rootTopics(topics)
  return <section className="learning-panel reading-library">
    <h2>{t('Topic library')}</h2>
    <label className="reading-search"><span><Search size={18} aria-hidden="true" />{t('Search topics')}</span>
      <input type="search" value={search} onChange={e => setQuery(e.target.value ? { search: e.target.value } : {}, { replace: true })} />
    </label>
    {state.error && <p role="alert" className="learning-error">{t(state.error)}</p>}
    {!state.data && !state.error && <LoadingState label={t('Loading topics…')} />}
    <UnderstandingStatus />
    <ReadingList topics={visible} allTopics={topics} />
    {state.data && !visible.length && <p>{normalized ? t('No topics match this search. Try another term.') : t('No published topics are available yet.')}</p>}
  </section>
}

export function ReadingTopic({ topic, topics, children }: { topic: Topic; topics: Topic[]; children: ReactNode }) {
  useLocale()
  const { estimates, error } = useUnderstanding()
  const score = estimates && !error ? topicUnderstanding(topics, estimates).get(topic.concept.id) : undefined
  const trail: Topic[] = []
  const visited = new Set([topic.concept.id])
  for (let current = topics.find(p => p.concept.id === parentId(topic)); current && !visited.has(current.concept.id); current = topics.find(p => p.concept.id === parentId(current!))) {
    trail.unshift(current); visited.add(current.concept.id)
  }
  const descendants = topics.filter(p => parentId(p) === topic.concept.id)
  const prerequisites = topics.filter(p => topic.relations.some(r => r.kind === 'Prerequisite' && r.sourceId === p.concept.id && r.targetId === topic.concept.id))
  const next = topics.filter(p => topic.relations.some(r => r.kind === 'Prerequisite' && r.sourceId === topic.concept.id && r.targetId === p.concept.id))
  const related = topics.filter(p => topic.relations.some(r => r.kind === 'RelatedTo' && (r.sourceId === topic.concept.id && r.targetId === p.concept.id || r.targetId === topic.concept.id && r.sourceId === p.concept.id)))
  const links = (label: string, items: Topic[]) => items.length > 0 && <section className="reading-links"><h2>{t(label)}</h2><ul>{items.map(p => <li key={p.concept.id}><Link to={topicUrl(p)}>{conceptName(p.concept)}</Link></li>)}</ul></section>
  return <article className="learning-panel reading-topic">
    <nav className="reading-breadcrumbs" aria-label={t('Topic path')}><Link to="/learn/topics">{t('Topic library')}</Link>
      {trail.map(p => <span key={p.concept.id}><ChevronRight size={14} aria-hidden="true" /><Link to={topicUrl(p)}>{conceptName(p.concept)}</Link></span>)}
    </nav>
    <header className="reading-heading"><div className="reading-topic-title"><h1>{conceptName(topic.concept)}</h1><UnderstandingMeter topic={conceptName(topic.concept)} value={score} /></div>{(!topic.materialVersions.length || descendants.length > 0) && <p>{conceptDescription(topic.concept)}</p>}</header>
    <UnderstandingStatus />
    {links('Prerequisites', prerequisites)}
    {descendants.length > 0 && <ReadingList topics={descendants} allTopics={topics} />}
    {children}
    {!descendants.length && !topic.materialVersions.length && <p>{t('No published material is available for this topic.')}</p>}
    {links('Related topics', related)}
    {links('Concepts that use this knowledge', next)}
  </article>
}
