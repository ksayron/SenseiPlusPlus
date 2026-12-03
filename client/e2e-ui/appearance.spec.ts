import { toggleNightAppearance } from './helpers/account-menu'
import { expect, test, type Page } from '@playwright/test'

const concept = {
  id: 'concept-1', key: 'delivery', name: 'Reliable message delivery',
  description: 'Explain retry boundaries, ownership and the limits of at-least-once delivery.',
  locale: 'en', difficulty: 'Intermediate', isActive: true, createdAt: '2026-10-01T09:00:00Z', versionToken: 'v1',
}
const topic = { concept, relations: [], materialVersions: ['material-1'], availableFamilies: 3 }
const episode = {
  id: 'episode-1', title: 'Made webhook retries observable', setting: 'PersonalProject', eventDate: '2026-10-01',
  role: 'Backend developer', summary: 'Traced duplicate delivery and documented the retry boundary.', isArchived: false,
}
const observation = {
  id: 'signal-1', conceptId: concept.id, aspect: 'Explained retry limits from memory',
  signalKind: 'Explanation', sourceKind: 'Declaration', assistance: 'None', status: 'Active', observedAt: '2026-10-01T09:00:00Z',
}
const experience = {
  id: 'entry-1', isArchived: false, revisions: [{ number: 1, title: 'A safer retry boundary',
    context: 'Investigated duplicated webhooks and made delivery failures inspectable.', role: 'Designed and implemented the retry policy',
    impactState: 'Qualitative', conceptIds: [concept.id], approvalState: 'Draft' }],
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
      '/api/v1/learning/reading-materials': [],
      '/api/v1/learning/code-checks': { focus: { specialization: '', stack: '' }, checks: [], concepts: [], recommendations: [] },
      '/api/v1/learning/topics/concept-1': topic,
      '/api/v1/evidence/knowledge/concept-1': { familyCount: 0, assistedCount: 0 },
      '/api/v1/learning/materials/material-1': { id: 'material-1', locale: 'en', blocks: [
        { kind: 'heading', text: 'Where retries belong' },
        { kind: 'paragraph', text: 'Keep each retry tied to an explicit delivery boundary.' },
        { kind: 'code', language: 'csharp', text: 'await DeliverAsync(message, cancellationToken);' },
      ] },
    }
    if (single[path]) return route.fulfill({ json: single[path] })
    let items: unknown[] = []
    if (path === '/api/v1/learning/concepts') items = [concept]
    if (path === '/api/v1/learning/topics') items = [topic]
    if (path === '/api/v1/work/episodes') items = [episode]
    if (path === '/api/v1/evidence/observations') items = [observation]
    if (path === '/api/v1/experience/entries') items = [experience]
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

test('failed goal saves retain input and allow recovery', async ({ page }) => {
  await page.goto('/learn')
  const input = page.getByLabel('Goal description')
  await input.fill('Keep this goal after failure')
  await page.getByLabel('Topic or learning path').selectOption('topic:concept-1')
  await page.getByRole('button', { name: 'Add goal', exact: true }).click()
  await expect(page.getByRole('alert')).toHaveText('Could not save. Please retry.')
  await expect(input).toHaveValue('Keep this goal after failure')
  await expect(page.getByLabel('Topic or learning path')).toHaveValue('topic:concept-1')
})

test('topic tabs support keyboard, URLs and technical content in both themes', async ({ page }, info) => {
  await page.goto('/learn/topics/concept-1?section=overview')
  const overview = page.getByRole('tab', { name: 'overview', exact: true })
  await expect(overview).toHaveAttribute('aria-selected', 'true')
  await overview.focus()
  await page.keyboard.press('ArrowRight')
  await page.keyboard.press('Enter')
  await expect(page).toHaveURL(/section=material/)
  await expect(page.getByRole('tabpanel', { name: 'material', exact: true })).toContainText('Where retries belong')
  for (const appearance of ['coastal', 'coastal-night']) {
    if (appearance === 'coastal-night') await toggleNightAppearance(page)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: `${process.env.SPA_SCREENSHOT_DIR ?? '../docs/ui/spa-screenshots'}/${info.project.name}-${appearance}-material.png`, fullPage: true })
  }
  await page.reload()
  await expect(page.getByRole('tab', { name: 'material', exact: true })).toHaveAttribute('aria-selected', 'true')
})

test('enlarged text and reduced motion keep learning actions available', async ({ page }) => {
  await page.emulateMedia({ reducedMotion: 'reduce' })
  await page.goto('/learn')
  await page.addStyleTag({ content: 'html { font-size: 200%; }' })
  await expect(page.getByLabel('Goal description')).toBeVisible()
  await expect(page.getByRole('link', { name: 'Browse topics', exact: true })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
})

test('action labels and identifying field boundaries meet contrast targets', async ({ page }) => {
  await page.goto('/learn')
  for (const appearance of ['coastal', 'coastal-night']) {
    if (appearance === 'coastal-night') await toggleNightAppearance(page)
    const action = page.getByRole('link', { name: 'Browse topics', exact: true })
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
    const ratio = await page.getByLabel('Goal description').evaluate(element => {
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
