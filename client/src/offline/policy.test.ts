import policyVectors from '../../../shared/offline-policy-v1.json'
import { describe, expect, it } from 'vitest'
import { evaluate, schedule, versionNumber, versionToken } from './policy'
import type { Exercise } from './types'
import type { ExerciseType } from '../learning/contracts'

const vectors = policyVectors as { intervals: number[]; schedules: { name: string; observations: { session: number; score: number | null; assisted: boolean; answerAware: boolean; at: string }[]; stage: number | null; dueAt: string | null }[] }
describe('shared offline schedule policy', () => {
  for (const vector of vectors.schedules) it(vector.name, () => {
    const result = schedule('concept', vector.observations.map(x => ({ ...x, sessionId: String(x.session), receivedAt: x.at })), vectors.intervals, 'test')
    expect(result?.stage ?? null).toBe(vector.stage)
    expect(result?.dueAt ?? null).toBe(vector.dueAt ? new Date(vector.dueAt).toISOString() : null)
  })
  it('version tokens remain compatible with the API', () => { for (const version of [1, 2, 10, 12345]) expect(versionNumber(versionToken(version))).toBe(version) })
})
function exercise(type: ExerciseType, accepted: unknown[], multiple = false): Exercise {
  return { type, interactionJson: JSON.stringify({ choices: [{ id: 'a' }, { id: 'b' }], counterparts: [{ id: 'x' }, { id: 'y' }], multiple, oneToOne: true }), evaluationJson: JSON.stringify({ accepted }) } as Exercise
}
describe('local deterministic evaluator', () => {
  it('checks choices as sets and orderings as sequences', () => {
    expect(evaluate(exercise('MultipleChoice', [{ selected: ['a', 'b'] }], true), { selected: ['b', 'a'] })).toBe(1)
    expect(evaluate(exercise('Ordering', [{ selected: ['a', 'b'] }]), { selected: ['b', 'a'] })).toBe(0)
    expect(evaluate(exercise('Prediction', [{ selected: ['a'] }]), { selected: ['b'] })).toBe(0)
  })
  it('validates complete one-to-one matching', () => {
    const e = exercise('Matching', [{ selected: [], pairs: { a: 'x', b: 'y' } }])
    expect(evaluate(e, { selected: [], pairs: { b: 'y', a: 'x' } })).toBe(1)
    expect(() => evaluate(e, { selected: [], pairs: { a: 'x', b: 'x' } })).toThrow()
  })
  it('supports No issue and rejects malformed answers rather than scoring them', () => {
    expect(evaluate(exercise('BugSpotting', [{ selected: [], noIssue: true }]), { selected: [], noIssue: true })).toBe(1)
    expect(() => evaluate(exercise('MultipleChoice', [{ selected: ['a'] }]), { selected: ['a', 'a'] })).toThrow()
    expect(() => evaluate(exercise('Flashcard', []), { selected: [] })).toThrow()
  })
})
