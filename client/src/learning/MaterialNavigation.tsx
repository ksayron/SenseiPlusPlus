import { ChevronRight } from 'lucide-react'
import { Link, useSearchParams } from 'react-router-dom'
import { getOwnerId } from '../api'
import { t, useLocale } from '../i18n'
import { all } from './api'
import type { Topic } from './contracts'
import type { ReadingCard } from './materials'
import { materialHierarchy, materialLibraryUrl } from './materialHierarchy'
import { conceptName } from './readingLabels'
import { useLoad } from './useLoad'

export function LibraryBreadcrumbs({ path, query, reader = false }: { path: Topic[]; query: URLSearchParams; reader?: boolean }) {
  useLocale()
  return <nav className="reading-breadcrumbs" aria-label={t('Material navigation')}>
    <Link to={materialLibraryUrl(query, null)}>{t('Material library')}</Link>
    {path.map((topic, index) => <span key={topic.concept.id}>
      <ChevronRight size={14} aria-hidden="true" />
      {!reader && index === path.length - 1 ? <span aria-current="page">{conceptName(topic.concept)}</span>
        : <Link to={materialLibraryUrl(query, topic.concept.id)}>{conceptName(topic.concept)}</Link>}
    </span>)}
  </nav>
}

export function MaterialBreadcrumbs({ material }: { material: ReadingCard }) {
  const [query] = useSearchParams()
  const catalog = useLoad(() => all<Topic>('learning/topics'), getOwnerId())
  const tree = materialHierarchy(catalog.data ?? [], [material])
  const requested = query.get('topic')
  const topic = requested && tree.byId.has(requested) && tree.forTopic(requested, true).length ? requested
    : (catalog.data ?? []).filter(topic => tree.forTopic(topic.concept.id).length)
      .sort((a, b) => tree.path(b.concept.id).length - tree.path(a.concept.id).length)[0]?.concept.id
  return <LibraryBreadcrumbs path={topic ? tree.path(topic) : []} query={query} reader />
}
