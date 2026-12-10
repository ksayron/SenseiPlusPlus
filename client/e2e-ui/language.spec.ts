import { readFileSync } from 'node:fs'
const ru: Record<string, string> = JSON.parse(readFileSync(new URL('../src/i18n/ru.json', import.meta.url), 'utf8'))
import { selectInterfaceLanguage } from './helpers/account-menu'
import { expect, test, type Page } from '@playwright/test'

test.use({ locale: 'en-US' })

const concept = { id: 'language-concept', key: 'retries', name: 'Retry boundaries', description: 'Original English learning content.', locale: 'en', difficulty: 'Intermediate', isActive: true, versionToken: 'v1' }
const topic = { concept, relations: [], materialVersions: ['language-material'], availableFamilies: 3 }
const readingMaterial = { id: 'language-material', title: 'Retry boundaries', summary: concept.description, locale: 'en', concepts: [concept], reading: { lastOpenedAt: null, isRead: false, isBookmarked: false, blockIndex: 0, version: 0 } }

async function fixtures(page: Page, signedIn = true) {
  await page.route('**/health', route => route.fulfill({ json: { status: 'Healthy' } }))
  await page.route('**/api/v1/**', route => {
    const path = new URL(route.request().url()).pathname.replace(/\/$/, '')
    const method = route.request().method()
    if (path === '/api/v1/practice/scenarios' || path === '/api/v1/practice/runs') return route.fulfill({ json: [] })
    if (path.endsWith('/import')) return route.fulfill({ status: 404 })
    if (path === '/api/v1/auth/me') return signedIn ? route.fulfill({ json: { id: 'language-owner', email: 'anna@example.test', displayName: 'Анна' } }) : route.fulfill({ status: 401 })
    if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'language-csrf' } })
    if (path === '/api/v1/auth/providers' || path === '/api/v1/auth/connections') return route.fulfill({ json: [] })
    if (path === '/api/v1/auth/methods') return route.fulfill({ json: { hasPassword: true, profiles: [] } })
    if (path === '/api/v1/learning/material-views') return route.fulfill({ json: {} })
    if (path === '/api/v1/learning/reading-catalogue') return route.fulfill({ json: { topics: [topic], materials: [readingMaterial] } })
    if (path === '/api/v1/learning/reading-materials') return route.fulfill({ json: [readingMaterial] })
    if (path === '/api/v1/learning/reading-materials/language-material') return route.fulfill({ json: { material: readingMaterial, blocks: [{ kind: 'paragraph', text: 'Original English learning content.' }, { kind: 'code', language: 'csharp', text: 'await RetryAsync();' }] } })
    if (method !== 'GET') {
      if (path === '/api/v1/learning/session-previews') return route.fulfill({ json: { requestedCount: 3, actualCount: 3, estimatedSeconds: 120, englishFallback: false } })
      return route.fulfill({ status: 503, json: { detail: 'Could not save. Please retry.' } })
    }
    if (path === '/api/v1/profile') return route.fulfill({ json: { account: { displayName: 'Анна', email: 'anna@example.test', createdAt: '2026-11-26T12:00:00Z', version: 1, avatar: 'robot' }, specializations: ['backend', 'mobile'], focus: { specialization: '', stack: '' }, statistics: { assessedTopics: 0, totalTopics: 1, codeChecks: 0 }, topics: [], recentChanges: [], updatedAt: '2026-12-02T12:00:00Z' } })
    if (path === '/api/v1/learning/code-checks') return route.fulfill({ json: { focus: { specialization: '', stack: '' }, checks: [], concepts: [], recommendations: [] } })
    if (path === '/api/v1/learning/topics/language-concept') return route.fulfill({ json: topic })
    if (path === '/api/v1/learning/materials/language-material') return route.fulfill({ json: { id: 'language-material', locale: 'en', blocks: [{ kind: 'paragraph', text: 'Original English learning content.' }, { kind: 'code', language: 'csharp', text: 'await RetryAsync();' }] } })
    if (path === '/api/v1/evidence/knowledge/language-concept') return route.fulfill({ json: { familyCount: 0, assistedCount: 0 } })
    let items: unknown[] = []
    if (path === '/api/v1/learning/concepts') items = [concept]
    if (path === '/api/v1/learning/topics') items = [topic]
    if (path === '/api/v1/work/episodes') items = [{ id: 'episode', title: 'Пользовательская запись', setting: 'PersonalProject', eventDate: '2026-11-26', role: 'Developer', summary: 'Saved text', isArchived: false }]
    return route.fulfill({ json: { items, nextCursor: null } })
  })
}

test('switches sign-in and registration in place and persists the selection', async ({ page }, info) => {
  await fixtures(page, false)
  await page.goto('/')
  await page.getByRole('button', { name: 'Create account', exact: true }).click()
  await page.getByLabel('Display name').fill('Анна Developer')
  await page.getByLabel('Email', { exact: true }).fill('anna@example.test')
  await page.getByLabel('Password', { exact: true }).fill('VerySafe-password7')
  await selectInterfaceLanguage(page, 'ru')
  await expect(page.locator('html')).toHaveAttribute('lang', 'ru')
  await expect(page).toHaveTitle('Создать аккаунт · Sensei++')
  await expect(page.getByLabel(ru['Display name'])).toHaveValue('Анна Developer')
  await expect(page.getByLabel('Электронная почта', { exact: true })).toHaveValue('anna@example.test')
  await expect(page.getByLabel('Пароль', { exact: true })).toHaveValue('VerySafe-password7')
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.screenshot({ path: `${process.env.SPA_SCREENSHOT_DIR ?? "test-results/language"}/${info.project.name}-registration-ru.png`, fullPage: true })
  await page.reload()
  await expect(page.getByRole('heading', { name: 'Войдите в Sensei++' })).toBeVisible()
  await selectInterfaceLanguage(page, 'en')
  await expect(page.getByRole('heading', { name: 'Sign in to Sensei++' })).toBeVisible()
})

test('preserves profile input, protocol values and errors across language changes', async ({ page }) => {
  await fixtures(page)
  await page.goto('/profile')
  await page.getByRole('button', { name: 'Edit profile', exact: true }).click()
  await page.getByLabel('Display name').fill('Мой текст')
  await page.getByRole('radio', { name: 'Mentor', exact: true }).check()
  const other = await page.context().newPage()
  await fixtures(other)
  await other.goto('/profile')
  await expect(other.getByRole('button', { name: 'Edit profile', exact: true })).toBeVisible()
  await selectInterfaceLanguage(other, 'ru')
  await expect(page.getByLabel(ru['Display name'])).toHaveValue('Мой текст')
  await expect(page.getByRole('radio', { name: ru['Mentor'], exact: true })).toBeChecked()
  const sent = page.waitForRequest(request => request.url().endsWith('/api/v1/profile') && request.method() === 'PUT')
  await page.getByRole('button', { name: ru['Save profile'], exact: true }).click()
  expect((await sent).postDataJSON()).toEqual({ displayName: 'Мой текст', avatar: 'mentor', specialization: '', version: 1 })
  const failure = 'Could not save your profile. Retry, or cancel and refresh the profile before editing again.'
  await expect(page.getByRole('alert')).toHaveText(ru[failure])
  await selectInterfaceLanguage(other, 'en')
  await expect(page.getByRole('alert')).toHaveText(failure)
  await expect(page.getByLabel('Display name')).toHaveValue('Мой текст')
  await other.close()
})

test('Russian workspace routes reflow and learning content stays in its source language', async ({ page }, info) => {
  await fixtures(page)
  await page.goto('/')
  await expect(page.locator('.account-menu-trigger')).toBeVisible()
  await selectInterfaceLanguage(page, 'ru')
  await expect(page).toHaveTitle('Главная · Sensei++')
  await page.screenshot({ path: `${process.env.SPA_SCREENSHOT_DIR ?? "test-results/language"}/${info.project.name}-workspace-ru.png`, fullPage: true })
  const errors: string[] = []
  page.on('pageerror', error => errors.push(error.message))
  for (const path of ['/learn', '/learn/topics', '/learn/session-setup', '/profile', '/learn/offline', '/learn/code-checks', '/connections', '/sign-out']) {
    await page.goto(path)
    await expect(page.locator('html')).toHaveAttribute('lang', 'ru')
    await expect(page.locator('.language-picker select, .account-menu-trigger')).toBeVisible()
    if (path === '/learn/code-checks') await expect(page.getByRole('heading', { name: ru['Code checks'], level: 2, exact: true })).toBeVisible()
    else await expect(page.getByRole('heading', { level: 1 }).first()).toBeVisible()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), path).toBe(true)
  }
  await page.goto('/learn/materials/language-material')
  await expect(page.getByRole('heading', { name: 'Retry boundaries', exact: true })).toBeVisible()
  await expect(page.getByText('Original English learning content.', { exact: true })).toBeVisible()
  await expect(page.locator('code')).toHaveText('await RetryAsync();')
  await page.screenshot({ path: `${process.env.SPA_SCREENSHOT_DIR ?? "test-results/language"}/${info.project.name}-material-ru.png`, fullPage: true })
  expect(errors).toEqual([])
})

test('uses the browser language on the first visit and accepts an explicit English choice', async ({ browser }) => {
  const context = await browser.newContext({ locale: 'ru-RU' })
  const page = await context.newPage()
  await fixtures(page, false)
  await page.goto('/')
  await expect(page.getByRole('heading', { name: 'Войдите в Sensei++' })).toBeVisible()
  await selectInterfaceLanguage(page, 'en')
  await page.reload()
  await expect(page.getByRole('heading', { name: 'Sign in to Sensei++' })).toBeVisible()
  await context.close()
})

test('keeps a saved practice draft and protocol choices when switching languages', async ({ page }) => {
  await fixtures(page)
  const choice = 'ack-after-write'
  const run = { id: 'language-run', scenarioKey: 'message-ack', schemaVersion: 2, definitionHash: 'abc',
    title: 'Retry boundaries', locale: 'en', layout: 'lesson', step: 0, stepCount: 1, version: 1, completed: false,
    current: { id: 'decision', kind: 'choice', phase: 'learning', title: 'Choose when to acknowledge', prompt: 'When should the message be acknowledged?',
      options: [{ id: choice, text: 'After committing the transaction' }], state: { answer: { choice: null as string | null },
        help: 0, submitted: false, correct: null, feedback: null, trace: null, experiments: 0 } } }
  const writes: string[] = []
  await page.route('**/api/v1/practice/runs/language-run**', route => {
    if (route.request().method() === 'GET') return route.fulfill({ json: run })
    const command = route.request().postDataJSON()
    writes.push(command.action)
    run.current.state.answer = command.answer
    run.version++
    return route.fulfill({ json: run })
  })
  await page.goto('/practice/runs/language-run')
  const option = page.getByRole('radio', { name: /After committing the transaction/ })
  await option.check()
  const status = page.locator('.scenario-workspace-header [role=status]')
  await expect(status).toContainText('Saved to server')
  expect(run.current.state.answer.choice).toBe(choice)
  await selectInterfaceLanguage(page, 'ru')
  await expect(status).toContainText('Сохранено на сервере')
  await expect(option).toBeChecked()
  await expect(page.getByRole('button', { name: ru['Check answer'], exact: true })).toBeEnabled()
  await page.reload()
  await expect(option).toBeChecked()
  expect(writes).toEqual(['save'])
})
