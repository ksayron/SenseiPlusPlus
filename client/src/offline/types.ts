import type { Account } from '../auth/AccountContext'
import type { Concept } from '../types'
import type { Activity, Answer, ExerciseType, Goal, Item, Knowledge, RoadmapView, Session, Topic } from '../learning/contracts'

export type Assessment = 'Unfamiliar' | 'PartlyFamiliar' | 'Confident'
export type Preference = { conceptId: string; interested: boolean; selfAssessment: Assessment | null; assessmentVersion: number; interestVersion: number }
export type Review = { conceptId: string; stage: number; dueAt: string; policyVersion: string }
export type Exercise = {
  id: string; exerciseId: string; revision: number; familyId: string; primaryConceptId: string; materialVersionId: string | null
  type: ExerciseType; locale: string; schemaVersion: number; estimatedSeconds: number
  promptJson: string; interactionJson: string; hintsJson: string; evaluationJson: string; evaluatorVersion: string
}
export type Evaluation = { accepted: Answer[]; explanation: string; referenceAnswer: string }
export type PackContent = {
  topics: { concept: Concept & { version: number }; relations: Topic['relations']; materialVersions: string[]; availableFamilies: number }[]
  materials: { id: string; materialId?: string; conceptId: string; locale: string; schemaVersion: number; blocksJson: string }[]
  exercises: Exercise[]; exerciseConcepts: { exerciseVersionId: string; conceptId: string }[]
  roadmaps: { roadmap: RoadmapView['roadmap']; stages: RoadmapView['stages'][number]['stage'][] }[]
  assets?: { url: string; contentType: string; base64: string; sha256: string }[]
  materialTranslations?: { materialVersionId: string; translationGroup: string }[]
}
export type Manifest = {
  packId: string; version: string; locale: string; schemaVersion: number; minimumClientVersion: string
  policyVersion: string; reviewPolicyVersion: string; reviewIntervals: number[]; size: number; sha256: string
  exerciseVersions: string[]; materialVersions: string[]
}
export type Pack = { manifest: Manifest; content: string; downloadedAt?: string }
export type Snapshot = {
  sessions: Session[]; goals: Goal[]; roadmaps: RoadmapView[]; knowledge: Knowledge[]
  preferences: Preference[]; reviews: Review[]; activity: (Activity & { exerciseVersionId?: string; materialVersionId?: string })[]; deletedConceptIds: string[]
}
export type Receipt = { operationId: string; status: 'accepted' | 'rejected' | 'conflict' | 'deferred'; code?: string; outcomeId?: string; versionToken?: string }
export type Operation = {
  operationId: string; schemaVersion: number; deviceId: string; clientSequence: number; recordedAt: string
  kind: string; targetId: string; baseVersionToken: string | null; payload: Record<string, unknown>; dependsOn: string[]
  receipt?: Receipt
}
export type Workspace = {
  owner: string; account: Account; deviceId: string; sequence: number; enabled: boolean; activePack: string
  packs: Pack[]; server: Snapshot; operations: Operation[]; cursor: string | null; lastSync: string | null
  serverTime: string | null; localTimeAtSync: number; error: string; persistent: boolean
  assets: Record<string, { blob: Blob; sha256: string }>
  resolvedOperations?: Operation[]
  acknowledgedOperations?: Operation[]
}
export type Projection = Snapshot & { pack: PackContent; manifest: Manifest; provisional: boolean }
export type ItemAction = { action: string; itemId: string | null; command: { answer?: Answer | null; note?: string; rating?: string; previousAttemptId?: string; assistance?: string; attemptId?: string } }
export const emptySnapshot = (): Snapshot => ({ sessions: [], goals: [], roadmaps: [], knowledge: [], preferences: [], reviews: [], activity: [], deletedConceptIds: [] })
export type { Item }
