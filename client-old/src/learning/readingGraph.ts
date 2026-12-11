import type { Topic } from './contracts'

export const parentId = (topic: Topic) => topic.relations.find(r => r.kind === 'PartOf' && r.sourceId === topic.concept.id)?.targetId
export const rootTopics = (topics: Topic[]) => topics.filter(topic => !topics.some(parent => parent.concept.id === parentId(topic)))
