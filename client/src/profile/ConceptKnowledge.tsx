import { ContextHelp } from '../components/ContextHelp'
import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { request } from '../api'
import { number, t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { useLoad } from '../learning/useLoad'
import { conceptName, conceptDescription, conceptSearchText } from '../learning/readingLabels'
import { MaterialCards } from '../learning/MaterialLibrary'
import type { ReadingCard } from '../learning/materials'
import type { DeveloperProfile, ProfileConcept } from './ProfilePage'

const estimate = (value: number | null) => value === null ? t('No estimate yet') : number(value, { style: 'percent', maximumFractionDigits: 0 })

export function ConceptKnowledgeList({ concepts }: { concepts: ProfileConcept[] }) {
  useLocale()
  const [search, setSearch] = useState('')
  const [filter, setFilter] = useState('assessed')
  const visible = concepts.filter(concept => !concept.isFolder && (filter === 'all' || (concept.estimate !== null || concept.experienceEstimate != null)) && conceptSearchText({ ...concept, description: concept.description ?? '' }).includes(search.toLocaleLowerCase().trim()))
  return <>
    <div className="profile-filters"><label>{t('Find a concept')}<input type="search" value={search} onChange={event => setSearch(event.target.value)} /></label>
      <label>{t('Show concepts')}<select value={filter} onChange={event => setFilter(event.target.value)}><option value="assessed">{t('With an estimate')}</option><option value="all">{t('All concepts')}</option></select></label></div>
    <ul className="profile-topic-list">{visible.map(concept => <li className="profile-topic" key={concept.id}>
      <div className="profile-topic-heading"><Link to={`/profile/concepts/${concept.id}`}>{conceptName({ ...concept, description: concept.description ?? '' })}</Link><div className="concept-channel-values"><span>{t('Practice')} <strong>{estimate(concept.practiceEstimate ?? concept.estimate)}</strong></span><span>{t('Work experience')} <strong>{estimate(concept.experienceEstimate ?? null)}</strong></span></div></div>
      {concept.estimate !== null && <meter min={0} max={1} value={concept.estimate} aria-label={t('Concept estimate: {name}', { name: conceptName({ ...concept, description: concept.description ?? '' }) })} />}
      <div className="profile-topic-source"><span>{t('Practice groups: {count}', { count: number(concept.learningFamilies) })}</span><span>{t('Code checks: {count}', { count: number(concept.codeChecks) })}</span></div>
    </li>)}</ul>
    {!visible.length && <p>{t('No concepts match this view.')} {filter !== 'all' && <Button variant="ghost" onClick={() => setFilter('all')}>{t('Show all concepts')}</Button>}</p>}
  </>
}

export function ConceptPage() {
  const locale = useLocale()
  const { id } = useParams()
  useEffect(() => { window.scrollTo(0, 0) }, [id])
  const state = useLoad(async () => {
    const [profile, materials] = await Promise.all([
      request<DeveloperProfile>('/api/v1/profile', undefined, true),
      request<ReadingCard[]>(`/api/v1/learning/reading-materials/?conceptId=${encodeURIComponent(id!)}`, undefined, true),
    ])
    const concept = profile.topics.find(concept => concept.id === id)
    if (!concept) throw new Error('This concept is unavailable.')
    return { concept, materials }
  }, id!)
  const [language, setLanguage] = useState<string | null>(null)
  if (!state.data) return <section>{state.error ? <><h2>{t('Could not load this concept')}</h2><p role="alert">{t(state.error)}</p><Button onClick={state.reload}>{t('Try again')}</Button></> : <p role="status">{t('Loading concept…')}</p>}<Link to="/profile">{t('Profile')}</Link></section>
  const { concept, materials } = state.data
  const info = { ...concept, description: concept.description ?? '' }
  const languages = [...new Set(materials.map(material => material.locale))].sort()
  const selected = language && languages.includes(language) ? language : languages.includes(locale) ? locale : languages[0]
  return <article className="concept-page">
    <nav className="reading-breadcrumbs" aria-label={t('Concept navigation')}><Link to="/profile">{t('Profile')}</Link><span>{t('Concepts')}</span></nav>
    <header><h1>{conceptName(info)}</h1>{conceptDescription(info) && <p>{conceptDescription(info)}</p>}</header>
    <section className="concept-estimate" aria-label={t('Concept knowledge')}><div className="concept-channel-values"><span>{t('Practice')} <strong>{estimate(concept.practiceEstimate ?? concept.estimate)}</strong></span><span>{t('Work experience')} <strong>{estimate(concept.experienceEstimate ?? null)}</strong></span></div><div><ContextHelp subject={t('Concept knowledge')}>{t('Practice uses new exercise cases. Work experience uses checks of real project code. Reading does not change either estimate.')}</ContextHelp><span>{t('Practice groups: {count}', { count: number(concept.learningFamilies) })} · {t('Code checks: {count}', { count: number(concept.codeChecks) })}</span></div></section>
    <section aria-labelledby="concept-materials-title"><h2 id="concept-materials-title">{t('Materials for this concept')}</h2>
      {languages.length > 1 && <label className="reading-language">{t('Content language')}<select value={selected} onChange={event => setLanguage(event.target.value)}>{languages.map(value => <option key={value} value={value}>{t(value === 'ru' ? 'Russian' : value === 'en' ? 'English' : value)}</option>)}</select></label>}
      {materials.length ? <MaterialCards materials={materials.filter(material => material.locale === selected)} /> : <p>{t('No published materials are linked to this concept yet.')}</p>}
    </section>
    <Link className="profile-library-link" to={`/practice/session-setup?conceptId=${id}&returnContext=${encodeURIComponent('/profile/concepts/' + id)}`}>{t('Practice this concept')}</Link>
  </article>
}
