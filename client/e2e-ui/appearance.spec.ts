import { toggleNightAppearance } from './helpers/account-menu'
import { expect, test, type Page } from '@playwright/test'

const concept = {
  id: 'concept-1', key: 'delivery', name: 'Reliable message delivery',
  description: 'Explain retry boundaries, ownership and the limits of at-least-once delivery.',
  locale: 'en', difficulty: 'Intermediate', isActive: true, createdAt: '2026-10-01T09:00:00Z', versionToken: 'v1',
}
const topic = { concept, relations: [], materialVersions: ['material-1'], availableFamilies: 3 }
const material = { id: 'material-1', title: 'Reliable delivery guide', summary: concept.description, locale: 'en', concepts: [concept], reading: { lastOpenedAt: null, isRead: false, isBookmarked: false, blockIndex: 0, version: 0 } }
const observation = {
  id: 'signal-1', conceptId: concept.id, aspect: 'Explained retry limits from memory',
  signalKind: 'Explanation', sourceKind: 'Declaration', assistance: 'None', status: 'Active', observedAt: '2026-10-01T09:00:00Z',
}

async function fixtures(page: Page) {
  await page.route('**/health', route => route.fulfill({ json: { status: 'Healthy' } }))
  await page.route('**/api/v1/**', route => {
    const path = new URL(route.request().url()).pathname.replace(/\/$/, '')
    if (path.endsWith('/import')) return route.fulfill({ status: 404 })
    if (path === '/api/v1/learning/material-views') return route.fulfill({ status: 204 })
    if (route.request().method() !== 'GET') return route.fulfill({ status: 503, json: { detail: 'Could not save. Please retry.' } })
    const single: Record<string, unknown> = {
      '/api/v1/auth/me': { id: 'appearance-owner', email: 'appearance@example.test', displayName: 'Appearance test' },
      '/api/v1/auth/csrf': { token: 'appearance-csrf' },
      '/api/v1/profile': { account: { displayName: 'Appearance test', email: 'appearance@example.test', createdAt: '2026-09-03T09:00:00Z' }, focus: { specialization: '', stack: '' }, statistics: { assessedTopics: 0, totalTopics: 1, codeChecks: 0 }, topics: [], recentChanges: [], updatedAt: '2026-12-02T09:00:00Z' },
      '/api/v1/learning/reading-catalogue': { topics: [topic], materials: [material] },
      '/api/v1/learning/reading-materials': [material],
      '/api/v1/learning/code-checks': { focus: { specialization: '', stack: '' }, checks: [], concepts: [], recommendations: [] },
      '/api/v1/learning/topics/concept-1': topic,
      '/api/v1/evidence/knowledge/concept-1': { familyCount: 0, assistedCount: 0 },
      '/api/v1/learning/reading-materials/material-1': { material, blocks: [
        { kind: 'heading', text: 'Where retries belong' },
        { kind: 'paragraph', text: 'Keep each retry tied to an explicit delivery boundary.' },
        { kind: 'code', language: 'csharp', text: 'await DeliverAsync(message, cancellationToken);' },
      ] },
    }
    if (single[path]) return route.fulfill({ json: single[path] })
    let items: unknown[] = []
    if (path === '/api/v1/learning/concepts') items = [concept]
    if (path === '/api/v1/learning/topics') items = [topic]
    if (path === '/api/v1/evidence/observations') items = [observation]
    return route.fulfill({ json: { items, nextCursor: null } })
  })
}

test.beforeEach(async ({ page }) => { await fixtures(page) })

test('workspace navigation stays available through a keyboard disclosure on narrow screens', async ({ page }) => {
  await page.goto('/learn')
  const toggle = page.getByRole('button', { name: 'Workspace navigation', exact: true })
  const navigation = page.getByRole('navigation', { name: 'Main navigation' })
  if (page.viewportSize()!.width > 850) {
    await expect(toggle).toBeHidden()
    await expect(navigation).toBeVisible()
    return
  }
  await expect(toggle).toHaveAttribute('aria-expanded', 'false')
  await expect(navigation).toBeHidden()
  await toggle.focus()
  await page.keyboard.press('Enter')
  await expect(toggle).toHaveAttribute('aria-expanded', 'true')
  await expect(navigation).toBeVisible()
  await navigation.getByRole('link', { name: /^Profile/ }).focus()
  await page.keyboard.press('Escape')
  await expect(toggle).toBeFocused()
  await expect(navigation).toBeHidden()
  await toggle.click()
  await navigation.getByRole('link', { name: /^Profile/ }).click()
  await expect(page).toHaveURL('/profile')
  await expect(toggle).toHaveAttribute('aria-expanded', 'false')
  await expect(page.locator('h1')).toBeFocused()
})

test('all workspace routes reflow in both appearances', async ({ page }, info) => {
  const errors: string[] = []
  page.on('pageerror', error => errors.push(error.message))
  for (const appearance of ['coastal', 'coastal-night']) {
    await page.goto('/')
    if (appearance === 'coastal-night') await toggleNightAppearance(page)
    for (const route of ['/', '/learn', '/learn/topics', '/profile']) {
      await page.goto(route)
      await expect(page.locator('h1')).toBeVisible()
      await expect(page.locator('html')).toHaveAttribute('data-theme', appearance)
      const navigation = page.getByRole('button', { name: 'Workspace navigation', exact: true })
      if (await navigation.isVisible()) await navigation.click()
      await expect(page.getByRole('navigation', { name: 'Main navigation' }).locator('[aria-current=page]')).toHaveCount(1)
      if (await navigation.isVisible()) await navigation.click()
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
      await page.screenshot({ path: `${process.env.SPA_SCREENSHOT_DIR ?? '../docs/ui/spa-screenshots'}/${info.project.name}-${appearance}-${route.slice(1) || 'today'}.png`, fullPage: true })
    }
  }
  expect(errors).toEqual([])
})

test('appearance preserves task input, route and reload preference', async ({ page }) => {
  await page.goto('/profile')
  await page.getByRole('button', { name: 'Edit profile', exact: true }).click()
  const input = page.getByLabel('Display name', { exact: true })
  await input.fill('Unsaved developer name')
  await toggleNightAppearance(page)
  await expect(input).toHaveValue('Unsaved developer name')
  await expect(page).toHaveURL(/\/profile$/)
  await expect(page.locator('html')).toHaveClass('dark')
  await expect(page.locator('.account-menu-trigger')).toBeFocused()
  await page.reload()
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'coastal-night')
})

test('failed profile saves retain input and allow recovery', async ({ page }) => {
  let attempts = 0
  await page.route('**/api/v1/profile', route => {
    if (route.request().method() !== 'PUT') return route.fallback()
    expect(route.request().postDataJSON().displayName).toBe('Updated developer')
    return ++attempts === 1 ? route.fulfill({ status: 503 }) : route.fulfill({ json: {} })
  })
  await page.goto('/profile')
  await page.getByRole('button', { name: 'Edit profile' }).click()
  const input = page.getByLabel('Display name', { exact: true })
  await input.fill('Updated developer')
  const save = page.getByRole('button', { name: 'Save profile' })
  await save.click()
  await expect(page.getByRole('alert').filter({ hasText: 'Could not save your profile' })).toBeVisible()
  await expect(input).toHaveValue('Updated developer')
  await save.click()
  await expect(input).toBeHidden()
  expect(attempts).toBe(2)
})

test('material library supports keyboard, URLs and technical content in both themes', async ({ page }, info) => {
  await page.goto('/learn/topics/concept-1')
  const guide = page.getByRole('link', { name: /Reliable delivery guide/ })
  await guide.focus()
  await expect(guide).toBeFocused()
  await page.keyboard.press('Enter')
  await expect(page).toHaveURL(/learn\/materials\/material-1/)
  await expect(page.getByRole('heading', { name: 'Where retries belong' })).toBeVisible()
  await expect(page.locator('code')).toHaveText('await DeliverAsync(message, cancellationToken);')
  for (const appearance of ['coastal', 'coastal-night']) {
    if (appearance === 'coastal-night') await toggleNightAppearance(page)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: `${process.env.SPA_SCREENSHOT_DIR ?? '../docs/ui/spa-screenshots'}/${info.project.name}-${appearance}-material.png`, fullPage: true })
  }
  await page.reload()
  await expect(page.getByRole('heading', { name: 'Where retries belong' })).toBeVisible()
})

test('enlarged text and reduced motion keep learning actions available', async ({ page }) => {
  await page.emulateMedia({ reducedMotion: 'reduce' })
  await page.goto('/learn')
  await page.addStyleTag({ content: 'html { font-size: 200%; }' })
  await page.getByRole('link', { name: 'Open material library', exact: true }).click()
  await expect(page.getByLabel('Search materials')).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
})

test('action labels and identifying field boundaries meet contrast targets', async ({ page }) => {
  await page.goto('/learn')
  for (const appearance of ['coastal', 'coastal-night']) {
    if (appearance === 'coastal-night') await toggleNightAppearance(page)
    await page.goto('/learn')
    const action = page.getByRole('link', { name: 'Open material library', exact: true })
    for (const hover of [false, true]) {
      if (hover) await action.hover()
      // Measure the requested appearance after CSS transitions finish.
      await action.evaluate(element => Promise.all(element.getAnimations().map(animation => animation.finished)))
      const ratio = await action.evaluate(element => {
        const luminance = (color: string) => {
          const rgb = color.match(/[\d.]+/g)!.slice(0, 3).map(Number).map(value => {
            const v = value / 255
            return v <= .04045 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4
          })
          return rgb[0] * .2126 + rgb[1] * .7152 + rgb[2] * .0722
        }
        const style = getComputedStyle(element)
        const a = luminance(style.color), b = luminance(style.backgroundColor)
        return (Math.max(a, b) + .05) / (Math.min(a, b) + .05)
      })
      expect(ratio).toBeGreaterThanOrEqual(4.5)
    }
    await action.click()
    const ratio = await page.getByLabel('Search materials').evaluate(element => {
      const luminance = (color: string) => {
        const rgb = color.match(/[\d.]+/g)!.slice(0, 3).map(Number).map(value => {
          const v = value / 255
          return v <= .04045 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4
        })
        return rgb[0] * .2126 + rgb[1] * .7152 + rgb[2] * .0722
      }
      const style = getComputedStyle(element)
      const a = luminance(style.borderColor), b = luminance(style.backgroundColor)
      return (Math.max(a, b) + .05) / (Math.min(a, b) + .05)
    })
    expect(ratio).toBeGreaterThanOrEqual(3)
    await page.keyboard.press('Escape')
    await page.getByRole('heading', { level: 1 }).hover()
  }
})
