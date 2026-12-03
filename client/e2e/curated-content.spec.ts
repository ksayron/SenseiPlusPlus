import { test, expect } from '@playwright/test'
import { execFileSync } from 'node:child_process'
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { dirname, resolve } from 'node:path'
import { randomUUID } from 'node:crypto'
import { fileURLToPath } from 'node:url'

const api = '/api/v1'
const root = fileURLToPath(new URL('../../', import.meta.url))
const key = 'browser-pack-' + randomUUID().replaceAll('-', '')

test.beforeAll(async ({ request }, info) => {
  expect((await request.get('/health')).ok()).toBeTruthy()
  if (!process.env.ConnectionStrings__Sensei) throw new Error('Curated-content browser tests require an explicit disposable database connection.')
  const definition = JSON.parse(readFileSync(resolve(root, 'backend/src/Modules/Learning/Sensei.Modules.Learning.Application/Content/dotnet-background-scopes.v1.json'), 'utf8'))
  definition.key = key
  definition.conceptKey = key
  const manifest = info.outputPath('fixture-pack.json')
  mkdirSync(dirname(manifest), { recursive: true })
  writeFileSync(manifest, JSON.stringify(definition))
  const host = resolve(root, 'backend/src/Sensei.Host/bin/Release/net10.0/Sensei.Host.dll')
  const command = (action: string, ...args: string[]) => execFileSync('dotnet', [host, '--learning-content=' + action, '--definition=' + manifest, ...args], {
    encoding: 'utf8',
    env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Testing', DOTNET_ENVIRONMENT: 'Testing', Database__SeedDevelopmentOwner: 'false' },
  })
  const digest = command('validate').match(/Digest: ([A-F0-9]{64})/)?.[1]
  if (!digest) throw new Error('The fixture definition did not validate.')
  command('install')
  // Synthetic fixture review in a disposable test database; never approval of the bundled production key.
  command('review', '--digest=' + digest, '--reviewer=Synthetic browser fixture', '--notes=Automated acceptance fixture only; no human review is asserted.')
  command('publish', '--digest=' + digest)
})

test('published lesson renders and explanation stays an ungraded, version-pinned self-review', async ({ page, request }, info) => {
  const errors: string[] = []
  page.on('pageerror', error => errors.push(error.message))
  const csrf = await (await request.get(api + '/auth/csrf')).json()
  const registered = await request.post(api + '/auth/register', {
    headers: { 'X-CSRF-Token': csrf.token },
    data: { email: `pack-${randomUUID()}@example.test`, password: 'Browser-Test-Password1!', displayName: 'Content browser fixture', uiLocale: 'en', answerLanguage: 'en', timeZone: 'UTC' },
  })
  expect(registered.ok()).toBeTruthy()
  const account = await registered.json()
  const token = (await (await request.get(api + '/auth/csrf')).json()).token
  const headers = { 'X-CSRF-Token': token, 'X-Expected-Owner': account.id }
  await page.context().addCookies((await request.storageState()).cookies)
  const topicsResponse = await request.get(api + '/learning/topics?limit=100&search=' + key)
  await expect(topicsResponse).toBeOK()
  const topics = (await topicsResponse.json()).items
  const topic = topics.find((item: { concept: { key: string } }) => item.concept.key === key)
  expect(topic).toBeTruthy()
  await page.goto(`/learn/topics/${topic.concept.id}?section=material`)
  await expect(page.getByRole('heading', { name: 'One unit, one owned scope', exact: true })).toBeVisible()
  await expect(page.getByRole('link', { name: 'EF Core DbContext lifetime and threading', exact: true })).toHaveAttribute('href', /learn\.microsoft\.com/)
  await expect(page.getByText('Content language:', { exact: false })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.screenshot({ path: info.outputPath('published-lesson.png'), fullPage: true })
  const setup = { count: 5, conceptId: topic.concept.id, locale: 'en', feedbackPolicy: 'Immediate', returnContext: '/learn' }
  const preview = await request.post(api + '/learning/session-previews', { headers, data: setup })
  expect(preview.ok()).toBeTruthy()
  expect((await preview.json()).actualCount).toBe(4)
  const started = await request.post(api + '/learning/sessions', { headers, data: { operationId: randomUUID(), setup: { ...setup, count: 3, types: ['Flashcard'] } } })
  expect(started.ok()).toBeTruthy()
  const session = (await started.json()).session
  await page.goto('/learn/sessions/' + session.id)
  await page.getByLabel('Your reasoning — saved, not automatically assessed', { exact: true }).fill('The worker owns a per-unit scope and awaits the job before disposing it.')
  await page.getByRole('button', { name: 'Reveal answer', exact: true }).click()
  await expect(page.getByText('Self-check: the worker uses a scope factory;', { exact: false })).toBeVisible()
  await page.getByRole('button', { name: 'Recalled', exact: true }).click()
  await expect(page.getByRole('region', { name: 'Saved feedback' })).toBeVisible()
  const saved = await (await request.get(`${api}/learning/sessions/${session.id}`)).json()
  const feedback = saved.items[0].feedback[0]
  expect(feedback.score).toBeNull()
  expect(feedback.selfReview).toBe('Recalled')
  expect(feedback.note).toContain('per-unit scope')
  const rubric = await request.get(`${api}/learning/attempts/${feedback.attemptId}/rubric`)
  expect(rubric.ok()).toBeTruthy()
  expect((await rubric.json()).rubricVersionId).toBe(feedback.rubricVersionId)
  await page.screenshot({ path: info.outputPath('saved-self-review.png'), fullPage: true })
  expect(errors).toEqual([])
})
