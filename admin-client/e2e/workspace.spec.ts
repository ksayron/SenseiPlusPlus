import { test, expect, type Page } from '@playwright/test'
import { newScenario, formats, type Definition, type Dashboard } from '../src/contracts'

const account = { id: 'staff-1', email: 'editor@example.test', displayName: 'Alex Morgan' }
const topic = { id: 'topic-1', key: 'async-await', name: 'Asynchronous programming', description: 'Understand tasks, cancellation, and asynchronous control flow.', locale: 'en', difficulty: 'Intermediate', isActive: true, versionToken: 'v1', createdAt: '2026-11-01T12:00:00Z' }
const definition: Definition = { key: 'task-lifetimes', revision: 2, title: 'Task lifetimes and cancellation', conceptKey: topic.key, conceptName: topic.name, locale: 'en', difficulty: 'Intermediate', description: 'Practice cancellation and observe how asynchronous tasks complete.', lesson: [{ kind: 'heading', text: 'Give every task a clear lifetime' }, { kind: 'paragraph', text: 'Cancellation is cooperative. Pass the token to each operation, and observe completion before releasing resources.' }, { kind: 'code', language: 'csharp', text: 'await ProcessAsync(cancellationToken);' }], references: [{ key: 'source', title: 'Task cancellation', url: 'https://learn.microsoft.com/dotnet/standard/parallel-programming/task-cancellation', section: 'Cancellation', sourceVersion: '.NET 10', checkedOn: '2026-11-01', summary: 'Task cancellation is a cooperative protocol.' }], scenarios: formats.map((format, i) => ({ ...newScenario(i + 1, format), title: `${format} practice`, prompt: [{ kind: 'paragraph', text: 'Which operation observes cancellation?' }], interaction: { choices: format === 'Flashcard' ? [] : [{ id: 'a', text: 'Pass the token' }, { id: 'b', text: 'Ignore the token' }], ...(format === 'Matching' ? { counterparts: [{ id: 'x', text: 'Cooperative' }, { id: 'y', text: 'Unobserved' }] } : {}), multiple: false, oneToOne: true }, evaluation: { ...newScenario(i + 1, format).evaluation, explanation: 'Cancellation must be observed by the operation.', referenceAnswer: 'Pass the cancellation token.' }, hints: ['Check the operation arguments.'] })) }
const draft = { id: 'draft-1', definition, publishedPackId: null, updatedAt: '2026-11-28T10:20:00Z', versionToken: 'v1' }
const pack = { id: 'pack-1', key: definition.key, revision: 1, title: definition.title, locale: 'en', conceptId: topic.id, state: 'Published', withdrawn: false, versionToken: 'v1', createdAt: '2026-11-01T12:00:00Z', publishedAt: '2026-11-02T12:00:00Z' }
const usage = { topics: [{ id: topic.id, name: topic.name }], materials: 1, exercises: 6, sessions: 24, relatedTopics: [] }
const user = { id: 'learner-1', email: 'learner@example.test', displayName: 'Taylor Smith', role: 'Learner', suspended: false, banned: false, banUntil: null, reason: '', versionToken: 'v1', createdAt: '2026-11-05T12:00:00Z' }
const report: Dashboard = { period: { from: '2026-11-01', to: '2026-11-29', topicId: null, timeZone: 'UTC', activityTime: 'Server receipt time' }, users: { scope: 'Platform', registered: 128, new: 14, currentlyBanned: 2, suspended: 1 }, learning: { activeLearners: 63, started: 214, completed: 172, endedEarly: 12, materialViews: 340, objectiveAttempts: 812, correctObjective: 624, objectiveAccuracy: 624 / 812, unassistedAttempts: 640, unassistedCorrect: 462, unassistedAccuracy: 462 / 640, assistedAttempts: 172, answerAwareRetries: 46, selfReviews: 83, hintUses: 212 }, content: { activeTopics: 23, archivedTopics: 2, drafts: 4, publishedRevisions: 28, withdrawnRevisions: 3 }, coverage: { adminHistoryFrom: '2026-11-01', undatedHistoricalCompletions: 7, note: '' }, series: Array.from({ length: 29 }, (_, i) => ({ date: `2026-11-${String(i + 1).padStart(2, '0')}`, started: [3, 5, 8, 6, 10, 7, 5][i % 7], completed: [2, 3, 5, 4, 7, 5, 3][i % 7], activeLearners: 9 })), topics: [{ id: topic.id, name: topic.name, sessions: 82, items: 246 }, { id: 'topic-2', name: 'Collections and generics', sessions: 61, items: 183 }], materials: [{ id: 'material-1', title: definition.title, views: 128 }] }

async function fixture(page: Page, role = 'Admin') {
  const writes: { path: string; body: Record<string, unknown>; headers: Record<string, string> }[] = []
  await page.route('**/api/**', async route => {
    const request = route.request(), path = new URL(request.url()).pathname.replace(/\/$/, '')
    if (!['GET', 'HEAD'].includes(request.method())) writes.push({ path, body: request.postDataJSON() ?? {}, headers: request.headers() })
    if (path === '/api/v1/auth/me') return route.fulfill({ json: account })
    if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'test-csrf' } })
    if (path === '/api/v1/admin/session') return route.fulfill(role === 'Learner' ? { status: 403, json: { detail: 'Forbidden' } } : { json: { account, role } })
    if (path === '/api/v1/admin/analytics') return route.fulfill({ json: report })
    if (path.endsWith('/usage')) return route.fulfill({ json: usage })
    if (path === '/api/v1/admin/relations') return route.fulfill({ json: [] })
    if (path === '/api/v1/admin/drafts/draft-1') return route.fulfill({ json: draft })
    if (path === '/api/v1/admin/drafts/draft-1/validation') return route.fulfill({ json: { valid: true, errors: [], digest: 'checked-digest' } })
    if (path === '/api/v1/admin/drafts/draft-1/publish') return route.fulfill({ json: { ...draft, publishedPackId: pack.id, versionToken: 'v2' } })
    if (path === '/api/v1/admin/users/learner-1/access') return route.fulfill({ json: { ...user, ...request.postDataJSON(), versionToken: 'v2' } })
    if (path.endsWith('/withdraw')) return route.fulfill({ json: { ...pack, withdrawn: true, versionToken: 'v2' } })
    const lists: Record<string, unknown[]> = {
      '/api/v1/admin/topics': [topic], '/api/v1/admin/packs': [pack], '/api/v1/admin/drafts': [{ ...draft, ...definition }], '/api/v1/admin/users': [user],
      '/api/v1/admin/audit': [{ id: 'audit-1', actorId: account.id, actor: account.displayName, action: 'ContentPublished', targetType: 'Pack', targetId: pack.id, target: pack.title, scope: 'Content', details: 'Revision 1; review completed.', recordedAt: '2026-11-28T12:00:00Z' }],
    }
    if (lists[path]) return route.fulfill({ json: { items: lists[path], nextCursor: null } })
    return route.fulfill({ status: 404, json: { detail: `Unexpected fixture request: ${path}` } })
  })
  return writes
}
async function openMenu(page: Page) { const menu = page.getByRole('button', { name: 'Menu', exact: true }); if (await menu.isVisible()) await menu.click() }

test('Editor navigation excludes users and analytics; Learner has no staff workspace', async ({ page }) => {
  await fixture(page, 'Editor'); await page.goto('/users'); await expect(page).toHaveURL(/\/content$/)
  await openMenu(page)
  await expect(page.getByRole('navigation').getByRole('link', { name: 'Users', exact: true })).toHaveCount(0)
  await expect(page.getByRole('navigation').getByRole('link', { name: 'Analytics', exact: true })).toHaveCount(0)
  await page.unroute('**/api/**'); await fixture(page, 'Learner'); await page.reload()
  await expect(page.getByRole('heading', { name: 'Staff access required' })).toBeVisible()
  await expect(page.getByRole('navigation')).toHaveCount(0)
})
test('publishing requires validation, review notes, and the current version', async ({ page }) => {
  const writes = await fixture(page, 'Editor'); await page.goto('/content/draft-1')
  await page.getByRole('tab', { name: 'Exercises' }).click()
  await expect(page.getByRole('button', { name: /1\. Flashcard practice/ })).toBeVisible()
  await page.getByRole('tab', { name: 'Preview & publish' }).click()
  const publish = page.getByRole('button', { name: 'Publish revision', exact: true })
  await expect(publish).toBeDisabled()
  await page.getByRole('button', { name: 'Validate saved draft' }).click()
  await expect(page.getByText('Validation passed')).toBeVisible(); await expect(publish).toBeDisabled()
  await page.getByLabel('Review notes').fill('Reviewed lesson, all six formats, feedback and sources.')
  await publish.click(); await expect(page.locator('p[role=status]')).toContainText('Content published.')
  const saved = writes.find(x => x.path.endsWith('/publish'))!
  expect(saved.headers['if-match']).toBe('"v1"'); expect(saved.headers['x-csrf-token']).toBe('test-csrf'); expect(saved.body.digest).toBe('checked-digest')
})
test('withdrawal inspects usage and confirms retention before sending a mutation', async ({ page }) => {
  const writes = await fixture(page); await page.goto('/content'); await page.getByRole('tab', { name: 'Published revisions' }).click()
  await page.getByRole('button', { name: 'Withdraw', exact: true }).click()
  await expect(page.getByRole('region', { name: 'Content usage' })).toContainText('24')
  const confirmation = page.getByRole('region', { name: 'Withdraw this revision?' })
  await expect(confirmation).toContainText('Existing sessions and earlier downloads remain usable.')
  expect(writes).toHaveLength(0); await confirmation.getByRole('button', { name: 'Withdraw', exact: true }).click()
  await expect.poll(() => writes.filter(x => x.path.endsWith('/withdraw')).length).toBe(1)
})
test('Admin can set a timed ban using a versioned, CSRF protected request', async ({ page }) => {
  const writes = await fixture(page); await page.goto('/users'); await page.getByRole('button', { name: 'Open account' }).click()
  await page.getByLabel('Ban account', { exact: true }).check(); await page.getByLabel('Indefinite ban').uncheck()
  await page.getByLabel('Ban expires').fill('2027-01-15T15:30'); await page.getByLabel('Reason').fill('Temporary account restriction')
  await page.getByRole('button', { name: 'Update access' }).click()
  await expect.poll(() => writes.length).toBe(1)
  expect(writes[0].body).toMatchObject({ banned: true, suspended: false, role: 'Learner', reason: 'Temporary account restriction' })
  expect(writes[0].body.banUntil).toBeTruthy(); expect(writes[0].headers['if-match']).toBe('"v1"')
})
test('stale saves retain edits and allow an explicit reload; tab keys follow tablist behavior', async ({ page }) => {
  await fixture(page, 'Editor'); await page.goto('/content/draft-1')
  await page.getByLabel('Material title', { exact: true }).fill('Keep this unsaved title')
  await page.route('**/api/v1/admin/drafts/draft-1', route => route.request().method() === 'PUT'
    ? route.fulfill({ status: 412, json: { detail: 'Reload the changed resource before saving.' } })
    : route.fulfill({ json: draft }))
  await page.getByRole('button', { name: 'Save draft', exact: true }).click()
  await expect(page.getByRole('alert')).toContainText('Reload the changed resource')
  await expect(page.getByLabel('Material title', { exact: true })).toHaveValue('Keep this unsaved title')
  await page.getByRole('button', { name: 'Discard edits and reload' }).click()
  await expect(page.getByLabel('Material title', { exact: true })).toHaveValue(definition.title)
  await page.getByRole('tab', { name: 'Lesson', exact: true }).focus(); await page.keyboard.press('ArrowRight')
  await expect(page.getByRole('tab', { name: 'Exercises' })).toBeFocused()
  await expect(page.getByRole('tab', { name: 'Exercises' })).toHaveAttribute('aria-selected', 'true')
})
test('staff surfaces reflow with keyboard navigation, night mode and Russian copy', async ({ page }, info) => {
  await fixture(page); const errors: string[] = []; page.on('pageerror', error => errors.push(error.message))
  for (const path of ['/analytics', '/content', '/topics', '/users', '/history']) {
    await page.goto(path); await expect(page.locator('h1')).toBeVisible(); await expect(page.locator('h1')).toBeFocused()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.evaluate(() => window.scrollTo({ top: 0, left: 0, behavior: 'instant' })); await page.screenshot({ path: `../.impeccable/review/admin-${info.project.name}-${path.slice(1)}.png`, fullPage: true })
  }
  await page.goto('/content/draft-1'); await expect(page.getByLabel('Material title', { exact: true })).toBeVisible()
  await page.evaluate(() => window.scrollTo({ top: 0, left: 0, behavior: 'instant' })); await page.screenshot({ path: `../.impeccable/review/admin-${info.project.name}-editor-lesson.png`, fullPage: true })
  await page.getByRole('tab', { name: 'Exercises' }).click(); await page.getByRole('button', { name: /5\. Matching practice/ }).click()
  await expect(page.getByLabel('Exercise title', { exact: true })).toHaveValue('Matching practice')
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.evaluate(() => window.scrollTo({ top: 0, left: 0, behavior: 'instant' })); await page.screenshot({ path: `../.impeccable/review/admin-${info.project.name}-editor-matching.png`, fullPage: true })
  await page.goto('/analytics'); await page.getByRole('button', { name: 'Night appearance' }).click()
  await page.getByLabel('Interface language').selectOption('ru')
  await expect(page.getByRole('heading', { name: 'Аналитика', exact: true })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.evaluate(() => window.scrollTo({ top: 0, left: 0, behavior: 'instant' })); await page.screenshot({ path: `../.impeccable/review/admin-${info.project.name}-night-ru.png`, fullPage: true })
  if (info.project.name === 'mobile') {
    await page.setViewportSize({ width: 320, height: 900 })
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.evaluate(() => window.scrollTo({ top: 0, left: 0, behavior: 'instant' })); await page.screenshot({ path: '../.impeccable/review/admin-user-320.png', fullPage: true })
  }
  expect(errors).toEqual([])
})
