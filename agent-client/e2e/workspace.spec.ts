import { expect, test, type Page } from '@playwright/test'
import type { Quiz } from '../src/api'

const root = 'D:\\Projects\\Orders'
const source = 'diff --git a/Batch.cs b/Batch.cs\n--- a/Batch.cs\n+++ b/Batch.cs\n@@ -1,3 +1,7 @@\n+public async Task ProcessBatch(CancellationToken token)\n+{\n+    await using var scope = services.CreateAsyncScope();\n+    var worker = scope.ServiceProvider.GetRequiredService<BatchWorker>();\n+    await worker.Run(token);\n+}'
function quiz(): Quiz { return { id: '5b4cbab5-a79f-4645-9024-09059893c057', title: 'Batch processing scope', fingerprint: 'a'.repeat(64), model: 'Codex CLI', assisted: false, revision: 1, createdAt: '2026-12-06T09:00:00Z', completedAt: null, receipt: null, sourcePreview: { root, fingerprint: 'a'.repeat(64), files: ['Batch.cs'], sourceText: source }, questions: ['Why is a scope created for each batch?', 'When is the worker disposed?', 'What happens when processing is cancelled?', 'What changes if the worker becomes a singleton?'].map((prompt, i) => ({ id: String(i + 1), conceptId: 'topic', prompt, codeReference: '+    await using var scope = services.CreateAsyncScope();', answer: '', score: null, rubric: null, feedback: null })) } }
async function fixture(page: Page, options: { conflict?: boolean; failGrade?: boolean; initial?: boolean; work?: boolean; failSecondPreview?: boolean; modelEnabled?: boolean; signedIn?: boolean; legacyRemotes?: boolean } = {}) {
  let current = quiz(), generated = !!options.initial, previews = 0
  const recipient = { repository: { organizationId: 'company', projectId: 'project', projectName: 'Orders team', repositoryId: 'repository', name: 'Orders', remote: 'https://gitlab.com/company/orders.git' }, model: { endpoint: 'https://model.example/v1/chat/completions', model: 'Company model', recipientRevision: 1, enabled: true }, rulesRevision: 3, matchedRemotes: ['upstream'] }
  if (options.work) current = { ...current, work: recipient, sourcePreview: { ...current.sourcePreview!, workTargets: [recipient], workRemotes: options.legacyRemotes ? undefined : [{ name: 'origin', identities: ['gitlab.com/fork/orders'], hasUnsupportedAddress: false }, { name: 'upstream', identities: ['gitlab.com/company/orders'], hasUnsupportedAddress: false }] } }
  const operations = new Map<string, unknown>()
  await page.route('**/api/v1/**', async route => {
    const path = new URL(route.request().url()).pathname
    const body = route.request().postDataJSON() ?? {}
    if (body.method?.startsWith('work.')) { expect(options.work).toBe(true); body.method = body.method.slice(5) } else if (options.work && body.method && body.method !== 'state') throw new Error('Personal operation used by Work UI: ' + body.method)
    let value: unknown = {}
    if (path.endsWith('/bootstrap')) value = { token: 'fixture-browser-capability' }
    else {
      expect(route.request().headers()['x-sensei-session']).toBe('fixture-browser-capability')
      if (path.endsWith('/session')) value = { root, state: { workSupported: !!options.work, workProfile: { signedIn: options.signedIn ?? true, displayName: 'Work Alex', issuer: 'http://127.0.0.1:5062/' }, profile: { signedIn: options.signedIn ?? true, displayName: 'Alex', ownerId: 'fixture', issuer: 'http://127.0.0.1:5062/' } } }
      else if (path.endsWith('/query')) {
        if (body.method === 'state') value = { workSupported: !!options.work, workProfile: { signedIn: options.signedIn ?? true, displayName: 'Work Alex', issuer: 'http://127.0.0.1:5062/' }, profile: { signedIn: options.signedIn ?? true, displayName: 'Alex', issuer: 'http://127.0.0.1:5062/' } }
        if (body.method === 'quiz.list') value = generated ? [current] : []
        if (body.method === 'quiz.get') value = current
        if (body.method === 'quiz.preview') {
          recipient.model.enabled = options.modelEnabled ?? true
          previews++
          if (options.failSecondPreview && previews > 1) { await route.fulfill({ status: 503, json: { error: 'service_connection_failed' } }); return }
          value = current.sourcePreview
        }
      } else if (path.endsWith('/operations')) {
        let error: string | null = null
        if (body.method === 'quiz.generate') generated = true
        if (body.method === 'quiz.answers') {
          if (options.conflict) { error = 'code_check_revision_changed'; options.conflict = false }
          else current = { ...current, revision: current.revision + 1, assisted: body.params.assisted, questions: current.questions.map(q => ({ ...q, answer: body.params.answers[q.id] })) }
        }
        if (body.method === 'quiz.grade') {
          if (options.failGrade) error = 'codex_cli_failed'
          else current = { ...current, revision: current.revision + 1, completedAt: new Date().toISOString(), questions: current.questions.map(q => ({ ...q, score: .75, rubric: 'A scoped worker is disposed after its batch.', feedback: 'The scope lifetime is identified. Explain asynchronous disposal too.' })) }
        }
        if (body.method === 'quiz.sync') current = { ...current, receipt: { id: current.id, digest: 'fixture', path: '/learn/code-checks/' + current.id } }
        value = { id: body.id, method: body.method, state: error ? 'failed' : 'completed', result: current, error }
        operations.set(body.id, value)
      } else value = operations.get(path.split('/').at(-1)!)
    }
    await route.fulfill({ json: value })
  })
  await page.goto('/#launch=fixture')
  await expect(page.getByText(root, { exact: true })).toBeVisible()
  expect(page.url()).not.toContain('launch=')
}

test('complete staged quiz, save answers across navigation, grade and explicitly sync', async ({ page }) => {
  await fixture(page)
  await page.getByRole('button', { name: 'Preview staged code', exact: true }).click()
  await expect(page.getByText('The full source preview stays in protected local history.')).toBeVisible()
  await page.getByRole('button', { name: 'Generate questions', exact: true }).click()
  for (let i = 1; i <= 4; i++) {
    await page.getByRole('button', { name: 'Choose a question ' + i, exact: true }).click()
    await page.getByLabel('Your answer', { exact: true }).fill('The batch owns the scoped worker and awaits disposal. Answer ' + i)
  }
  await page.getByRole('button', { name: 'Get AI feedback', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'AI feedback', exact: true })).toBeVisible()
  await expect(page.getByText('Not synced', { exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Sync result', exact: true }).click()
  await expect(page.getByRole('link', { name: 'Open result on Sensei++' })).toHaveAttribute('href', /\/learn\/code-checks\//)
  await page.reload()
  await expect(page.getByLabel('Your answer', { exact: true })).toContainText('Answer 1')
  await expect(page.getByText('Synced', { exact: true })).toBeVisible()
})

test('stale saves preserve the typed answer and require explicit recovery', async ({ page }) => {
  await fixture(page, { conflict: true, initial: true })
  await page.getByRole('button', { name: /Batch processing scope/ }).click()
  await page.getByLabel('Your answer', { exact: true }).fill('Keep this unsaved explanation.')
  await expect(page.getByRole('alert')).toContainText('This check changed in another window.')
  await expect(page.getByLabel('Your answer', { exact: true })).toHaveValue('Keep this unsaved explanation.')
  await expect(page.getByRole('button', { name: 'Copy answers', exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Get AI feedback', exact: true })).toBeDisabled()
})

for (const locale of ['en', 'ru'] as const) for (const width of [1440, 320]) {
  test(`${locale} ${width}px workspace light and night`, async ({ page }) => {
    await page.setViewportSize({ width, height: 950 })
    await page.addInitScript(locale => localStorage.setItem('sensei-agent:locale', locale), locale)
    await fixture(page, { initial: true })
    await page.getByRole('button', { name: /Batch processing scope/ }).click()
    const answer = page.getByLabel(locale === 'ru' ? 'Ваш ответ' : 'Your answer', { exact: true })
    await answer.fill('A saved answer with enough text to inspect line wrapping and local persistence.')
    await expect(page.getByRole('status').filter({ hasText: locale === 'ru' ? 'Сохранено на устройстве' : 'Saved locally' })).toBeVisible()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: `test-results/workspace-${locale}-${width}-light.png`, fullPage: true, animations: 'disabled' })
    await page.getByRole('button', { name: locale === 'ru' ? 'Оформление' : 'Appearance', exact: true }).click()
    await expect(answer).toHaveValue('A saved answer with enough text to inspect line wrapping and local persistence.')
    await page.screenshot({ path: `test-results/workspace-${locale}-${width}-dark.png`, fullPage: true, animations: 'disabled' })
  })
}

for (const locale of ['en', 'ru'] as const) for (const width of [1440, 320]) {
  test(`Work ${locale} ${width}px company recipient and local grading`, async ({ page }) => {
    await page.setViewportSize({ width, height: 950 })
    await page.addInitScript(locale => { localStorage.setItem('sensei-agent:locale', locale); localStorage.setItem('sensei-agent:mode', 'Work') }, locale)
    await fixture(page, { work: true })
    await expect(page.getByLabel(locale === 'ru' ? 'Тип аккаунта' : 'Account type')).toHaveValue('Work')
    await page.getByRole('button', { name: locale === 'ru' ? 'Посмотреть подготовленный код' : 'Preview staged code', exact: true }).click()
    const picker = page.getByLabel(locale === 'ru' ? 'Проект и репозиторий' : 'Project and repository')
    await expect(picker).toHaveValue('')
    await expect(page.getByRole('button', { name: locale === 'ru' ? 'Создать вопросы' : 'Generate questions', exact: true })).toBeDisabled()
    await expect(page.getByText('gitlab.com/fork/orders', { exact: true })).toBeVisible()
    await expect(page.getByText(locale === 'ru' ? 'Нет доступного совпадения' : 'No authorized match', { exact: true })).toBeVisible()
    await picker.selectOption('project:repository')
    await expect(page.getByText('https://model.example/v1/chat/completions', { exact: true })).toBeVisible()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: `test-results/work-preview-${locale}-${width}.png`, fullPage: true, animations: 'disabled' })
    await page.getByRole('button', { name: locale === 'ru' ? 'Создать вопросы' : 'Generate questions', exact: true }).click()
    for (let i = 1; i <= 4; i++) {
      await page.getByRole('button', { name: (locale === 'ru' ? 'Выбрать вопрос ' : 'Choose a question ') + i, exact: true }).click()
      await page.getByLabel(locale === 'ru' ? 'Ваш ответ' : 'Your answer', { exact: true }).fill('Company answer ' + i)
    }
    await page.getByRole('button', { name: locale === 'ru' ? 'Получить разбор ИИ' : 'Get AI feedback', exact: true }).click()
    await expect(page.getByRole('heading', { name: locale === 'ru' ? 'Разбор ИИ' : 'AI feedback', exact: true })).toBeVisible()
    await expect(page.getByRole('button', { name: locale === 'ru' ? 'Синхронизировать результат' : 'Sync result', exact: true })).toHaveCount(0)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: `test-results/work-result-${locale}-${width}.png`, fullPage: true, animations: 'disabled' })
  })
}

test('failed Work refresh removes a previously selected repository', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('sensei-agent:mode', 'Work'))
  await fixture(page, { work: true, failSecondPreview: true })
  const preview = page.getByRole('button', { name: 'Preview staged code', exact: true })
  await preview.click()
  await page.getByLabel('Project and repository').selectOption('project:repository')
  await expect(page.getByRole('button', { name: 'Generate questions', exact: true })).toBeEnabled()
  await preview.click()
  await expect(page.getByLabel('Project and repository')).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Generate questions', exact: true })).toHaveCount(0)
  await expect(page.getByRole('alert')).toBeVisible()
})

for (const locale of ['en', 'ru'] as const) for (const width of [1440, 320]) {
  test(`unavailable company model explains disabled generation and recovers ${locale} ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 950 })
    await page.addInitScript(locale => { localStorage.setItem('sensei-agent:locale', locale); localStorage.setItem('sensei-agent:mode', 'Work') }, locale)
    const options = { work: true, modelEnabled: false, legacyRemotes: true }
    await fixture(page, options)
    const preview = page.getByRole('button', { name: locale === 'ru' ? 'Посмотреть подготовленный код' : 'Preview staged code', exact: true })
    const generate = page.getByRole('button', { name: locale === 'ru' ? 'Создать вопросы' : 'Generate questions', exact: true })
    const picker = page.getByLabel(locale === 'ru' ? 'Проект и репозиторий' : 'Project and repository')
    await preview.click()
    await expect(generate).toHaveAccessibleDescription(locale === 'ru' ? 'Выберите проект и репозиторий, чтобы создать вопросы.' : 'Select a project and repository to generate questions.')
    await expect(page.getByRole('heading', { name: locale === 'ru' ? 'Локальные remote' : 'Local remotes', exact: true })).toHaveCount(0)
    await picker.selectOption('project:repository')
    const reason = locale === 'ru'
      ? 'Модель компании недоступна. Попросите руководителя компании проверить подключение модели, затем обновите просмотр кода.'
      : 'The company model is unavailable. Ask the company manager to check the model connection, then preview the code again.'
    await expect(generate).toBeDisabled()
    await expect(page.getByText(reason, { exact: true })).toBeVisible()
    await expect(generate).toHaveAccessibleDescription(reason)
    for (const dark of [false, true]) {
      if (dark) await page.getByRole('button', { name: locale === 'ru' ? 'Оформление' : 'Appearance', exact: true }).click()
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
      await page.screenshot({ path: `test-results/disabled-model-${locale}-${width}-${dark ? 'dark' : 'light'}.png`, fullPage: true, animations: 'disabled' })
    }
    options.modelEnabled = true
    await preview.click()
    await expect(generate).toBeDisabled()
    await picker.selectOption('project:repository')
    await expect(generate).toBeEnabled()
    await expect(page.getByText(reason, { exact: true })).toHaveCount(0)
    await expect(generate).not.toHaveAttribute('aria-describedby')
  })
}

test('signed-out Personal preview explains why generation requires login', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('sensei-agent:mode', 'Personal'))
  await fixture(page, { signedIn: false })
  await page.getByRole('button', { name: 'Preview staged code', exact: true }).click()
  const generate = page.getByRole('button', { name: 'Generate questions', exact: true })
  await expect(generate).toBeDisabled()
  await expect(generate).toHaveAccessibleDescription('Sign in to generate questions.')
  await expect(page.getByText('Sign in to generate questions.', { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Sign in', exact: true })).toBeVisible()
})
