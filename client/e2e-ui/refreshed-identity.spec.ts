import { expect, test, type Locator, type Page } from '@playwright/test'

const concept = { id: 'delivery', key: 'delivery', name: 'Reliable message delivery', description: 'Explain retry boundaries and message ownership.', locale: 'en', difficulty: 'Intermediate', isActive: true }
const topic = { concept, relations: [], materialVersions: ['delivery-guide'], availableFamilies: 1 }
const material = { id: 'delivery-guide', title: 'Reliable delivery guide', summary: concept.description, locale: 'en', concepts: [concept], reading: { lastOpenedAt: null, isRead: false, isBookmarked: false, blockIndex: 0, version: 0 } }
const project = { id: 'stock', name: 'StockLab', summary: 'Matching and real-time market data.', role: 'Lead', versionToken: 'v1' }
const workAccount = { id: 'fixture-manager', accountType: 'Work', organizationId: 'smart', email: 'manager@example.test', displayName: 'Smart Labs manager', uiLocale: 'en', answerLanguage: 'en', timeZone: 'UTC' }
const fixtures: Record<string, unknown> = {
  '/api/v1/auth/me': workAccount,
  '/api/v1/auth/providers': [],
  '/api/v1/interviews/access': { canConduct: false },
  '/api/v1/organizations/current': { id: 'smart', name: 'Smart Labs', isManager: true, versionToken: 'v1' },
  '/api/v1/auth/company/recovery': { required: false },
  '/api/v1/organizations/smart/projects': { items: [project], nextCursor: null },
  '/api/v1/organizations/smart/projects/stock': project,
  '/api/v1/organizations/smart/gitlab/project-discovery': { projects: [], incomplete: false },
  '/api/v1/learning/reading-catalogue': { topics: [topic], materials: [material] },
  '/api/v1/learning/topics': { items: [topic], nextCursor: null },
  '/api/v1/learning/reading-materials': [material],
}

async function useFixtures(page: Page, signedIn: boolean, theme: string) {
  await page.addInitScript(mode => {
    localStorage.setItem('sensei:appearance:v1', mode)
    localStorage.setItem('sensei:locale:v1', 'en')
  }, theme)
  await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
  await page.route('**/api/v1/**', route => {
    const request = route.request()
    const path = new URL(request.url()).pathname
    if (!signedIn && path === '/api/v1/auth/me') return route.fulfill({ status: 401, json: {} })
    if (request.method() !== 'GET') return route.fulfill({ status: 503, json: {} })
    return route.fulfill({ json: fixtures[path] ?? { items: [], nextCursor: null } })
  })
}

async function textContrast(locator: Locator) {
  return locator.evaluate(element => {
    const canvas = document.createElement('canvas')
    canvas.width = canvas.height = 1
    const ctx = canvas.getContext('2d', { willReadFrequently: true })!
    const render = (colors: string[]) => {
      ctx.clearRect(0, 0, 1, 1)
      for (const color of colors) {
        ctx.fillStyle = color
        ctx.fillRect(0, 0, 1, 1)
      }
      return [...ctx.getImageData(0, 0, 1, 1).data].slice(0, 3)
    }
    const backgrounds = ['white']
    const ancestors: string[] = []
    for (let current: Element | null = element; current; current = current.parentElement) ancestors.push(getComputedStyle(current).backgroundColor)
    backgrounds.push(...ancestors.reverse())
    const luminance = (rgb: number[]) => rgb.map(v => v / 255)
      .map(v => v <= .04045 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4)
      .reduce((sum, v, i) => sum + v * [.2126, .7152, .0722][i], 0)
    const bg = luminance(render(backgrounds))
    const fg = luminance(render([...backgrounds, getComputedStyle(element).color]))
    return (Math.max(bg, fg) + .05) / (Math.min(bg, fg) + .05)
  })
}

async function focusVisible(locator: Locator) {
  await locator.focus()
  await expect(locator).toBeFocused()
  expect(await locator.evaluate(element => {
    const style = getComputedStyle(element)
    return element.matches(':focus-visible') && (style.outlineStyle !== 'none' && parseFloat(style.outlineWidth) > 0 || style.boxShadow !== 'none')
  })).toBe(true)
}

async function fits(page: Page) {
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
}

for (const theme of ['coastal', 'coastal-night'] as const) {
  test('Refreshed identity: sign-in ' + theme, async ({ page }, info) => {
    await useFixtures(page, false, theme)
    await page.goto('/')
    await expect(page.locator('.auth-form-panel')).toBeVisible()
    await expect(page.locator('html')).toHaveAttribute('data-theme', theme)
    const form = page.locator('.auth-form-panel form')
    const submit = form.getByRole('button', { name: 'Sign in', exact: true })
    await expect(submit).toBeVisible()
    expect(await textContrast(submit)).toBeGreaterThanOrEqual(4.5)
    await fits(page)
    await page.screenshot({ path: info.outputPath('sign-in-' + theme + '.png'), fullPage: true, animations: 'disabled' })
    await page.keyboard.press('Tab')
    await focusVisible(form.getByLabel('Email', { exact: true }))
    const dark = theme === 'coastal-night'
    await page.getByRole('button', { name: dark ? 'Light theme' : 'Dark theme' }).click()
    await expect(page.locator('html')).toHaveAttribute('data-theme', dark ? 'coastal' : 'coastal-night')
    await fits(page)
  })

  test('Refreshed identity: Work and Library ' + theme, async ({ page }, info) => {
    await useFixtures(page, true, theme)
    await page.goto('/work')
    await expect(page.getByRole('heading', { level: 1 })).toHaveCount(1)
    await expect(page.getByRole('link', { name: /StockLab/ })).toBeVisible()
    await expect(page.locator('html')).toHaveAttribute('data-theme', theme)
    await fits(page)
    await page.screenshot({ path: info.outputPath('work-' + theme + '.png'), fullPage: true, animations: 'disabled' })
    const create = page.getByRole('button', {name: 'Create project', exact:true})
    const checkPrimary = async (button: Locator) => {
      const colors = await button.evaluate(el => { const s=getComputedStyle(el); return [s.color,s.backgroundColor] })
      const ratio = await textContrast(button)
      console.log('primary CTA', theme, colors.join(' on '), ratio.toFixed(2))
      expect(ratio).toBeGreaterThanOrEqual(4.5)
    }
    await checkPrimary(create)
    await create.click()
    await checkPrimary(page.getByRole('dialog').getByRole('button',{name:'Create project',exact:true}))
    await page.keyboard.press('Escape')
    const nav = page.getByRole('navigation', { name: 'Main navigation' })
    const disclosure = page.getByRole('button', { name: 'Workspace navigation', exact: true })
    if (await disclosure.isVisible()) {
      await page.keyboard.press('Tab')
      await focusVisible(disclosure)
      await page.keyboard.press('Enter')
      await expect(nav).toBeVisible()
    }
    const active = nav.locator('[aria-current=page]')
    await expect(active).toHaveCount(1)
    expect(await textContrast(active)).toBeGreaterThanOrEqual(4.5)
    if (await disclosure.isVisible()) {
      await focusVisible(active)
      await page.keyboard.press('Escape')
      await expect(disclosure).toBeFocused()
      await expect(nav).toBeHidden()
    }
    await page.goto('/learn/materials')
    const search = page.getByLabel('Search materials', { exact: true })
    await expect(search).toBeVisible()
    await expect(page.getByText('Reliable message delivery', { exact: true })).toBeVisible()
    await fits(page)
    await page.screenshot({ path: info.outputPath('library-' + theme + '.png'), fullPage: true, animations: 'disabled' })
    await page.keyboard.press('Tab')
    await focusVisible(search)
    expect(await textContrast(page.getByText('Search materials', { exact: true }))).toBeGreaterThanOrEqual(4.5)
  })
}

