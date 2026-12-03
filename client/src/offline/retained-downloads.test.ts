import { expect, it } from 'vitest'
import { downloadedSelection, project } from './runtime'
import { newWorkspace } from './store'
import type { Exercise, Manifest, Pack, PackContent } from './types'

const exercise = (id: string, topic: string): Exercise => ({ id, exerciseId: id, revision: 1, familyId: id, primaryConceptId: topic, materialVersionId: null, type: 'Prediction', locale: 'en', schemaVersion: 1, estimatedSeconds: 60, promptJson: '[]', interactionJson: '{"choices":[]}', hintsJson: '[]', evaluationJson: '{}', evaluatorVersion: 'binary-v1' })
function pack(digest: string, exercises: Exercise[]): Pack {
  const content: PackContent = { topics: [], exercises, materials: [], exerciseConcepts: [], roadmaps: [] }
  const manifest: Manifest = { packId: 'personal-library', version: digest, locale: 'en', schemaVersion: 1, minimumClientVersion: '0.1.0', policyVersion: 'selection-v1', reviewPolicyVersion: 'review-v1', reviewIntervals: [1, 3], size: 0, sha256: digest, exerciseVersions: exercises.map(x => x.id), materialVersions: [] }
  return { manifest, content: JSON.stringify(content) }
}
const setup = { count: 3, locale: 'en', feedbackPolicy: 'Immediate' as const, returnContext: '/learn' }

it('selects earlier entitled content after a fresh download and a live topic tombstone', () => {
  const value = newWorkspace({ id: 'owner', email: 'learner@example.test', displayName: 'Learner', uiLocale: 'en', answerLanguage: 'en', timeZone: 'UTC' })
  value.packs = [pack('earlier', [exercise('withdrawn-exercise', 'archived-topic')]), pack('fresh', [])]
  value.activePack = 'fresh'; value.server.deletedConceptIds = ['archived-topic']
  const projection = project(value)
  const result = downloadedSelection(value, projection, { ...setup, conceptId: 'archived-topic' })
  expect(result.digest).toBe('earlier')
  expect(result.chosen.map(x => x.id)).toEqual(['withdrawn-exercise'])
  expect(projection.pack.exercises.map(x => x.id)).toEqual(['withdrawn-exercise'])
})
it('never mixes exercise grants when the saved library contains disjoint snapshots', () => {
  const value = newWorkspace({ id: 'owner', email: 'learner@example.test', displayName: 'Learner', uiLocale: 'en', answerLanguage: 'en', timeZone: 'UTC' })
  value.packs = [pack('earlier', [exercise('earlier-only', 'topic')]), pack('fresh', [exercise('fresh-only', 'topic')])]
  value.activePack = 'fresh'
  const result = downloadedSelection(value, project(value), setup)
  expect(result.digest).toBe('fresh'); expect(result.chosen.map(x => x.id)).toEqual(['fresh-only'])
  value.activePack = 'earlier'
  expect(downloadedSelection(value, project(value), setup).chosen.map(x => x.id)).toEqual(['earlier-only'])
})
