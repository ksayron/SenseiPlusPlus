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
import { practiceForConcept, scenarioHref } from '../learning/practiceBridge'
import type { DeveloperProfile, ProfileConcept } from './ProfilePage'

const estimate = (value: number | null) => value === null ? t('No estimate yet') : number(value, { style: 'percent', maximumFractionDigits: 0 })

function practiceResult(concept: ProfileConcept) {
  const value = concept.practiceEstimate ?? concept.estimate
  if (concept.learningFamilies === 1) {
    if (value === 1) return t('Last case: correct')
    if (value === 0) return t('Last case: incorrect')
  }
  return estimate(value)
}

function PracticeHistory({ concept }: { concept: ProfileConcept }) {
  const count = concept.practiceHelpCount
  return count != null && count > 0 ? <span>{t('Cases with help: {count}', { count: number(count) })}</span> : null
}

export function ConceptKnowledgeList({ concepts }: { concepts: ProfileConcept[] }) {
  useLocale()
  const [search, setSearch] = useState('')
  const [filter, setFilter] = useState('assessed')
  const visible = concepts.filter(concept => !concept.isFolder && (filter === 'all' || (concept.estimate !== null || concept.experienceEstimate != null)) && conceptSearchText({ ...concept, description: concept.description ?? '' }).includes(search.toLocaleLowerCase().trim()))
  return <>
    <div className="profile-filters"><label>{t('Find a concept')}<input type="search" value={search} onChange={event => setSearch(event.target.value)} /></label>
      <label>{t('Show concepts')}<select value={filter} onChange={event => setFilter(event.target.value)}><option value="assessed">{t('With an estimate')}</option><option value="all">{t('All concepts')}</option></select></label></div>
    <ul className="profile-topic-list">{visible.map(concept => <li className="profile-topic" key={concept.id}>
      <div className="profile-topic-heading"><Link to={`/profile/concepts/${concept.id}`}>{conceptName({ ...concept, description: concept.description ?? '' })}</Link><div className="concept-channel-values"><span>{t('Practice')} <strong>{practiceResult(concept)}</strong></span><span>{t('Work experience')} <strong>{estimate(concept.experienceEstimate ?? null)}</strong></span></div></div>
      {concept.learningFamilies !== 1 && concept.estimate !== null && <meter min={0} max={1} value={concept.estimate} aria-label={t('Concept estimate: {name}', { name: conceptName({ ...concept, description: concept.description ?? '' }) })} />}
      <div className="profile-topic-source"><span>{t('Practice groups: {count}', { count: number(concept.learningFamilies) })}</span><PracticeHistory concept={concept} /><span>{t('Code checks: {count}', { count: number(concept.codeChecks) })}</span></div>
    </li>)}</ul>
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
  const exercise = practiceForConcept(concept.key)
  const info = { ...concept, description: concept.description ?? '' }
  const languages = [...new Set(materials.map(material => material.locale))].sort()
  const selected = language && languages.includes(language) ? language : languages.includes(locale) ? locale : languages[0]
  return <article className="concept-page">
    <nav className="reading-breadcrumbs" aria-label={t('Concept navigation')}><Link to="/profile">{t('Profile')}</Link><span>{t('Concepts')}</span></nav>
    <header><h1>{conceptName(info)}</h1>{conceptDescription(info) && <p>{conceptDescription(info)}</p>}</header>
    <section className="concept-estimate" aria-label={t('Concept knowledge')}><div className="concept-channel-values"><span>{t('Practice')} <strong>{practiceResult(concept)}</strong></span><span>{t('Work experience')} <strong>{estimate(concept.experienceEstimate ?? null)}</strong></span></div><div><ContextHelp subject={t('Concept knowledge')}>{t('Practice uses new exercise cases. Work experience uses checks of real project code. Reading does not change either estimate.')}</ContextHelp><span>{t('Practice groups: {count}', { count: number(concept.learningFamilies) })} · {t('Code checks: {count}', { count: number(concept.codeChecks) })}</span><PracticeHistory concept={concept} /></div></section>
    <section aria-labelledby="concept-materials-title"><h2 id="concept-materials-title">{t('Materials for this concept')}</h2>
      {languages.length > 1 && <label className="reading-language">{t('Content language')}<select value={selected} onChange={event => setLanguage(event.target.value)}>{languages.map(value => <option key={value} value={value}>{t(value === 'ru' ? 'Russian' : value === 'en' ? 'English' : value)}</option>)}</select></label>}
      {materials.length ? <MaterialCards materials={materials.filter(material => material.locale === selected)} /> : <p>{t('No published materials are linked to this concept yet.')}</p>}
    </section>
    <Link className="profile-library-link" to={exercise ? scenarioHref(exercise, pathname + search + hash) : '/practice'}>{t(exercise ? 'Practice this concept' : 'Browse practice')}</Link>
  </article>
}
