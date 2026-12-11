import { describe, expect, it } from 'vitest'
import { retireWorkspace } from './retirement'
import { emptySnapshot, type Workspace, type Pack, type Operation } from './types'

describe('explicit curriculum retirement', () => {
  it('removes retired downloads and dependent work while preserving unrelated input', () => {
    const pack = (id: string, concept: string): Pack => ({ manifest: { sha256: id } as Pack['manifest'], content: JSON.stringify({ topics: [{ concept: { id: concept } }], exercises: [{ id: `${concept}-exercise`, primaryConceptId: concept }], materials: [{ id: `${concept}-material`, conceptId: concept }], exerciseConcepts: [], roadmaps: [] }) })
    const operation = (id: string, targetId: string, dependsOn: string[] = []): Operation => ({ operationId: id, targetId, dependsOn, schemaVersion: 1, deviceId: 'device', clientSequence: 1, recordedAt: '2026-12-02T12:00:00Z', kind: 'material.view', baseVersionToken: null, payload: { note: 'Keep this input' } })
    const unrelated = operation('keep', 'other-exercise')
    const value = { owner: 'owner', enabled: true, packs: [pack('old', 'retired'), pack('new', 'other')], activePack: 'old', server: emptySnapshot(), operations: [operation('old-op', 'retired-exercise'), operation('dependent', 'new-id', ['old-op']), unrelated], acknowledgedOperations: [operation('ack', 'retired-material')], cursor: 'previous', error: '' } as Workspace
    expect(retireWorkspace(value, ['retired'])).toBe(true)
    expect(value.packs.map(p => p.manifest.sha256)).toEqual(['new'])
    expect(value.activePack).toBe('new')
    expect(value.operations).toEqual([unrelated])
    expect(value.acknowledgedOperations).toEqual([])
    expect(value.owner).toBe('owner')
    expect(value.server.deletedConceptIds).toContain('retired')
    expect(retireWorkspace(value, ['retired'])).toBe(false)
  })
})
