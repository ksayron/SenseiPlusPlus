import { LoadingState } from '../components/ui/loading'
import { Input } from '../components/ui/input'
import { useEffect, useMemo } from 'react'
import { Bookmark, ArrowRight, Search, Folder } from 'lucide-react'
import { Link, useSearchParams } from 'react-router-dom'
import { getOwnerId } from '../api'
import { t, useLocale, number } from '../i18n'
import { Button } from '../components/ui/button'
import { useLoad } from './useLoad'
import { catalogueTopics, catalogueMaterials } from './catalogue'
import { conceptName, conceptDescription, conceptSearchText } from './readingLabels'
import { readingStatus, readingUrl, type ReadingCard } from './materials'
import { materialIdentity, readingHomeSections, uniqueMaterialCards } from './materialGroups'
import { materialHierarchy, materialLibraryUrl } from './materialHierarchy'
import { LibraryBreadcrumbs } from './MaterialNavigation'
import { CourseList, useCourses } from './CoursePage'
import './materials.css'

export function MaterialCards({ materials, query }: { materials: ReadingCard[]; query?: URLSearchParams }) {
  const locale = useLocale()
  return <ul className="material-cards">{uniqueMaterialCards(materials, locale).map(material => <li key={material.id}>
    <Link className="material-card" to={readingUrl(material, query)}>
      <div className="material-card-meta"><span>{t(readingStatus(material.reading, material.deviceOnly))}</span>{material.reading.isBookmarked && <span className="material-bookmarked" aria-label={t('Bookmarked')} title={t('Bookmarked')}><Bookmark size={15} /></span>}<span>{t(material.locale === 'ru' ? 'Russian' : material.locale === 'en' ? 'English' : material.locale)}</span></div>
      <h3>{material.title}</h3>{material.summary && <p>{material.summary}</p>}
      <div className="material-card-footer"><span>{material.concepts.map(conceptName).join(' · ')}</span><ArrowRight size={18} aria-hidden="true" /></div>
    </Link>
  </li>)}</ul>
}

function useMaterials() {
  const state = useLoad(catalogueMaterials, getOwnerId())
  const reload = state.reload
  useEffect(() => {
    const refresh = () => { reload() }
    window.addEventListener('sensei-reading-changed', refresh)
    window.addEventListener('focus', refresh)
    return () => { window.removeEventListener('sensei-reading-changed', refresh); window.removeEventListener('focus', refresh) }
  }, [])
  return state
}

export function MaterialLibrary() {
  const locale = useLocale()
  const [query, setQuery] = useSearchParams()
  const state = useMaterials()
  const catalog = useLoad(catalogueTopics, getOwnerId())
  const languages = [...new Set(state.data?.map(m => m.locale) ?? [])].sort()
  const selectedLanguage = query.get('language') ?? (languages.includes(locale) ? locale : languages[0] ?? locale)
  const search = query.get('search') ?? ''
  const status = query.get('status') ?? 'all'
  const topicId = query.get('topic')
  useEffect(() => { window.scrollTo(0, 0) }, [topicId])
  const hierarchy = useMemo(() => materialHierarchy(catalog.data ?? [], state.data ?? []), [catalog.data, state.data])
  const current = topicId ? hierarchy.byId.get(topicId) : undefined
  const term = search.trim().toLocaleLowerCase()
  const matches = term ? catalog.data?.filter(topic => conceptSearchText(topic.concept).includes(term)) ?? [] : []
  const matchedMaterialIds = hierarchy.matchingMaterialIds(new Set(matches.map(topic => topic.concept.id)))
  // A breadcrumb can update browser history before React commits its new route.
  // Merge a rapid filter edit into that destination, not the previous folder.
  const update = (key: string, value: string) => { const next = new URLSearchParams(window.location.search); if (value) next.set(key, value); else next.delete(key); setQuery(next, { replace: true }) }
  const visible = state.data?.filter(material => (selectedLanguage === 'all' || material.locale === selectedLanguage) &&
    (!term || matchedMaterialIds.has(material.id) || [material.title, material.summary, ...material.concepts.map(conceptName)].join(' ').toLocaleLowerCase().includes(term)) &&
    (status === 'all' || status === 'saved' && material.reading.isBookmarked || status === 'read' && material.reading.isRead || status === 'started' && !!material.reading.lastOpenedAt && !material.reading.isRead)) ?? []
  const sections = term ? [] : hierarchy.children(topicId).flatMap(topic => {
    const cards = hierarchy.forTopic(topic.concept.id, true, visible)
    return cards.length ? [{ topic, count: new Set(cards.map(materialIdentity)).size }] : []
  })
  const articles = hierarchy.forTopic(topicId, !!term, visible)
  const hiddenByFilters=hierarchy.forTopic(topicId,true).length>0 && (!!search.trim() || status!=='all' || selectedLanguage!=='all')
  const clearFilters=()=>{const next=new URLSearchParams(query);next.delete('search');next.delete('status');next.set('language','all');setQuery(next,{replace:true})}
  const failed = state.error || catalog.error
  const reload = () => { state.reload(); catalog.reload() }
  return <section className="material-library" aria-labelledby="material-library-title">
    {current && <LibraryBreadcrumbs path={hierarchy.path(current.concept.id)} query={query} />}
    <header><h2 id="material-library-title">{current ? conceptName(current.concept) : t('Material library')}</h2>
      {current && conceptDescription(current.concept) && <p className="material-section-description">{conceptDescription(current.concept)}</p>}</header>
    <div className="material-filters"><label><span><Search size={17} />{t('Search materials')}</span><Input type="search" value={search} onChange={event => update('search', event.target.value)} /></label>
      <label>{t('Content language')}<select value={selectedLanguage} onChange={event => update('language', event.target.value)}><option value="all">{t('All languages')}</option>{languages.map(language => <option key={language} value={language}>{t(language === 'ru' ? 'Russian' : language === 'en' ? 'English' : language)}</option>)}</select></label>
      <label>{t('Reading status')}<select value={status} onChange={event => update('status', event.target.value)}><option value="all">{t('All materials')}</option><option value="started">{t('Reading started')}</option><option value="read">{t('Marked as read')}</option><option value="saved">{t('Bookmarks')}</option></select></label></div>
    {failed ? <p role="alert">{t('Could not load materials.')} <Button variant="ghost" onClick={reload}>{t('Try again')}</Button></p>
      : !state.data || !catalog.data ? <LoadingState label={t('Loading materials…')} layout="cards" />
      : topicId && !current ? <p role="alert">{t('This material section is unavailable.')} <Link to={materialLibraryUrl(query, null)}>{t('Material library')}</Link></p>
      : <>
        {!search.trim() && sections.length > 0 && <section className="material-sections" aria-labelledby="material-sections-title">
          <h3 id="material-sections-title">{t(current ? 'Topics' : 'Languages and technologies')}</h3>
          <ul>{sections.map(({ topic, count }) => <li key={topic.concept.id}>
            <Link className="material-section-card" to={materialLibraryUrl(query, topic.concept.id)}>
              <Folder size={24} aria-hidden="true" /><div><h4>{conceptName(topic.concept)}</h4>
                <span>{t('Materials: {count}', { count: number(count) })}</span></div>
              <ArrowRight size={18} aria-hidden="true" />
            </Link>
          </li>)}</ul>
        </section>}
        {articles.length > 0 && <section className="material-section-articles" aria-labelledby="material-articles-title">
          <h3 id="material-articles-title">{t(search.trim() ? 'Search results' : 'Materials')}</h3><MaterialCards materials={articles} query={query} />
        </section>}
        {(!sections.length || !!search.trim()) && !articles.length && <div><p>{t(state.data.length ? 'No materials match these filters.' : 'No published materials are available yet.')}</p>{hiddenByFilters && <Button variant="outline" onClick={clearFilters}>{t('Clear filters')}</Button>}</div>}
      </>}
  </section>
}

export function ReadingHome() {
  const locale = useLocale()
  const state = useCourses()
  const { started, previous } = readingHomeSections(state.data?.materials ?? [], locale)
  return <div className="reading-home">
    <section className="course-toolbar">
      <h2>{t(state.courses.length ? 'Courses' : 'Learning materials')}</h2>
      <div>
        {state.courses.length > 0 && (started.length > 0 || previous.length > 0) && <a href="#course-history">{t(started.length ? 'Continue reading' : 'Recently opened materials')}</a>}
        <Link className="primary-button" to="/learn/materials">{t('Open material library')}<ArrowRight size={18} /></Link>
      </div>
    </section>
    {state.error && <p role="alert">{t('Could not load recent materials.')} <Button variant="ghost" onClick={state.reload}>{t('Try again')}</Button></p>}
    {!state.data && !state.error && <LoadingState className="course-placeholders" label={t('Loading materials…')} layout="cards" />}
    {!!state.courses.length && <CourseList courses={state.courses} />}
    {state.data && !state.data.materials.length && <p role="status">{t('No published materials are available yet.')}</p>}
    {started.length > 0 && <section id="course-history"><h2>{t('Continue reading')}</h2><MaterialCards materials={started} /></section>}
    {previous.length > 0 && <section id={started.length ? undefined : 'course-history'}><h2>{t('Recently opened materials')}</h2><MaterialCards materials={previous} /></section>}
  </div>
}

export function BookmarksPage() {
  const locale = useLocale()
  const state = useMaterials()
  const bookmarked = uniqueMaterialCards((state.data ?? []).filter(material => material.reading.isBookmarked), locale)
  return <section className="material-library" aria-labelledby="bookmarks-title">
    <h2 id="bookmarks-title">{t('Bookmarks')}</h2>
    {state.error ? <p role="alert">{t('Could not load bookmarks.')} <Button variant="ghost" onClick={state.reload}>{t('Try again')}</Button></p>
      : !state.data ? <LoadingState label={t('Loading bookmarks…')} layout="cards" />
      : bookmarked.length ? <MaterialCards materials={bookmarked} /> : <p>{t('No bookmarks yet.')}</p>}
  </section>
}
