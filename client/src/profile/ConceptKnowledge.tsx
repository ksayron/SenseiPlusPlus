import { Input } from '../components/ui/input'
import type { ShellResource } from '../useShellResource'
import { LoadingState } from '../components/ui/loading'
import { ContextHelp } from '../components/ContextHelp'
import { useEffect, useState } from 'react'
import { Link, useLocation, useParams } from 'react-router-dom'
import { request } from '../api'
import { number, t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { useLoad } from '../learning/useLoad'
import { conceptName, conceptDescription, conceptSearchText } from '../learning/readingLabels'
import { MaterialCards } from '../learning/MaterialLibrary'
import type { ReadingCard } from '../learning/materials'
import { usePracticeIndex } from '../learning/usePracticeIndex'
import { scenarioHref } from '../learning/practiceBridge'
import type { DeveloperProfile, ProfileConcept } from './ProfilePage'

const estimate = (value: number | null) => value === null ? t('No estimate yet') : number(value, { style: 'percent', maximumFractionDigits: 0 })

function practiceValue(concept: ProfileConcept) {
  // Legacy snapshots lack practiceEstimate; a current explicit null means unassessed.
  return concept.practiceEstimate === undefined ? concept.estimate : concept.practiceEstimate
}

function PracticeHistory({ concept }: { concept: ProfileConcept }) {
  const ru = useLocale() === 'ru'
  const count = concept.practiceHelpCount
  return <>{concept.independentCount != null && concept.learningFamilies > 0 && <span>
    {ru?'Без помощи':'Unaided'} · {concept.independentCount}
    {concept.independentCount < 2 && (ru?' · предварительная оценка':' · preliminary estimate')}
  </span>}{count != null && count > 0 ? <span>{t('Cases with help: {count}', { count: number(count) })}</span> : null}</>
}

export function ConceptKnowledgeList({ concepts }: { concepts: ProfileConcept[] }) {
  const locale = useLocale()
  const index = usePracticeIndex()
  const [limit, setLimit] = useState(10)
  const [search, setSearch] = useState('')
  const [filter, setFilter] = useState('assessed')
  const visible = concepts.filter(concept => !concept.isFolder && (filter === 'all' || (filter === 'failed' ? concept.hasFailedPractice : filter === 'assisted' ? concept.practiceHelpCount : practiceValue(concept) !== null || concept.experienceEstimate != null)) && conceptSearchText({ ...concept, description: concept.description ?? '' }).includes(search.toLocaleLowerCase().trim()))
  return <>
    <div className="profile-filters"><label>{t('Find a concept')}<Input type="search" value={search} onChange={event => {setSearch(event.target.value); setLimit(10)}} /></label>
      <label>{t('Show concepts')}<select value={filter} onChange={event => {setFilter(event.target.value); setLimit(10)}}><option value="assessed">{t('With an estimate')}</option><option value="all">{t('All concepts')}</option><option value="failed">{locale==='ru'?'Есть ошибки':'Unsuccessful attempts'}</option><option value="assisted">{locale==='ru'?'С помощью':'Assisted'}</option></select></label></div>
    <ul className="profile-topic-list">{visible.slice(0, limit).map(concept => <li className="profile-topic" key={concept.id}>
      <div className="profile-topic-heading"><Link to={`/profile/concepts/${concept.id}`}>{conceptName({ ...concept, description: concept.description ?? '' })}</Link><div className="concept-channel-values"><span>{t('Practice')} <strong>{estimate(practiceValue(concept))}</strong></span><span>{t('Work experience')} <strong>{estimate(concept.experienceEstimate ?? null)}</strong></span></div></div>
      {practiceValue(concept) !== null && <meter min={0} max={1} value={practiceValue(concept) ?? 0} aria-label={t('Concept estimate: {name}', { name: conceptName({ ...concept, description: concept.description ?? '' }) })} />}
      <div className="profile-topic-source"><span>{t('Practice groups: {count}', { count: number(concept.learningFamilies) })}</span><PracticeHistory concept={concept} /><span>{t('Code checks: {count}', { count: number(concept.codeChecks) })}</span></div>
      {index.forConcept(concept.key).map(task=><Link key={task.key} className="concept-task" to={scenarioHref(task,'/profile/concepts/'+concept.id)}>{t('Practice')} · {task.title}</Link>)}
    </li>)}</ul>
    {visible.length > limit && <Button className="profile-more" variant="outline" onClick={() => setLimit(count => count + 10)}>
      {locale === 'ru' ? 'Показать ещё' : 'Show more'} · {number(limit)} / {number(visible.length)}
    </Button>}
    {!visible.length && <p>{t('No concepts match this view.')} {filter !== 'all' && <Button variant="ghost" onClick={() => setFilter('all')}>{t('Show all concepts')}</Button>}</p>}
  </>
}

export function ConceptPage({ profile }: { profile: ShellResource<DeveloperProfile> }) {
  const locale = useLocale()
  const { id } = useParams()
  const { pathname, search, hash } = useLocation()
  useEffect(() => { window.scrollTo(0, 0) }, [id])
  const state = useLoad(() => request<ReadingCard[]>(`/api/v1/learning/reading-materials/?conceptId=${encodeURIComponent(id!)}`, undefined, true), id!)
  const [language, setLanguage] = useState<string | null>(null)
  const index = usePracticeIndex()
  const concept = profile.data?.topics.find(item => item.id === id)
  const materials = state.data
  const missing = profile.data && !concept
  if (profile.error || !concept || !materials) return <section>
    {profile.error || state.error || missing ? <>
      <h2 role="alert">{t(missing ? 'This concept is unavailable.' : 'Could not load this concept')}</h2>
      <Button onClick={() => {
        if (profile.error || missing) profile.reload()
        if (state.error) state.reload()
      }}>{t('Try again')}</Button>
    </> : <LoadingState label={t('Loading concept…')} layout="detail" />}
    <Link to="/profile">{t('Profile')}</Link>
  </section>
  const [exercise,...extra] = index.forConcept(concept.key)
  const info = { ...concept, description: concept.description ?? '' }
  const languages = [...new Set(materials.map(material => material.locale))].sort()
  const selected = language && languages.includes(language) ? language : languages.includes(locale) ? locale : languages[0]
  return <article className="concept-page">
    <nav className="reading-breadcrumbs" aria-label={t('Concept navigation')}><Link to="/profile">{t('Profile')}</Link><span>{t('Concepts')}</span></nav>
    <header><h1>{conceptName(info)}</h1>{conceptDescription(info) && <p>{conceptDescription(info)}</p>}</header>
    <section className="concept-estimate" aria-label={t('Concept knowledge')}><div className="concept-channel-values"><span>{t('Practice')} <strong>{estimate(practiceValue(concept))}</strong></span><span>{t('Work experience')} <strong>{estimate(concept.experienceEstimate ?? null)}</strong></span></div><div><ContextHelp subject={t('Concept knowledge')}>{t('Practice uses new exercise cases. Work experience uses checks of real project code. Reading does not change either estimate.')}</ContextHelp><span>{t('Practice groups: {count}', { count: number(concept.learningFamilies) })} · {t('Code checks: {count}', { count: number(concept.codeChecks) })}</span><PracticeHistory concept={concept} /></div></section>
    <section aria-labelledby="concept-materials-title"><h2 id="concept-materials-title">{t('Materials for this concept')}</h2>
      {languages.length > 1 && <label className="reading-language">{t('Content language')}<select value={selected} onChange={event => setLanguage(event.target.value)}>{languages.map(value => <option key={value} value={value}>{t(value === 'ru' ? 'Russian' : value === 'en' ? 'English' : value)}</option>)}</select></label>}
      {materials.length ? <MaterialCards materials={materials.filter(material => material.locale === selected)} /> : <p>{t('No published materials are linked to this concept yet.')}</p>}
    </section>
    {extra.map(task=><Link className="concept-task" key={task.key} to={scenarioHref(task,pathname+search+hash)}>{task.title}</Link>)}
    {index.enabled && <Link className="profile-library-link" to={exercise ? scenarioHref(exercise, pathname + search + hash) : '/practice'}>{t(exercise ? 'Practice this concept' : 'Browse practice')}</Link>}
  </article>
}
