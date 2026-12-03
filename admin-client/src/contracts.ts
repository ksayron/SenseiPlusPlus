import type { Block, Choice, Answer, ExerciseType } from '../../client/src/learning/contracts'
import type { Concept } from '../../client/src/types'
export type { Block, Choice, Answer, ExerciseType, Concept }
export type Role = 'Learner' | 'Editor' | 'Admin'
export interface StaffSession { account: { id: string; email: string; displayName: string }; role: 'Editor' | 'Admin' }
export interface Reference { key: string; title: string; url: string; section: string; sourceVersion: string; checkedOn: string; summary: string }
export interface Criterion { key: string; expectation: string; referenceKeys: string[] }
export interface Scenario {
  key: string; family: string; title: string; type: ExerciseType; prompt: Block[]
  interaction: { choices: Choice[]; counterparts?: Choice[]; multiple: boolean; oneToOne: boolean }
  evaluation: { accepted: Answer[]; explanation: string; referenceAnswer: string }
  hints: string[]; rubric: { criteria: Criterion[]; acceptedAlternatives: string[]; misconceptions: string[] }; estimatedSeconds: number
}
export interface Definition {
  key: string; revision: number; title: string; locale: string; conceptKey: string; conceptName: string
  description: string; difficulty: Concept['difficulty']; lesson: Block[]; references: Reference[]; scenarios: Scenario[]
}
export interface Draft { id: string; definition: Definition; publishedPackId: string | null; updatedAt: string; versionToken: string }
export interface DraftSummary { id: string; key: string; revision: number; title: string; conceptKey: string; locale: string; publishedPackId: string | null; updatedAt: string; versionToken: string }
export interface Pack { id: string; key: string; revision: number; title: string; locale: string; conceptId: string; state: 'Draft' | 'Reviewed' | 'Published'; withdrawn: boolean; createdAt: string; publishedAt: string | null; versionToken: string }
export interface Relation { id: string; sourceId: string; targetId: string; kind: 'PartOf' | 'Prerequisite' | 'RelatedTo' }
export interface Usage { topics: { id: string; name: string }[]; materials: number; exercises: number; sessions: number; relatedTopics: { id: string; name: string }[] }
export interface Validation { valid: boolean; errors: string[]; digest: string }
export interface User { id: string; email: string; displayName: string; createdAt: string; role: Role; suspended: boolean; banned: boolean; banUntil: string | null; reason: string; versionToken: string }
export interface AccessInput { role: Role; suspended: boolean; banned: boolean; banUntil: string | null; reason: string; revokeSessions?: boolean }
export interface Audit { id: string; actorId: string; actor: string; scope: 'Content' | 'UserAccess'; action: string; targetType: string; targetId: string; target: string; details: string; recordedAt: string }
export interface Dashboard {
  period: { from: string; to: string; timeZone: string; activityTime: string; topicId: string | null }
  users: { scope: string; registered: number; new: number; currentlyBanned: number; suspended: number }
  learning: { activeLearners: number; started: number; completed: number; endedEarly: number; materialViews: number; objectiveAttempts: number; correctObjective: number; objectiveAccuracy: number | null; unassistedAttempts: number; unassistedCorrect: number; unassistedAccuracy: number | null; assistedAttempts: number; answerAwareRetries: number; selfReviews: number; hintUses: number }
  content: { activeTopics: number; archivedTopics: number; drafts: number; publishedRevisions: number; withdrawnRevisions: number }
  coverage: { adminHistoryFrom: string | null; undatedHistoricalCompletions: number; note: string }
  series: { date: string; started: number; completed: number; activeLearners: number }[]
  topics: { id: string; name: string; sessions: number; items: number }[]
  materials: { id: string; title: string; views: number }[]
}
export const formats: ExerciseType[] = ['Flashcard', 'Prediction', 'MultipleChoice', 'Ordering', 'Matching', 'BugSpotting']
export function newScenario(index: number, type: ExerciseType = 'MultipleChoice'): Scenario {
  const choices = type === 'Flashcard' ? [] : [{ id: 'a', text: '' }, { id: 'b', text: '' }]
  return { key: `exercise-${index}`, family: `family-${index}`, title: '', type, prompt: [{ kind: 'paragraph', text: '' }],
    interaction: { choices, ...(type === 'Matching' ? { counterparts: [{ id: 'x', text: '' }, { id: 'y', text: '' }] } : {}), multiple: false, oneToOne: true },
    evaluation: { accepted: type === 'Flashcard' ? [] : [type === 'Matching' ? { selected: [], pairs: { a: 'x', b: 'y' } } : { selected: type === 'Ordering' ? ['a', 'b'] : ['a'] }], explanation: '', referenceAnswer: '' },
    hints: [''], rubric: { criteria: [{ key: 'criterion-1', expectation: '', referenceKeys: ['source'] }], acceptedAlternatives: [], misconceptions: [] }, estimatedSeconds: 90 }
}
export function changeFormat(scenario: Scenario, type: ExerciseType): Scenario {
  if (scenario.type === type) return scenario
  const choices = scenario.interaction.choices.length ? scenario.interaction.choices : newScenario(1).interaction.choices
  const counterparts = scenario.interaction.counterparts?.length ? scenario.interaction.counterparts : choices.map((_, i) => ({ id: `match-${i + 1}`, text: '' }))
  const accepted: Answer[] = type === 'Flashcard' ? [] : [type === 'Matching'
    ? { selected: [], pairs: Object.fromEntries(choices.map((c, i) => [c.id, counterparts[i]?.id ?? ''])) }
    : { selected: type === 'Ordering' ? choices.map(c => c.id) : [choices[0].id] }]
  return { ...scenario, type, interaction: { ...scenario.interaction, choices, counterparts, multiple: false }, evaluation: { ...scenario.evaluation, accepted } }
}
