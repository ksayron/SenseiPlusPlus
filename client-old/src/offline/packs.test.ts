import { expect, it } from 'vitest'
import { sha256, verifyPack } from './sync'
import type { Pack } from './types'

async function pack(): Promise<Pack> {
  const content = JSON.stringify({ topics: [], exercises: [], materials: [], exerciseConcepts: [], roadmaps: [], assets: [] })
  const bytes = new TextEncoder().encode(content), digest = await sha256(bytes)
  return { content, manifest: { packId: 'test', version: digest, locale: 'en', schemaVersion: 1, minimumClientVersion: '0.1.0', policyVersion: 'selection-v1-variants', reviewPolicyVersion: 'review-v1:1-3-7-14-30', reviewIntervals: [1, 3, 7, 14, 30], size: bytes.length, sha256: digest, exerciseVersions: [], materialVersions: [] } }
}
it('verifies byte length and checksum before activating a pack', async () => {
  const value = await pack()
  expect((await verifyPack(value)).exercises).toEqual([])
  await expect(verifyPack({ ...value, content: value.content.replace('topics', 'broken') })).rejects.toThrow('verification failed')
})
it('rejects incomplete manifests and unsupported policies', async () => {
  const value = await pack()
  await expect(verifyPack({ ...value, manifest: { ...value.manifest, exerciseVersions: ['missing'] } })).rejects.toThrow('incomplete')
  await expect(verifyPack({ ...value, manifest: { ...value.manifest, schemaVersion: 2 } })).rejects.toThrow('supported application')
  await expect(verifyPack({ ...value, manifest: { ...value.manifest, reviewIntervals: [3, 1] } })).rejects.toThrow('supported application')
})
