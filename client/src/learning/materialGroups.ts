import type { ReadingCard } from './materials'

export const materialIdentity = (material: ReadingCard) => material.materialId ?? material.translationGroup ?? material.id
const visited = (material: ReadingCard) => material.reading.lastOpenedAt ? Date.parse(material.reading.lastOpenedAt) : 0

function groups(materials: ReadingCard[]) {
  const result = new Map<string, ReadingCard[]>()
  for (const material of materials) {
    const key = materialIdentity(material)
    const variants = result.get(key) ?? []
    variants.push(material); result.set(key, variants)
  }
  return [...result.values()]
}

function preferred(variants: ReadingCard[], locale: string) {
  return [...variants].sort((a, b) => Number(b.locale === locale) - Number(a.locale === locale) || visited(b) - visited(a) || a.id.localeCompare(b.id))[0]
}

/** Select a real version; never copy reading marks or block offsets across translations. */
export function uniqueMaterialCards(materials: ReadingCard[], locale: string) {
  return groups(materials).map(variants => preferred(variants, locale))
}

export function readingHomeSections(materials: ReadingCard[], locale: string) {
  const ordered = groups(materials).sort((a, b) => Math.max(...b.map(visited)) - Math.max(...a.map(visited)))
  const started = ordered.map(variants => variants.filter(material => material.reading.lastOpenedAt && !material.reading.isRead))
    .filter(variants => variants.length).slice(0, 3).map(variants => preferred(variants, locale))
  const used = new Set(started.map(materialIdentity))
  const previous = ordered.filter(variants => !used.has(materialIdentity(variants[0])))
    .map(variants => variants.filter(material => material.reading.lastOpenedAt)).filter(variants => variants.length).slice(0, 2)
    .map(variants => preferred(variants, locale))
  return { started, previous }
}
