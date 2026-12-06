import { request } from '../api'
export type ScenarioCard = { key: string; title: string; description: string; layout: string; codeAvailable: boolean; materialKey: string | null }
export type ScenarioArticle = { key: string; title: string; description: string; article: { kind: string; text: string }[]; sources: string[]; definitionHash: string; editorialState: string }
export type ScenarioAnswer = { choice?: string | null; edges?: string[]; ackAfterWrite?: boolean; deduplicate?: boolean; source?: string | null; jobId?: string | null }
export type StepState = { answer: ScenarioAnswer; help: number; submitted: boolean; correct: boolean | null; feedback: string | null; trace: string[] | null; experiments: number }
export type ScenarioRun = { id: string; scenarioKey: string; schemaVersion: number; definitionHash: string; title: string; locale: string; layout: string; step: number; stepCount: number; version: number; completed: boolean; current: { id: string; kind: string; phase: string; title: string; prompt: string; options: { id: string; text: string }[]; state: StepState } }
export type CodeJob = { id: string; state: string; passed: boolean | null; output: string; sourceHash: string; testVersion: string }
export const scenarioRequest = <T>(path: string, init?: RequestInit) => request<T>('/api/v1/practice' + path, init, true)
export const versionHeaders = (version: number) => ({ 'If-Match': `"${btoa('v1:' + version).replace(/=/g, '')}"` })

export const traceText: Record<string, string> = { invalid_connections: 'Check the connections before running.', delivered: 'Message delivered', acknowledged: 'Delivery acknowledged', consumer_stopped: 'Consumer stopped', effect_missing: 'Database effect missing', no_redelivery: 'No redelivery', redelivered: 'Message redelivered', effect_committed: 'Database transaction committed', duplicate_ignored: 'Duplicate ID ignored', effect_duplicated: 'Database effect applied twice' }
