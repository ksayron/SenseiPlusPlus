import { selectInterfaceLanguage } from './helpers/account-menu'
import { expect, test, type Page } from '@playwright/test'

const concept = { id: 'copy-topic', key: 'collections', name: 'Collections', description: 'Original English topic description.', locale: 'en', difficulty: 'Beginner', isActive: true, versionToken: 'v1' }

async function fixtures(page: Page) {
  await page.route('**/health', route => route.fulfill({ json: { status: 'Healthy' } }))
  await page.route('**/api/v1/**', route => {
    const path = new URL(route.request().url()).pathname.replace(/\/$/, '')
    if (path === '/api/v1/auth/me') return route.fulfill({ json: { id: 'copy-owner', displayName: 'Alex', email: 'alex@example.test' } })
    if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'copy-csrf' } })
    if (path === '/api/v1/profile') return route.fulfill({ json: {
      account: { displayName: 'Alex', email: 'alex@example.test', createdAt: '2026-09-03T09:00:00Z' },
      focus: { specialization: 'backend', stack: 'C#, .NET' }, specializations: ['backend'],
      statistics: { assessedTopics: 1, totalTopics: 1, codeChecks: 1 },
      topics: [{ id: concept.id, key: concept.key, name: concept.name, estimate: .5, codeChecks: 1, learningFamilies: 0 }],
      recentChanges: [], updatedAt: '2026-12-02T09:00:00Z',
    } })
    if (path === '/api/v1/learning/code-checks') return route.fulfill({ json: { focus: { specialization: '', stack: '' }, checks: [], concepts: [], recommendations: [] } })
    if (path === '/api/v1/learning/topics') return route.fulfill({ json: { items: [{ concept, relations: [], materialVersions: [], availableFamilies: 0 }], nextCursor: null } })
    if (path === '/api/v1/interviews/runtimes') return route.fulfill({ json: { languageModel: false, transcription: false, speech: false, profile: 'Cpu', detail: '' } })
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
}

test('revised copy preserves navigation, preferences and source content in both languages', async ({ page }, info) => {
  await fixtures(page)
  await page.addInitScript(() => { if (!localStorage.getItem('sensei:locale:v1')) localStorage.setItem('sensei:locale:v1', 'en') })
  const errors: string[] = []
  page.on('pageerror', error => errors.push(error.message))
  await page.goto('/')
  await expect(page.getByRole('heading', { name: 'Learning tools', exact: true })).toBeVisible()
  await expect(page.getByText(concept.description, { exact: true })).toBeVisible()
  await page.screenshot({ path: info.outputPath('home-en.png'), fullPage: true })
  await selectInterfaceLanguage(page, 'ru')
  await expect(page.getByRole('heading', { name: 'Учебные материалы и результаты', exact: true })).toBeVisible()
  await expect(page.getByText(concept.description, { exact: true })).toBeVisible()
  await expect(page.getByText('Немного практики. Больше понимания.', { exact: true })).toHaveCount(0)
  await page.screenshot({ path: info.outputPath('home-ru.png'), fullPage: true })
  await page.getByRole('button', { name: 'Проверить понимание кода', exact: true }).click()
  await expect(page).toHaveURL(/\/practice\/code-checks$/)
  await page.goto('/profile')
  await page.getByRole('button', { name: 'Редактировать профиль', exact: true }).click()
  await page.getByRole('textbox', { name: 'Имя', exact: true }).fill('Алекс')
  await selectInterfaceLanguage(page, 'en')
  await expect(page.getByRole('textbox', { name: 'Display name', exact: true })).toHaveValue('Алекс')
  await expect(page.getByRole('button', { name: 'Save profile', exact: true })).toBeEnabled()
  await page.getByRole('button', { name: 'Cancel', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Concept estimates', exact: true })).toBeVisible()
  await selectInterfaceLanguage(page, 'ru')
  await expect(page.getByRole('heading', { name: 'Оценки концептов', exact: true })).toBeVisible()
  await expect(page.getByText('Проверки кода: 1', { exact: true })).toBeVisible()
  await expect(page.getByText('Группы заданий: 0', { exact: true })).toBeVisible()
  await page.screenshot({ path: info.outputPath('profile-ru.png'), fullPage: true })
  await page.goto('/interviews')
  await page.getByRole('button', { name: 'Подготовить интервью', exact: true }).click()
  await expect(page.getByRole('radio', { name: /Письменная тренировка/ })).toBeChecked()
  await selectInterfaceLanguage(page, 'en')
  await expect(page.getByRole('radio', { name: /Written practice/ })).toBeChecked()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  expect(errors).toEqual([])
})

test('revised copy keeps sign-in input while switching language and removes slogans', async ({ page }, info) => {
  await fixtures(page)
  await page.route('**/api/v1/auth/me', route => route.fulfill({ status: 401 }))
  await page.addInitScript(() => { if (!localStorage.getItem('sensei:locale:v1')) localStorage.setItem('sensei:locale:v1', 'en') })
  await page.goto('/')
  await expect(page.getByRole('heading', { name: 'Learning and code checks', exact: true })).toBeVisible()
  await page.getByLabel('Email', { exact: true }).fill('alex@example.test')
  await page.getByLabel('Password', { exact: true }).fill('My-Password123')
  await selectInterfaceLanguage(page, 'ru')
  await expect(page.getByRole('heading', { name: 'Обучение и проверки кода', exact: true })).toBeVisible()
  await expect(page.getByLabel('Электронная почта', { exact: true })).toHaveValue('alex@example.test')
  await expect(page.getByLabel('Пароль', { exact: true })).toHaveValue('My-Password123')
  await expect(page.locator('.auth-intro')).not.toContainText('Небольшие занятия')
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.screenshot({ path: info.outputPath('sign-in-ru.png'), fullPage: true })
})
