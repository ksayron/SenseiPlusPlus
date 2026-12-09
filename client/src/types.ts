export type { Concept, Difficulty } from '@sensei/web-contracts'
export type EvidenceSignal = 'SelfDeclaration' | 'ProfessionalExposure' | 'Explanation' | 'Scenario' | 'Recall' | 'ClientReportedAssessment'
export type EvidenceSource = 'Declaration' | 'Attempt' | 'FeedbackRevision' | 'CodeQuizAssessment'
export type Assistance = 'None' | 'HintUsed' | 'ReferenceReviewed' | 'SelfReviewed' | 'Unspecified'
export type EvidenceStatus = 'Active' | 'Disputed' | 'Superseded' | 'Withdrawn'

export interface EvidenceObservation {
  id: string
  ownerId: string
  conceptId: string
  aspect: string
  signalKind: EvidenceSignal
  sourceKind: EvidenceSource
  sourceId: string
  assistance: Assistance
  conditions: string
  status: EvidenceStatus
  observedAt: string
  versionToken: string
}

export interface UserAccount {
  id: string
  email: string
  displayName: string
  uiLocale: string
  answerLanguage: string
  timeZone: string
  createdAt: string
  versionToken: string
}

export interface ApiProblem {
  code?: string
  title?: string
  detail?: string
  status?: number
  traceId?: string
}

export interface PageEnvelope<T> {
  items: T[]
  nextCursor: string | null
}
