import { expect, test, type Page } from '@playwright/test'

async function personal(page: Page, locale = 'en') {
  const state = { owner: 'alpha', profile: 0, topics: 0, topicPages: 0, profileView: null as string | null, failProfile: false, failTopics: false, malformed: false }
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  await page.route('**/health', route => route.fulfill({ json: { status: 'Healthy' } }))
  await page.route('**/api/v1/**', async route => {
    const path = new URL(route.request().url()).pathname.replace(/\/$/, '')
    const account = { id: state.owner, accountType: 'Personal', email: state.owner + '@example.test', displayName: state.owner, uiLocale: locale, createdAt: '2026-01-01T00:00:00Z' }
    if (path === '/api/v1/auth/me') return route.fulfill({ json: account })
    if (path === '/api/v1/profile') {
      state.profile++
      state.profileView = new URL(route.request().url()).searchParams.get('view')
      if (state.failProfile) return route.fulfill({ status: 503, json: { detail: 'fixture diagnostics' } })
      return route.fulfill({ json: { account: { ...account, displayName: 'Developer ' + state.owner }, focus: { specialization: '', stack: '' },
        statistics: { assessedTopics: 7, totalTopics: 8, codeChecks: 2 }, topics: state.malformed ? [null] : [], recentChanges: [], updatedAt: '2026-12-11T20:00:00Z' } })
    }
    if (path === '/api/v1/learning/topics') state.topicPages++
    if (path === '/api/v1/learning/reading-catalogue') {
      state.topics++
      if (state.failTopics) return route.fulfill({ status: 503, json: {} })
      const topic = { concept: { id: 'one', key: 'one', name: 'ASP.NET', description: 'ASP.NET Core', isActive: true }, relations: [], materialVersions: ['article'] }
      const material = { id: 'article', locale, concepts: [topic.concept], reading: { isRead: false, blockIndex: 0 } }
      return route.fulfill({ json: { topics: [topic], materials: [material] } })
    }
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
  return state
}

for (const locale of ['en', 'ru']) {
  test('Home retries topics and profile independently without false zeroes: ' + locale, async ({ page }) => {
    const state = await personal(page, locale)
    state.failTopics = state.failProfile = true
    await page.goto('/')
    const errors = page.locator('.professional-dashboard [role="alert"]')
    await expect(errors).toHaveCount(2)
    const metrics = page.locator('.professional-metric strong')
    await expect(metrics).toHaveText(['—', '—'])
    await expect(page.locator('.professional-dashboard')).not.toContainText(/Choose a topic|Выберите тему|fixture diagnostics/)
    await expect(page.locator('.professional-dashboard .profile-panel')).not.toContainText('VS Code')
    await expect(page.locator('.sidebar-footer')).toContainText(locale === 'ru' ? 'Часть данных недоступна' : 'Some data unavailable')
    const profileReads = state.profile
    state.failTopics = false
    await page.locator('.professional-focus [role="alert"] button').click()
    await expect(metrics).toHaveText(['0 / 1', '1', '—'])
    await expect(page.locator('.professional-focus')).toContainText('ASP.NET')
    expect(state.profile).toBe(profileReads)
    const topicReads = state.topics
    state.failProfile = false
    await errors.getByRole('button').click()
    await expect(metrics).toHaveText(['0 / 1', '2', '1', '7'])
    expect(state.topicPages).toBe(0)
    expect(state.profileView).toBe('dashboard')
    expect(state.topics).toBe(topicReads)
    await expect(errors).toHaveCount(0)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  })

  test('Profile chunk failure keeps navigation and recovers after explicit reload: ' + locale, async ({ page }) => {
    await personal(page, locale)
    const chunk = /\/(?:assets\/ProfilePage-[^/?]+\.js|src\/profile\/ProfilePage\.tsx)(?:\?.*)?$/
    await page.route(chunk, route => route.abort())
    await page.goto('/profile')
    const panel = page.locator('.content-frame [role="alert"]')
    await expect(panel).toContainText(locale === 'ru' ? 'Не удалось открыть раздел.' : 'Could not open this section.')
    await expect(page.locator('.account-menu-trigger')).toBeVisible()
    await expect(page.locator('body')).not.toContainText(/Unexpected Application Error|dynamically imported module|TypeError/)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.unroute(chunk)
    await panel.getByRole('button', { name: locale === 'ru' ? 'Перезагрузить страницу' : 'Reload page' }).click()
    await expect(page.locator('.profile-person h2')).toHaveText('Developer alpha')
  })
}

test('Profile owns one read, keeps a draft through refresh errors and isolates account changes', async ({ page }) => {
  const state = await personal(page)
  await page.goto('/profile')
  await expect(page.locator('.profile-person h2')).toHaveText('Developer alpha')
  await expect(page.locator('.account-menu-name')).toHaveText('Developer alpha')
  expect(state.profile).toBe(1)
  await page.getByRole('button', { name: 'Edit profile', exact: true }).click()
  const input = page.locator('.profile-name-field input')
  await input.fill('Unsubmitted name')
  state.failProfile = true
  await page.evaluate(() => window.dispatchEvent(new Event('sensei-profile-updated')))
  await expect(page.locator('.developer-profile .form-error')).toBeVisible()
  await expect(input).toHaveValue('Unsubmitted name')
  state.failProfile = false
  await page.locator('.developer-profile .form-error button').click()
  await expect(page.locator('.developer-profile .form-error')).toHaveCount(0)
  await expect(input).toHaveValue('Unsubmitted name')
  state.owner = 'beta'
  await page.evaluate(() => window.dispatchEvent(new Event('sensei-account-updated')))
  await expect(page.locator('.profile-person h2')).toHaveText('Developer beta')
  await expect(page.locator('.account-menu-name')).toHaveText('Developer beta')
  await expect(input).toHaveCount(0)
  await expect(page.locator('body')).not.toContainText('Developer alpha')
})

test('A broken knowledge section does not take the profile editor down with it', async ({ page }) => {
  const state = await personal(page)
  await page.goto('/profile')
  await page.getByRole('button', { name: 'Edit profile', exact: true }).click()
  const input = page.locator('.profile-name-field input')
  await input.fill('Keep this draft')
  state.malformed = true
  await page.evaluate(() => window.dispatchEvent(new Event('sensei-profile-updated')))
  const alert = page.locator('.profile-knowledge [role="alert"]')
  await expect(alert).toContainText('Could not open this section.')
  await expect(input).toHaveValue('Keep this draft')
  state.malformed = false
  const refreshed = page.waitForResponse(response => response.url().endsWith('/api/v1/profile'))
  await page.evaluate(() => window.dispatchEvent(new Event('sensei-profile-updated')))
  await refreshed
  await alert.getByRole('button', { name: 'Try again' }).click()
  await expect(page.locator('.profile-filters')).toBeVisible()
  await expect(input).toHaveValue('Keep this draft')
})

test('Profile retries an initial 503 without showing raw diagnostics or a false result', async ({ page }) => {
  const state = await personal(page)
  state.failProfile = true
  await page.goto('/profile')
  const panel = page.locator('.profile-feedback')
  await expect(panel.getByRole('alert')).toContainText('Could not load your profile')
  await expect(page.locator('body')).not.toContainText('fixture diagnostics')
  expect(state.profile).toBe(1)
  state.failProfile = false
  await panel.getByRole('button', { name: 'Try again' }).click()
  await expect(page.locator('.profile-person h2')).toHaveText('Developer alpha')
  expect(state.profile).toBe(2)
})
