import type { Answer, Item, Setup } from '../learning/contracts'
import type { Evaluation, Exercise, Projection, Review } from './types'

export const versionToken = (version: number) => btoa(`v1:${version}`).replace(/=+$/, '').replaceAll('+', '-').replaceAll('/', '_')
export const versionNumber = (token: string) => Number(atob(token.replaceAll('-', '+').replaceAll('_', '/')).split(':')[1])

export function evaluate(exercise: Exercise, answer: Answer): number {
  const interaction = JSON.parse(exercise.interactionJson) as Item['interaction']
  const selected = answer.selected
  const valid = Array.isArray(selected) && new Set(selected).size === selected.length && selected.every(id => interaction.choices.some(x => x.id === id))
  if (!valid || (exercise.type !== 'BugSpotting' && answer.noIssue) || (exercise.type !== 'Matching' && Object.keys(answer.pairs ?? {}).length)) throw new Error('Supply a valid answer for this exercise.')
  if ((exercise.type === 'Prediction' || exercise.type === 'MultipleChoice' && !interaction.multiple) && selected.length !== 1) throw new Error('Select one answer.')
  if (exercise.type === 'MultipleChoice' && interaction.multiple && !selected.length) throw new Error('Select at least one answer.')
  if (exercise.type === 'Ordering' && selected.length !== interaction.choices.length) throw new Error('Arrange every item exactly once.')
  if (exercise.type === 'BugSpotting' && !!answer.noIssue === (selected.length > 0)) throw new Error('Choose findings or No issue.')
  if (exercise.type === 'Flashcard') throw new Error('Reveal the answer and use self-review.')
  if (exercise.type === 'Matching') {
    const pairs = answer.pairs ?? {}
    if (selected.length || Object.keys(pairs).length !== interaction.choices.length || interaction.choices.some(c => !pairs[c.id]) || Object.values(pairs).some(id => !interaction.counterparts?.some(c => c.id === id)) || (interaction.oneToOne && new Set(Object.values(pairs)).size !== Object.keys(pairs).length)) throw new Error('Supply a complete valid mapping.')
  }
  const evaluation = JSON.parse(exercise.evaluationJson) as Evaluation
  return evaluation.accepted.some(expected => !!expected.noIssue === !!answer.noIssue && (exercise.type === 'Matching'
    ? Object.entries(expected.pairs ?? {}).every(([key, value]) => answer.pairs?.[key] === value)
    : exercise.type === 'Ordering' ? JSON.stringify(expected.selected) === JSON.stringify(selected)
    : expected.selected.length === selected.length && expected.selected.every(x => selected.includes(x)))) ? 1 : 0
}

export function select(projection: Projection, setup: Setup, now = Date.now()): Exercise[] {
  if (![3, 5, 10].includes(setup.count) || setup.feedbackPolicy !== 'Immediate') throw new Error('Choose a 3, 5 or 10 exercise session with immediate feedback.')
  const stage = projection.pack.roadmaps.flatMap(x => x.stages).find(x => x.id === setup.roadmapStageId)
  const root = stage?.conceptId ?? setup.conceptId
  const scope = new Set(root ? [root] : [])
  const relations = projection.pack.topics.flatMap(x => x.relations)
  function descendants(set: Set<string>) {
    let changed = true
    while (changed) { changed = false; for (const edge of relations) if (edge.kind === 'PartOf' && set.has(edge.targetId) && !set.has(edge.sourceId)) { set.add(edge.sourceId); changed = true } }
  }
  descendants(scope)
  const goalConcepts = new Set(projection.goals.filter(x => !x.archived).flatMap(x => x.conceptIds))
  for (const goal of projection.goals.filter(x => !x.archived && x.roadmapVersionId)) for (const s of projection.pack.roadmaps.find(x => x.roadmap.id === goal.roadmapVersionId)?.stages ?? []) goalConcepts.add(s.conceptId)
  descendants(goalConcepts)
  const current = new Set(projection.roadmaps.filter(x => x.enrollment && !x.enrollment.paused).flatMap(x => x.stages.filter(s => s.stage.id === x.enrollment!.currentStageId).map(s => s.stage.conceptId)))
  descendants(current)
  const uses = new Map<string, number>()
  for (const session of projection.sessions) for (const item of session.items) if (item.feedback.length) uses.set(item.exerciseVersionId, (uses.get(item.exerciseVersionId) ?? 0) + item.feedback.length)
  const exercises = projection.pack.exercises.filter(x => projection.manifest.exerciseVersions.includes(x.id) && !projection.deletedConceptIds.includes(x.primaryConceptId) && (!root || scope.has(x.primaryConceptId)) && (!setup.types?.length || setup.types.includes(x.type)) && (x.locale === setup.locale || x.locale === 'en'))
  const latest = exercises.filter(x => !exercises.some(y => y.exerciseId === x.exerciseId && y.revision > x.revision))
  const seen = new Set(projection.pack.exercises.filter(x => uses.has(x.id)).map(x => x.familyId))
  function rank(e: Exercise) {
    const summary = projection.knowledge.find(x => x.conceptId === e.primaryConceptId)
    const preference = projection.preferences.find(x => x.conceptId === e.primaryConceptId)
    return (goalConcepts.has(e.primaryConceptId) ? 4 : 0) + (summary?.correctness != null ? 3 * (1 - summary.correctness) : 0) + (!seen.has(e.familyId) ? 2 : 0) + (current.has(e.primaryConceptId) ? 1 : 0) + (preference?.interested ? 2 : 0) + (preference?.selfAssessment === 'Unfamiliar' ? 2 : preference?.selfAssessment === 'PartlyFamiliar' ? 1 : 0) + (projection.reviews.some(x => x.conceptId === e.primaryConceptId && Date.parse(x.dueAt) <= now) ? 3 : 0)
  }
  latest.sort((a, b) => rank(b) - rank(a) || Number(b.locale === setup.locale) - Number(a.locale === setup.locale) || (uses.get(a.id) ?? 0) - (uses.get(b.id) ?? 0) || a.id.localeCompare(b.id))
  const pool = latest.filter((x, i, all) => all.findIndex(y => y.familyId === x.familyId) === i)
  const chosen: Exercise[] = []
  while (pool.length && chosen.length < setup.count) {
    const previous = chosen.at(-1)
    const index = !previous ? 0 : Math.max(0, pool.findIndex(x => x.primaryConceptId !== previous.primaryConceptId && x.type !== previous.type) >= 0
      ? pool.findIndex(x => x.primaryConceptId !== previous.primaryConceptId && x.type !== previous.type)
      : pool.findIndex(x => x.primaryConceptId !== previous.primaryConceptId) >= 0 ? pool.findIndex(x => x.primaryConceptId !== previous.primaryConceptId) : pool.findIndex(x => x.type !== previous.type))
    chosen.push(pool.splice(index, 1)[0])
  }
  return chosen
}

export function schedule(conceptId: string, observations: { sessionId: string; score: number | null; assisted: boolean; answerAware: boolean; receivedAt: string }[], intervals: number[], policyVersion: string): Review | null {
  let stage = -1, due: number | null = null
  const seen = new Set<string>()
  for (const o of observations.filter(x => x.score !== null && !x.answerAware).sort((a, b) => a.receivedAt.localeCompare(b.receivedAt) || a.sessionId.localeCompare(b.sessionId))) {
    if (seen.has(o.sessionId)) continue
    seen.add(o.sessionId)
    if (o.score === null || o.answerAware) continue
    const received = Date.parse(o.receivedAt)
    if (o.score === 0) stage = 0
    else if (!o.assisted && (due === null || received >= due)) stage = Math.min(stage + 1, intervals.length - 1)
    if (stage >= 0) due = received + intervals[stage] * 86400000
  }
  return due === null ? null : { conceptId, stage, dueAt: new Date(due).toISOString(), policyVersion }
}
