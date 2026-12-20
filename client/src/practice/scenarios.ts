import { request } from '../api'
export type HistoryRow = { id: string; scenarioKey: string; createdAt?: string; completedAt: string | null; version?: number; step?: number; correct?: boolean | null; assisted?: boolean }
export type ScenarioCard = {
  courseKey?: string; chapterKey?: string; conceptKey?: string; requiresCompiler?: boolean
  format?: 'code' | 'circuit' | 'procedure' | 'lesson' | 'lab'
  steps?: number; difficulty?: 'intro' | 'intermediate' | 'advanced'
  key: string; title: string; description: string; layout: string; codeAvailable: boolean; materialKey: string | null }
export type ScenarioArticle = { requiresCompiler?: boolean; conceptKey?: string; key: string; title: string; description: string; article: { kind: string; text: string }[]; sources: string[]; definitionHash: string; editorialState: string }
export type ScenarioAnswer = { choice?: string | null; edges?: string[]; ackAfterWrite?: boolean; deduplicate?: boolean; source?: string | null; jobId?: string | null }
export type StepState = { answer: ScenarioAnswer; help: number; submitted: boolean; correct: boolean | null; feedback: string | null; trace: string[] | null; experiments: number; experimentMask?: number }
export type ScenarioRun = {
  requiresCompiler?: boolean; conceptId?: string; conceptKey?: string
  breakdown?: { before: number | null; after: number | null; independent: number; assisted: number; replaced: boolean } | null
  summary?: { estimate: number | null; evidenceCount: number } | null
  incident?: { diagnosisCorrect: boolean; beforeWrite: string[]; afterWrite: string[] } | null
  failureReason?: string | null
  superseded?: boolean; id: string; scenarioKey: string; schemaVersion: number; definitionHash: string; title: string; locale: string; layout: string; step: number; stepCount: number; version: number; completed: boolean; current: { id: string; kind: string; phase: string; title: string; prompt: string; options: { id: string; text: string }[]; state: StepState } }
export type CodeJob = { id: string; state: string; passed: boolean | null; output: string; sourceHash: string; testVersion: string }
export const scenarioRequest = <T>(path: string, init?: RequestInit) => request<T>('/api/v1/practice' + path, init, true)
export const versionHeaders = (version: number) => ({ 'If-Match': `"${btoa('v1:' + version).replace(/=/g, '')}"` })

export const traceText: Record<string, string> = { invalid_connections: 'Check the connections before running.', delivered: 'Message delivered', acknowledged: 'Delivery acknowledged', consumer_stopped: 'Consumer stopped', effect_missing: 'Database effect missing', no_redelivery: 'No redelivery', redelivered: 'Message redelivered', effect_committed: 'Database transaction committed', duplicate_ignored: 'Duplicate ID ignored', effect_duplicated: 'Database effect applied twice' }

export const starterPolicy='new|new|new|return|new'

export const starterTicket='read|snapshot|split|repeat'

export const starterPrice='60|delete|blind'

export const starterTrace='stock|1|1|200'

export const starterRelease='latest|finished|any|always'

export const starterVolume='layer|app|file'

export const starterRollout='live|1|0'

export const starterDeadline='reset|0|local'

export const starterPipelineOrder="route|catch|log|execute|id"
