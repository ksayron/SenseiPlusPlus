import type { Operation, PackContent, Workspace } from './types'

/** Explicit curriculum retirement is different from ordinary content withdrawal. */
export function retireWorkspace(value: Workspace, conceptIds: string[]): boolean {
  if (!conceptIds.length) return false
  const ids = new Set(conceptIds)
  const contains = (input: unknown): boolean => typeof input === 'string' ? ids.has(input)
    : Array.isArray(input) ? input.some(contains)
      : input !== null && typeof input === 'object' ? Object.values(input).some(contains) : false
  const removedPacks = value.packs.filter(pack => {
    const content = JSON.parse(pack.content) as PackContent
    for (const exercise of content.exercises) if (ids.has(exercise.primaryConceptId) || content.exerciseConcepts.some(link => link.exerciseVersionId === exercise.id && ids.has(link.conceptId))) ids.add(exercise.id)
    for (const material of content.materials) if (ids.has(material.conceptId)) ids.add(material.id)
    for (const roadmap of content.roadmaps) if (roadmap.stages.some(stage => ids.has(stage.conceptId))) { ids.add(roadmap.roadmap.id); for (const stage of roadmap.stages) ids.add(stage.id) }
    return content.topics.some(topic => ids.has(topic.concept.id))
  })
  for (const session of value.server.sessions) {
    for (const item of session.items) if (contains(item)) ids.add(item.id)
    if (session.items.length && session.items.every(contains)) ids.add(session.id)
  }
  const removedOperations = new Set<string>()
  const allOperations = [...value.operations, ...(value.acknowledgedOperations ?? []), ...(value.resolvedOperations ?? [])]
  let changed = true
  while (changed) {
    changed = false
    for (const operation of allOperations) if (!removedOperations.has(operation.operationId) && (contains(operation) || operation.dependsOn.some(id => removedOperations.has(id)))) {
      removedOperations.add(operation.operationId); changed = true
    }
  }
  const hadHistory = Object.entries(value.server).some(([key, items]) => key !== 'deletedConceptIds' && Array.isArray(items) && items.some(contains))
  if (!removedPacks.length && !removedOperations.size && !hadHistory) return false
  value.packs = value.packs.filter(pack => !removedPacks.includes(pack))
  if (!value.packs.some(pack => pack.manifest.sha256 === value.activePack)) value.activePack = value.packs.at(-1)?.manifest.sha256 ?? ''
  const keep = (operation: Operation) => !removedOperations.has(operation.operationId)
  value.operations = value.operations.filter(keep)
  value.acknowledgedOperations = value.acknowledgedOperations?.filter(keep)
  value.resolvedOperations = value.resolvedOperations?.filter(keep)
  for (const key of ['sessions', 'goals', 'roadmaps', 'knowledge', 'preferences', 'reviews', 'activity'] as const) {
    // All retained values keep their original data; a server snapshot replaces
    // removed cached history on the next sync. Unrelated pending input survives.
    const retained = value.server[key].filter(item => !contains(item))
    Object.assign(value.server, { [key]: retained })
  }
  value.server.deletedConceptIds = [...new Set([...value.server.deletedConceptIds, ...conceptIds])]
  value.cursor = null
  value.error = 'The previous curriculum and its saved history were reset. Download the current library to use it offline.'
  return true
}
