import type { ReadingCard } from '../learning/materials'
import type { Block } from '../learning/contracts'
import type { Projection } from './types'

/** Device packs do not contain server reading marks. Keep that absence explicit. */
export function downloadedReadingMaterials(projection: Pick<Projection, 'pack' | 'activity'>): ReadingCard[] {
  return projection.pack.materials.map(material => {
    const blocks = JSON.parse(material.blocksJson) as Block[]
    const concepts = projection.pack.topics.filter(topic => topic.concept.id === material.conceptId || topic.materialVersions.includes(material.id)).map(topic => topic.concept)
    const views = projection.activity.filter(event => event.kind === 'MaterialViewed' && event.materialVersionId === material.id).sort((a, b) => b.receivedAt.localeCompare(a.receivedAt))
    return { id: material.id, materialId: material.materialId, title: blocks.find(block => block.kind === 'heading')?.text ?? concepts[0]?.name ?? 'Material', summary: blocks.find(block => block.kind === 'paragraph')?.text ?? '', locale: material.locale, concepts,
      translationGroup: projection.pack.materialTranslations?.find(identity => identity.materialVersionId === material.id)?.translationGroup,
      deviceOnly: true, reading: { lastOpenedAt: views[0]?.receivedAt ?? null, isRead: false, isBookmarked: false, blockIndex: 0, version: 0 } }
  })
}
