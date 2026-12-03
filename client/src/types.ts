export type Difficulty = 'Beginner' | 'Intermediate' | 'Advanced'
export type EvidenceSignal = 'SelfDeclaration' | 'ProfessionalExposure' | 'Explanation' | 'Scenario' | 'Recall' | 'ClientReportedAssessment'
export type EvidenceSource = 'Declaration' | 'Attempt' | 'FeedbackRevision' | 'CodeQuizAssessment'
export type Assistance = 'None' | 'HintUsed' | 'ReferenceReviewed' | 'SelfReviewed' | 'Unspecified'
export type EvidenceStatus = 'Active' | 'Disputed' | 'Superseded' | 'Withdrawn'

export interface Concept {
  id: string
  key: string
  name: string
  description: string
  locale: string
  difficulty: Difficulty
  isActive: boolean
  createdAt: string
  versionToken: string
}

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
