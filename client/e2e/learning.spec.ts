import { expect, test } from '@playwright/test'
import { learner } from './learner-fixture'

test('the catalogue requires an authenticated account; legacy topic links open Materials', async ({ page }) => {
  expect((await page.request.get('/api/v1/learning/reading-catalogue')).status()).toBe(401)
  await learner(page)
  const response = await page.request.get('/api/v1/learning/reading-catalogue')
  await expect(response).toBeOK()
  expect(await response.json()).toMatchObject({ topics: expect.any(Array), materials: expect.any(Array) })
  await page.goto('/learn/topics')
  await expect(page).toHaveURL(/\/learn\/materials$/)
  await expect(page.getByRole('searchbox')).toBeVisible()
})

test('the current Practice preview exposes its article without a model call', async ({ page }) => {
  await learner(page)
  await page.goto('/practice/scenarios/message-ack')
  await expect(page.getByRole('heading', { name: 'Acknowledgements and redelivery', exact: true })).toBeVisible()
  await expect(page.locator('.scenario-reading')).toContainText('Publisher confirms')
  await expect(page.getByRole('button', { name: 'Start exercise', exact: true })).toBeEnabled()
  // Owned runs and persistence require an active scenario concept; covered by PracticeScenarioIntegrationTests.
  expect((await page.request.get('/api/v1/practice/runs/00000000-0000-0000-0000-000000000001')).status()).toBe(404)
})
