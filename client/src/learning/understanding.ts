import { createContext, useContext } from 'react'
import type { Topic } from './contracts'

export type TopicEstimate = { id: string; estimate: number | null }
export type UnderstandingState = { estimates?: TopicEstimate[]; error: string; reload: () => void }
export const UnderstandingContext = createContext<UnderstandingState>({ error: '', reload: () => {} })
export const useUnderstanding = () => useContext(UnderstandingContext)

/** Display aggregation only. It never changes persisted scores or grading. */
export function topicUnderstanding(topics: Topic[], estimates: TopicEstimate[]): Map<string, number> {
  const byId = new Map(topics.map(topic => [topic.concept.id, topic]))
  const scores = new Map(estimates.map(value => [value.id, value.estimate]))
  const children = new Map<string, Set<string>>()
  for (const topic of topics) for (const relation of topic.relations) {
    if (relation.kind !== 'PartOf' || relation.sourceId !== topic.concept.id || !byId.has(relation.targetId)) continue
    const entries = children.get(relation.targetId) ?? new Set<string>()
    entries.add(relation.sourceId); children.set(relation.targetId, entries)
  }
  const result = new Map<string, number>()
  const visiting = new Set<string>()
  const calculate = (id: string): number => {
    if (result.has(id)) return result.get(id)!
    if (visiting.has(id)) return 0
    visiting.add(id)
    const topic = byId.get(id)!
    const contained = [...children.get(id) ?? []]
    const container = contained.length > 0 && topic.materialVersions.length === 0 && topic.availableFamilies === 0
    const own = scores.get(id) ?? 0
    // Unassessed children count as zero. Do not round intermediate means.
    const value = container ? contained.reduce((total, child) => total + calculate(child), 0) / contained.length
      : Number.isFinite(own) ? Math.min(1, Math.max(0, own)) : 0
    visiting.delete(id); result.set(id, value)
    return value
  }
  for (const id of byId.keys()) calculate(id)
  return result
}
