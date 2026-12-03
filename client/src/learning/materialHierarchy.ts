import type { Topic } from './contracts'
import type { ReadingCard } from './materials'

/** Curriculum containment is navigation; concept estimates do not participate. */
export function materialHierarchy(topics: Topic[], materials: ReadingCard[] = []) {
  const byId = new Map(topics.map(topic => [topic.concept.id, topic]))
  const parents = new Map<string, string>()
  const children = new Map<string | null, Topic[]>()
  for (const topic of topics) {
    const parent = topic.relations.filter(edge => edge.kind === 'PartOf' && edge.sourceId === topic.concept.id && byId.has(edge.targetId))
      .sort((a, b) => a.targetId.localeCompare(b.targetId))[0]?.targetId
    if (parent && parent !== topic.concept.id) parents.set(topic.concept.id, parent)
  }
  for (const topic of topics) {
    const parent = parents.get(topic.concept.id) ?? null
    const siblings = children.get(parent) ?? []
    siblings.push(topic); children.set(parent, siblings)
  }
  for (const siblings of children.values()) siblings.sort((a, b) => a.concept.key.localeCompare(b.concept.key))
  const path = (id: string) => {
    const result: Topic[] = [], seen = new Set<string>()
    for (let current: string | undefined = id; current && byId.has(current) && !seen.has(current); current = parents.get(current)) {
      seen.add(current); result.unshift(byId.get(current)!)
    }
    return result
  }
  const direct = new Map(topics.map(topic => [topic.concept.id, new Set(topic.materialVersions)]))
  for (const material of materials) for (const concept of material.concepts) direct.get(concept.id)?.add(material.id)
  const linked = new Set([...direct.values()].flatMap(ids => [...ids]))
  const inTopic = (material: ReadingCard, id: string, recursive = false) => {
    if (direct.get(id)?.has(material.id)) return true
    return recursive && topics.some(topic => direct.get(topic.concept.id)?.has(material.id) && path(topic.concept.id).some(item => item.concept.id === id))
  }
  const forTopic = (id: string | null, recursive = false) => id
    ? materials.filter(material => inTopic(material, id, recursive))
    : recursive ? materials : materials.filter(material => !linked.has(material.id))
  return { byId, path, children: (id: string | null) => children.get(id) ?? [], forTopic }
}

export function materialLibraryUrl(query: URLSearchParams, topic: string | null) {
  const next = new URLSearchParams(query)
  if (topic) next.set('topic', topic); else next.delete('topic')
  return `/learn/materials${next.size ? `?${next}` : ''}`
}
