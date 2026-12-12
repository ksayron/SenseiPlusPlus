import { toggleNightAppearance } from './helpers/account-menu'
import { expect, test } from '@playwright/test'

for (const locale of ['en', 'ru']) test(`practice navigation and profile editing in ${locale}`, async ({ page }, info) => {
  const labels = locale === 'ru'
    ? { edit: 'Редактировать профиль', name: 'Имя', mentor: 'Ментор', specialization: 'Специализация', search: 'мобил', option: 'Мобильная разработка', save: 'Сохранить профиль', cancel: 'Отмена', checks: 'Проверки кода', saved: 'Профиль сохранён на сервере.' }
    : { edit: 'Edit profile', name: 'Display name', mentor: 'Mentor', specialization: 'Specialization', search: 'mobile', option: 'Mobile development', save: 'Save profile', cancel: 'Cancel', checks: 'Code checks', saved: 'Profile saved on the server.' }
  const profile = {
    account: { displayName: 'Developer', email: 'developer@example.test', createdAt: '2026-11-01T09:00:00Z', version: 1, avatar: 'robot' },
    focus: { specialization: 'backend', stack: 'C#, .NET' }, specializations: ['backend', 'frontend', 'mobile', 'gamedev'],
    technologies: [{ name: 'C#', checkIds: ['check-1'] }, { name: '.NET', checkIds: ['check-1'] }],
    statistics: { assessedTopics: 0, totalTopics: 0, codeChecks: 1 }, topics: [], recentChanges: [], updatedAt: '2026-12-03T09:00:00Z',
  }
  let failSave = true
  let finishSave!: () => void
  const saveGate = new Promise<void>(resolve => { finishSave = resolve })
  const errors: string[] = []
  page.on('pageerror', error => errors.push(error.message))
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  await page.route('**/health', route => route.fulfill({ json: { status: 'Healthy' } }))
  await page.route('**/api/v1/**', async route => {
    const path = new URL(route.request().url()).pathname
    if (path === '/api/v1/auth/me') return route.fulfill({ json: { id: 'owner', ...profile.account, uiLocale: locale } })
    if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'test-csrf' } })
    if (path === '/api/v1/profile' && route.request().method() === 'PUT') {
      if (failSave) { await saveGate; return route.fulfill({ status: 503, json: { detail: 'Unavailable' } }) }
      const body = route.request().postDataJSON()
      expect(body).toEqual({ displayName: 'Updated developer', avatar: 'mentor', specialization: 'mobile', version: 1 })
      expect(body).not.toHaveProperty('stack')
      Object.assign(profile.account, { displayName: body.displayName, avatar: body.avatar, version: 2 })
      profile.focus.specialization = body.specialization
      return route.fulfill({ json: { version: 2 } })
    }
    if (path === '/api/v1/practice/runs') return route.fulfill({ json: [] })
    if (path === '/api/v1/practice/scenarios') return route.fulfill({ json: [
      { key: 'message-ack', title: 'Acknowledgements', layout: 'lesson' },
      { key: 'di-scope', title: 'Dependency scopes', layout: 'lab' },
      { key: 'http-retry', title: 'HTTP retries', layout: 'lab' },
    ].map(card => ({ ...card, description: card.title, codeAvailable: false, materialKey: null })) })
    if (path.startsWith('/api/v1/learning/reading-materials')) return route.fulfill({ json: [] })
    if (path === '/api/v1/profile') return route.fulfill({ json: profile })
    if (path === '/api/v1/learning/code-checks') return route.fulfill({ json: { focus: profile.focus, concepts: [], recommendations: [], checks: [{ id: 'check-1', title: 'Personal project change', model: 'test/model', receivedAt: '2026-12-03T09:00:00Z', payload: { questions: [], assisted: false }, impacts: [] }] } })
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
  await page.goto('/profile')
  await page.getByRole('button', { name: labels.edit, exact: true }).click()
  await page.getByLabel(labels.name, { exact: true }).fill('Updated developer')
  await page.getByRole('radio', { name: labels.mentor, exact: true }).check()
  const select = page.getByRole('combobox', { name: labels.specialization, exact: true })
  await select.fill(labels.search)
  await expect(page.getByRole('option', { name: labels.option, exact: true })).toBeVisible()
  await page.keyboard.press('Enter')
  await expect(select).toHaveValue(labels.option)
  await select.click()
  await expect(page.getByRole('listbox', { name: labels.specialization, exact: true })).toBeVisible()
  await select.fill('no-matching-specialization')
  await expect(page.getByRole('listbox', { name: labels.specialization, exact: true }).getByRole('option')).toHaveCount(0)
  await page.keyboard.press('Escape')
  await expect(select).toHaveValue(labels.option)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.screenshot({ path: `test-results/work-profile/${info.project.name}-${locale}-editor.png`, fullPage: true })
  const save = page.getByRole('button', { name: labels.save, exact: true })
  await save.click()
  try {
    await expect(save).toBeDisabled()
    await expect(save.locator('[data-slot="spinner"]')).toBeVisible()
  } finally { finishSave() }
  await expect(page.getByRole('alert')).toBeVisible()
  await expect(save.locator('[data-slot="spinner"]')).toHaveCount(0)
  await expect(page.getByLabel(labels.name, { exact: true })).toHaveValue('Updated developer')
  failSave = false
  await page.getByRole('button', { name: labels.save, exact: true }).click()
  await expect(page.locator('.profile-editor')).toHaveCount(0)
  await expect(page.getByRole('heading', { name: 'Updated developer', exact: true })).toBeVisible()
  await expect(page.locator('.profile-portrait img')).toHaveAttribute('src', /sensei-mentor/)
  await expect(page.locator('.account-menu-avatar img')).toHaveAttribute('src', /sensei-mentor/)
  await page.reload()
  await expect(page.getByRole('heading', { name: 'Updated developer', exact: true })).toBeVisible()
  await page.getByRole('button', { name: labels.edit, exact: true }).click()
  await page.getByLabel(labels.name, { exact: true }).fill('Unsaved name')
  await page.getByRole('button', { name: labels.cancel, exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Updated developer', exact: true })).toBeVisible()
  await page.goto('/learn/code-checks?check=check-1')
  await expect(page).toHaveURL('/practice/code-checks?check=check-1')
  await expect(page.getByRole('heading', { level: 2, name: labels.checks, exact: true })).toBeVisible()
  await expect(page.locator('.code-check-entry details').first()).toHaveAttribute('open', '')
  await expect(page.getByRole('combobox', { name: labels.specialization, exact: true })).toHaveCount(0)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.screenshot({ path: `test-results/work-profile/${info.project.name}-${locale}-work.png`, fullPage: true })
  await toggleNightAppearance(page)
  await page.goto('/profile')
  await page.getByRole('button', { name: labels.edit, exact: true }).click()
  await page.screenshot({ path: `test-results/work-profile/${info.project.name}-${locale}-light.png`, fullPage: true })
  await page.goto('/practice')
  await expect(page.getByRole('heading', { name: locale === 'ru' ? 'Практические задания' : 'Practical exercises', exact: true })).toBeVisible()
  for (const key of ['message-ack', 'di-scope', 'http-retry']) {
    await expect(page.locator(`.scenario-catalogue a[href="/practice/scenarios/${key}"]`)).toBeVisible()
  }
  await expect(page.locator('.main-nav a[href="/work"]')).toHaveCount(0)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.screenshot({ path: `test-results/work-profile/${info.project.name}-${locale}-practice.png`, fullPage: true })
  await page.goto('/learn')
  await expect(page.locator('.learning-nav a[href="/learn/code-checks"]')).toHaveCount(0)
  await expect(page.locator('.code-checks')).toHaveCount(0)
  expect(errors).toEqual([])
})
