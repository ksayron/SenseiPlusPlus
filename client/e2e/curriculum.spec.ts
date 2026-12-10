import { expect, test } from '@playwright/test'
import { learner } from './learner-fixture'

// The old quiz renderer and session setup were deliberately retired. An old client
// must receive an explicit migration response rather than create hidden attempts.
for (const [method, path] of [
  ['POST', '/api/v1/learning/session-previews'],
  ['POST', '/api/v1/learning/sessions'],
  ['PATCH', '/api/v1/learning/sessions/00000000-0000-0000-0000-000000000001'],
  ['POST', '/api/v1/sync/push'],
]) test(`retired ${method} ${path} directs an authenticated client to Practice`, async ({ page }) => {
  const headers = await learner(page)
  const response = await page.request.fetch(path, { method, headers, data: {} })
  expect(response.status()).toBe(410)
  expect(await response.json()).toMatchObject({ code: 'practice_schema_retired', practiceUrl: '/practice' })
})
