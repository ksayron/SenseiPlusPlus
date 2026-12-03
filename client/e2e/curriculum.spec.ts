import { test, expect } from '@playwright/test'
import { execFileSync } from 'node:child_process'
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { dirname, resolve } from 'node:path'
import { randomUUID } from 'node:crypto'
import { fileURLToPath } from 'node:url'

const root = fileURLToPath(new URL('../../', import.meta.url))
const contentRoot = resolve(root, 'backend/src/Modules/Learning/Sensei.Modules.Learning.Application/Content/Curriculum')
const prefix = 'browser-cse-' + randomUUID().slice(0, 8) + '-'
const examples = [
  { key: 'first-program', answer: 'Hello, Sensei! followed by I changed the program.' },
  { key: 'expressions-values', answer: '10' },
  { key: 'decisions-loops', answer: '3' },
  { key: 'methods-results', answer: '13' },
  { key: 'values-null', answer: '2' },
  { key: 'async-cancellation', answer: '8' },
  { key: 'messaging-idempotency', answer: 'The business effect can be applied twice.' },
  { key: 'system-design-capstone', answer: '2 MB/s' },
] as const

test.beforeAll(async ({ request }, info) => {
  test.setTimeout(180_000)
  expect((await request.get('/health')).ok()).toBeTruthy()
  if (!process.env.ConnectionStrings__Sensei) throw new Error('Curriculum browser tests require an explicit disposable database connection.')
  const catalog = JSON.parse(readFileSync(resolve(contentRoot, 'catalog.v2.json'), 'utf8'))
  for (const example of examples) {
    const stage = catalog.stages.find((s: { packKey: string }) => s.packKey === 'cse-' + example.key)
    const definition = JSON.parse(readFileSync(resolve(contentRoot, `cse-${example.key}.v${stage.revision}.json`), 'utf8'))
    definition.key = prefix + example.key
    definition.conceptKey = prefix + example.key
    const manifest = info.outputPath(example.key + '.json')
    mkdirSync(dirname(manifest), { recursive: true })
    writeFileSync(manifest, JSON.stringify(definition))
    const command = (action: string, ...args: string[]) => execFileSync('dotnet', [resolve(root, 'backend/src/Sensei.Host/bin/Release/net10.0/Sensei.Host.dll'), '--learning-content=' + action, '--definition=' + manifest, ...args], {
      encoding: 'utf8', env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Testing', DOTNET_ENVIRONMENT: 'Testing', Database__SeedDevelopmentOwner: 'false' },
    })
    const digest = command('validate').match(/Digest: ([A-F0-9]{64})/)?.[1]
    if (!digest) throw new Error('Invalid authored curriculum fixture.')
    command('install')
    // Only renamed synthetic copies in the disposable database; original packs stay Draft.
    command('review', '--digest=' + digest, '--reviewer=Synthetic curriculum browser fixture', '--notes=Fixture-only review for rendering and player acceptance; no human approval is asserted.')
    command('publish', '--digest=' + digest)
  }
})

for (const example of examples) {
  test(`${example.key} lesson renders and its objective answer survives reload`, async ({ page, request }, info) => {
    const csrf = (await (await request.get('/api/v1/auth/csrf')).json()).token
    const registration = await request.post('/api/v1/auth/register', { headers: { 'X-CSRF-Token': csrf }, data: {
      email: `curriculum-${randomUUID()}@example.test`, password: 'Curriculum-Test-Password1!', displayName: 'Curriculum learner', uiLocale: 'en', answerLanguage: 'en', timeZone: 'UTC',
    } })
    expect(registration.ok()).toBeTruthy()
    const account = await registration.json()
    await page.context().addCookies((await request.storageState()).cookies)
    const topicsResponse = await request.get('/api/v1/learning/topics?limit=100&search=' + encodeURIComponent(prefix))
    await expect(topicsResponse).toBeOK()
    const topics = (await topicsResponse.json()).items
    const topic = topics.find((t: { concept: { key: string } }) => t.concept.key === prefix + example.key)
    expect(topic).toBeTruthy()
    await page.goto(`/learn/topics/${topic.concept.id}?section=material`)
    const title = page.getByRole('heading', { level: 1 })
    await expect(title).toHaveCount(1)
    await expect(title).toContainText(topic.concept.name)
    if (info.project.name === 'narrow') {
      const box = await title.boundingBox()
      expect(box!.y).toBeLessThan(page.viewportSize()!.height * 0.65)
      await expect(page.getByRole('button', { name: 'Workspace navigation', exact: true })).toHaveAttribute('aria-expanded', 'false')
    }
    await expect(page.getByRole('heading', { name: 'What you will be able to do', exact: true })).toBeVisible()
    await expect(page.getByRole('heading', { name: 'Try it beyond the quiz', exact: true })).toBeVisible()
    if (example.key !== 'system-design-capstone')
      await expect(page.getByRole('heading', { name: 'Check your work', exact: true })).toBeVisible()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: info.outputPath(example.key + '-lesson.png'), fullPage: true })
    const token = (await (await request.get('/api/v1/auth/csrf')).json()).token
    const start = await request.post('/api/v1/learning/sessions', { headers: { 'X-CSRF-Token': token, 'X-Expected-Owner': account.id }, data: {
      operationId: randomUUID(), setup: { count: 3, conceptId: topic.concept.id, types: ['Prediction'], locale: 'en', feedbackPolicy: 'Immediate', returnContext: '/learn' },
    } })
    expect(start.ok()).toBeTruthy()
    const session = (await start.json()).session
    await page.goto('/learn/sessions/' + session.id)
    await page.getByLabel(example.answer, { exact: true }).check()
    await page.getByRole('button', { name: 'Submit answer', exact: true }).click()
    await expect(page.getByRole('heading', { name: 'Correct', exact: true })).toBeVisible()
    await page.reload()
    await expect(page.getByRole('region', { name: 'Saved feedback' })).toBeVisible()
    await page.screenshot({ path: info.outputPath(example.key + '-feedback.png'), fullPage: true })
  })
}

test('a wrong answer and an answer-aware correction retain their separate history', async ({ page, request }, info) => {
  const csrf = (await (await request.get('/api/v1/auth/csrf')).json()).token
  const registration = await request.post('/api/v1/auth/register', { headers: { 'X-CSRF-Token': csrf }, data: {
    email: `curriculum-retry-${randomUUID()}@example.test`, password: 'Curriculum-Test-Password1!', displayName: 'New beginner', uiLocale: 'en', answerLanguage: 'en', timeZone: 'UTC',
  } })
  expect(registration.ok()).toBeTruthy()
  const account = await registration.json()
  await page.context().addCookies((await request.storageState()).cookies)
  const topicsResponse = await request.get('/api/v1/learning/topics?limit=100&search=' + encodeURIComponent(prefix))
  await expect(topicsResponse).toBeOK()
  const topics = (await topicsResponse.json()).items
  const topic = topics.find((t: { concept: { key: string } }) => t.concept.key === prefix + 'expressions-values')
  const token = (await (await request.get('/api/v1/auth/csrf')).json()).token
  const start = await request.post('/api/v1/learning/sessions', { headers: { 'X-CSRF-Token': token, 'X-Expected-Owner': account.id }, data: {
    operationId: randomUUID(), setup: { count: 3, conceptId: topic.concept.id, types: ['Prediction'], locale: 'en', feedbackPolicy: 'Immediate', returnContext: '/learn' },
  } })
  expect(start.ok()).toBeTruthy()
  const session = (await start.json()).session
  await page.goto('/learn/sessions/' + session.id)
  await page.getByLabel('7', { exact: true }).check()
  await page.getByRole('button', { name: 'Submit answer', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Incorrect', exact: true })).toBeVisible()
  await expect(page.getByText('Assignment stores 5 in count;', { exact: false })).toBeVisible()
  await page.getByRole('button', { name: 'Practice again after seeing answer', exact: true }).click()
  await page.getByLabel('10', { exact: true }).check()
  await page.getByRole('button', { name: 'Submit answer-aware retry', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Correct', exact: true })).toBeVisible()
  await page.reload()
  const saved = await (await request.get(`/api/v1/learning/sessions/${session.id}`)).json()
  expect(saved.items[0].feedback.map((f: { score: number; answerAware: boolean }) => [f.score, f.answerAware])).toEqual([[0, false], [1, true]])
  await expect(page.getByRole('heading', { name: 'Incorrect', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Correct', exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Continue', exact: true }).click()
  await expect(page).toHaveURL(`/learn/sessions/${session.id}/summary`)
  await page.reload()
  const knowledge = await (await request.get(`/api/v1/evidence/knowledge/${topic.concept.id}`)).json()
  expect(knowledge.correctness).toBe(0)
  await page.screenshot({ path: info.outputPath('wrong-answer-correction-summary.png'), fullPage: true })
})
