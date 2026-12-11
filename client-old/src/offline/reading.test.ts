import { expect, it } from 'vitest'
import { downloadedReadingMaterials } from './reading'
import type { Projection } from './types'

function fixture(): Pick<Projection, 'pack' | 'activity'> {
  return { pack: { topics: [
    { concept: { id: 'primary', key: 'primary', name: 'Primary', description: 'Primary concept' }, materialVersions: ['article'] },
    { concept: { id: 'additional', key: 'additional', name: 'Additional', description: 'Additional concept' }, materialVersions: ['article'] },
  ], materials: [{ id: 'article', conceptId: 'primary', locale: 'en', schemaVersion: 1, blocksJson: JSON.stringify([{ kind: 'heading', text: 'A downloaded article' }, { kind: 'paragraph', text: 'The original explanation.' }]) }], exercises: [], exerciseConcepts: [], roadmaps: [] }, activity: [] } as unknown as Pick<Projection, 'pack' | 'activity'>
}

it('keeps downloaded reading available without inventing server reading marks or estimates', () => {
  const result = downloadedReadingMaterials(fixture())[0]
  expect(result.title).toBe('A downloaded article')
  expect(result.concepts.map(concept => concept.id)).toEqual(['primary', 'additional'])
  expect(result.deviceOnly).toBe(true)
  expect(result.reading).toEqual({ lastOpenedAt: null, isRead: false, isBookmarked: false, blockIndex: 0, version: 0 })
  expect(result).not.toHaveProperty('estimate')
})

it('uses actual device view history without interpreting a view as a completed reading', () => {
  const value = fixture()
  value.activity = [{ id: 'view', kind: 'MaterialViewed', materialVersionId: 'article', receivedAt: '2026-12-03T09:00:00Z', sessionId: null, attemptId: null }]
  const result = downloadedReadingMaterials(value)[0]
  expect(result.reading.lastOpenedAt).toBe('2026-12-03T09:00:00Z')
  expect(result.reading.isRead).toBe(false)
})
