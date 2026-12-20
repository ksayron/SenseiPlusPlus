import type { Topic } from './contracts'
import type { ReadingCard } from './materials'

/** Curriculum containment is navigation; concept estimates do not participate. */
export function topicHierarchy(topics: Topic[]) {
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
  return { byId, path, children: (id: string | null) => children.get(id) ?? [] }
}

export function materialHierarchy(topics: Topic[], materials: ReadingCard[] = []) {
  const tree = topicHierarchy(topics)
  const direct = new Map(topics.map(topic => [topic.concept.id, new Set(topic.materialVersions)]))
  for (const material of materials) for (const concept of material.concepts) direct.get(concept.id)?.add(material.id)
  const linked = new Set([...direct.values()].flatMap(ids => [...ids]))
  const descendants = new Map(topics.map(topic => [topic.concept.id, new Set<string>()]))
  for (const topic of topics) for (const ancestor of tree.path(topic.concept.id))
    for (const id of direct.get(topic.concept.id) ?? []) descendants.get(ancestor.concept.id)?.add(id)
  const forTopic = (id: string | null, recursive = false, cards = materials) => id
    ? cards.filter(material => (recursive ? descendants : direct).get(id)?.has(material.id))
    : recursive ? cards : cards.filter(material => !linked.has(material.id))
  // Search resolves matching branches once, rather than scanning all materials
  // and all descendants again for every card in a large catalogue.
  const matchingMaterialIds = (topicIds: ReadonlySet<string>) => {
    const result = new Set<string>()
    for (const topicId of topicIds)
      for (const id of descendants.get(topicId) ?? []) result.add(id)
    return result
  }
  return { ...tree, forTopic, matchingMaterialIds }
}

export function materialLibraryUrl(query: URLSearchParams, topic: string | null) {
  const next = new URLSearchParams(query)
  if (topic) next.set('topic', topic); else next.delete('topic')
  return `/learn/materials${next.size ? `?${next}` : ''}`
}
