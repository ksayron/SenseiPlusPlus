import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { recoverDraft, sameAnswer, storeDraft } from './practiceDraft'
import type { ScenarioRun } from './scenarios'

const run = {
  id: 'one', version: 7, definitionHash: 'edition',
  current: { id: 'step', phase: 'learning', state: { answer: { source: 'original' } } },
} as ScenarioRun
const answer = { source: 'draft' }
const pending = { action: 'save', version: 7, body: '{"action":"save","operationId":"abc","answer":{"source":"draft"}}' }

it('matches server defaults without losing edits in source-only and graph steps', () => {
  const snapshot = { choice:null, source:'a2,a0,a1', ackAfterWrite:false, deduplicate:false }
  expect(sameAnswer({source:snapshot.source},snapshot)).toBe(true)
  expect(sameAnswer({source:'a0,a1,a2'},snapshot)).toBe(false)
  expect(sameAnswer({source:''},{source:null})).toBe(false)
  expect(sameAnswer({ackAfterWrite:true},{})).toBe(false)
  expect(sameAnswer({deduplicate:true},{})).toBe(false)
  expect(sameAnswer({edges:['a','b']},{edges:['b','a']})).toBe(false)
})

describe('practice tab recovery', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    const storage = new Map<string, string>()
    vi.stubGlobal('sessionStorage', {
      getItem: (key: string) => storage.get(key) ?? null,
      setItem: (key: string, value: string) => storage.set(key, value),
      removeItem: (key: string) => storage.delete(key),
    })
  })
  afterEach(() => {
    vi.unstubAllGlobals()
    vi.useRealTimers()
  })

  it('isolates runs and owners and expires the original operation after thirty minutes', () => {
    expect(storeDraft('learner', run, answer, pending)).toBe(true)
    expect(recoverDraft('someone', run)).toBeUndefined()
    expect(recoverDraft('learner', { ...run, id: 'two' })).toBeUndefined()
    vi.advanceTimersByTime(29 * 60_000)
    expect(recoverDraft('learner', run)).toEqual({ answer, pending, conflict: false })
    vi.advanceTimersByTime(60_000)
    expect(recoverDraft('learner', run)).toBeUndefined()
  })

  it('never replays across a definition, step, finalized case or server version change', () => {
    for (const changed of [
      { ...run, definitionHash: 'other' },
      { ...run, current: { ...run.current, id: 'other' } },
      { ...run, completed: true },
      { ...run, current: { ...run.current, phase: 'transfer', state: { ...run.current.state, submitted: true } } },
    ]) {
      storeDraft('learner', run, answer, pending)
      expect(recoverDraft('learner', changed)).toBeUndefined()
    }
    storeDraft('learner', run, answer, pending)
    const advanced = { ...run, version: 8 }
    expect(recoverDraft('learner', advanced)).toEqual({ answer, conflict: true })
    expect(recoverDraft('learner', { ...advanced, current: {
      ...run.current, state: { ...run.current.state, answer },
    } })).toBeUndefined()
    expect(recoverDraft('learner', run)).toBeUndefined()
  })

  it('requests navigation protection if tab storage cannot accept an edit', () => {
    vi.stubGlobal('sessionStorage', { setItem: () => { throw new Error('quota') } })
    expect(storeDraft('learner', run, answer, pending)).toBe(false)
    expect(recoverDraft('learner', run)).toBeUndefined()
  })
})
