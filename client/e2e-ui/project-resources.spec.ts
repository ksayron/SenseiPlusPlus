import { expect, test, type Page } from '@playwright/test'

async function fixture(page: Page, locale: 'en' | 'ru' = 'en') {
  const control = {
    employees: 0, failEmployees: true, permissions: [] as string[], failPermissions: false,
    direct: true, connected: true, incomplete: true, failDiscovery: false, version: 1,
  }
  const project = () => ({ id: 'project', name: 'StockLab', role: 'Lead', versionToken: 'v' + control.version })
  const members = Array.from({ length: 15 }, (_, i) => ({ id: 'm' + i, displayName: 'Member ' + i, role: i ? 'Developer' : 'Lead' }))
  const employees = Array.from({ length: 240 }, (_, i) => ({ id: 'm' + i, displayName: 'Member ' + i, email: 'member' + i + '@example.test' }))
  const repos = Array.from({ length: 12 }, (_, i) => ({ id: 'repo' + i, name: 'Source ' + i, providerManaged: true }))
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
  await page.route('**/api/v1/**', route => {
    const url = new URL(route.request().url()), path = url.pathname
    const json = (data: unknown) => route.fulfill({ json: data })
    const unavailable = () => route.fulfill({ status: 503, json: { title: 'Unavailable' } })
    const list = (items: unknown[]) => {
      const start = Number(url.searchParams.get('cursor') ?? 0)
      return json({ items: items.slice(start, start + 100), nextCursor: items.length > start + 100 ? String(start + 100) : null })
    }
    if (path.endsWith('/auth/me')) return json({ id: 'm0', displayName: 'Alex', email: 'alex@example.test', accountType: 'Work', organizationId: 'company', uiLocale: locale, timeZone: 'UTC' })
    if (path.endsWith('/interviews/access')) return json({ canConduct: false })
    if (path.endsWith('/organizations/current')) return json({ id: 'company', name: 'Smart Labs', isManager: false })
    if (path.endsWith('/projects')) return list(control.direct ? [project()] : [])
    if (path.endsWith('/projects/project')) return json(project())
    if (path.endsWith('/members')) return list(members)
    if (path.endsWith('/employees')) {
      control.employees++
      return control.failEmployees ? unavailable() : list(employees)
    }
    if (path.endsWith('/repository-links') || path.endsWith('/repository-options')) return list(repos)
    if (path.endsWith('/access')) {
      const repo = path.split('/').at(-2)!
      control.permissions.push(repo)
      if (control.failPermissions) return unavailable()
      return list([{ ...members[0], displayName: repo + ' user', active: true, effectiveAccess: true,
        permission: { source: 'GitLab', decision: 'Allowed', expiresAt: new Date(Date.now() + 120_000).toISOString() } }])
    }
    if (path.endsWith('/project-discovery')) return control.failDiscovery ? unavailable() :
      json({ connected: control.connected, incomplete: control.incomplete, projects: [] })
    return list([])
  })
  return control
}

for (const locale of ['en', 'ru'] as const) {
  test('Team works without the directory; only Add member loads it ' + locale, async ({ page }) => {
    const state = await fixture(page, locale)
    await page.goto('/work?project=project&section=team')
    await expect(page.getByText('Member 14', { exact: true })).toBeVisible()
    expect(state.employees).toBe(0)
    await page.getByRole('button', { name: locale === 'en' ? 'Add member' : 'Добавить участника', exact: true }).click()
    const dialog = page.getByRole('dialog')
    await expect(dialog.getByRole('alert')).toBeVisible()
    expect(state.employees).toBe(1)
    state.failEmployees = false
    await dialog.getByRole('button', {name: locale === 'en' ? 'Try again' : 'Попробовать ещё раз', exact:true}).click()
    await dialog.getByRole('combobox', { name: locale === 'en' ? 'Employee' : 'Сотрудник', exact: true }).click()
    await expect(page.getByRole('option', { name: 'Member 239 · member239@example.test' })).toHaveCount(1)
    await expect(page.getByRole('option', { name: 'Member 14 · member14@example.test' })).toHaveCount(0)
    expect(state.employees).toBe(4)
    await page.keyboard.press('Escape')
    await page.keyboard.press('Escape')
    await expect(page.getByText('Member 14', { exact: true })).toBeVisible()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  })

  test('12 linked repositories use only the selected matrix and isolate errors ' + locale, async ({ page }) => {
    const state = await fixture(page, locale)
    await page.goto('/settings?project=project&section=repositories')
    const picker = page.locator('.repository-picker select')
    await expect(picker).toBeVisible()
    expect(state.permissions).toEqual([])
    await picker.selectOption('repo7')
    await expect(page.getByText('repo7 user')).toBeVisible()
    expect(state.permissions).toEqual(['repo7'])
    state.failPermissions = true
    await picker.selectOption('repo4')
    await expect(page.locator('.repository-access').getByRole('alert')).toBeVisible()
    await expect(page.getByText('repo7 user')).toHaveCount(0)
    await expect(picker).toBeEnabled()
    state.failPermissions = false
    await picker.selectOption('repo0')
    await expect(page.getByText('repo0 user')).toBeVisible()
    expect(state.permissions).toEqual(['repo7', 'repo4', 'repo0'])
    await picker.selectOption('')
    await expect(page.getByRole('table')).toHaveCount(0)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  })
}

test('Permission rows fail closed if the project revision changes during the read', async ({ page }) => {
  const state = await fixture(page)
  await page.goto('/settings?project=project&section=repositories')
  const picker = page.locator('.repository-picker select')
  await expect(picker).toBeVisible()
  state.version++
  await picker.selectOption('repo3')
  await expect(page.locator('.repository-access').getByRole('alert')).toBeVisible()
  await expect(page.getByText('repo3 user')).toHaveCount(0)
  await page.getByRole('button', { name: 'Refresh project', exact: true }).click()
  await expect(page.getByText('repo3 user')).toBeVisible()
  expect(state.permissions).toEqual(['repo3', 'repo3'])
})

test('Discovery never treats partial, offline or disconnected as a verified empty result', async ({ page }) => {
  const state = await fixture(page)
  state.direct = false
  await page.goto('/work')
  await expect(page.getByText('No projects verified yet.')).toBeVisible()
  await expect(page.getByText('No projects assigned.')).toHaveCount(0)
  state.failDiscovery = true
  await page.getByRole('button', {name:'Refresh GitLab access'}).click()
  await expect(page.getByText('Could not check GitLab repository access.')).toBeVisible()
  await expect(page.getByText('No projects assigned.')).toHaveCount(0)
  state.failDiscovery = state.connected = state.incomplete = false
  await page.getByRole('button', {name:'Try again'}).click()
  await expect(page.getByText('GitLab is not connected.')).toBeVisible()
  await expect(page.getByText('No projects assigned.')).toHaveCount(0)
  state.connected = true
  await page.reload()
  await expect(page.getByText('No projects assigned.')).toBeVisible()
  state.incomplete = true
  await page.goto('/work?project=other&section=repositories')
  await expect(page.getByText('No repositories verified yet.')).toBeVisible()
  await expect(page.getByText('No GitLab repositories are visible to this account in this project.')).toHaveCount(0)
})

for (const reduced of [false, true]) test('Work motion is scoped, cancellable and respects reduced motion: ' + reduced, async ({ page }) => {
  const locale = reduced ? 'ru' : 'en'
  await fixture(page, locale)
  await page.emulateMedia({ reducedMotion: reduced ? 'reduce' : 'no-preference' })
  await page.addInitScript(() => {
    const selector = '[data-slot=dialog-overlay],[data-slot=dialog-content],.account-menu-popup,.context-help-popup'
    const record = (name: string) => {
      const data = document.documentElement.dataset
      data.motionTrace = (data.motionTrace ?? '') + name + ' '
    }
    document.addEventListener('animationstart', event => {
      if (event.target instanceof HTMLElement && event.target.matches(selector) && !event.target.hasAttribute('data-closed'))
        record(event.animationName)
    })
    // Under load the portal can unmount before a short exit's animationstart
    // bubbles to document. Observe the real CSS animations at the state change.
    new MutationObserver(records => {
      for (const { target } of records) {
        if (!(target instanceof HTMLElement) || !target.matches(selector) || !target.hasAttribute('data-closed')) continue
        for (const animation of target.getAnimations()) if (animation instanceof CSSAnimation) record(animation.animationName)
      }
    }).observe(document, { subtree: true, attributes: true, attributeFilter: ['data-closed'] })
  })
  const trace = () => page.evaluate(() => document.documentElement.dataset.motionTrace?.trim().split(' ').sort() ?? [])
  const check = async (names: string[]) => {
    // A quick Escape can cancel an entrance between frames. For a full lifecycle
    // assertion settle the actual CSS animations, not a guessed wall-clock delay.
    await page.locator('[data-slot=dialog-content],[data-slot=dialog-overlay],.account-menu-popup,.context-help-popup')
      .evaluateAll(nodes => Promise.all(nodes.flatMap(node => node.getAnimations().map(animation => animation.finished.then(() => undefined)))))
    await expect.poll(trace).toEqual(reduced ? [] : names.sort())
  }
  const reset = () => page.evaluate(() => { delete document.documentElement.dataset.motionTrace })
  await page.goto('/work?project=project&section=team')
  const add = page.getByRole('button', { name: reduced ? 'Добавить участника' : 'Add member', exact: true })
  const dialog = page.locator('[data-slot=dialog-content]')
  await add.focus()
  await add.press('Enter')
  await expect(dialog).toBeVisible()
  if (!reduced) await expect(dialog).toHaveCSS('animation-duration','0.32s')
  await expect(dialog.getByRole('alert')).toBeVisible()
  await expect.poll(() => dialog.evaluate(node => node.contains(document.activeElement))).toBe(true)
  await check(['work-surface-in', 'work-veil-in'])
  await page.keyboard.press('Escape')
  await expect(dialog).toHaveCount(0)
  await expect(page.locator('[data-slot=dialog-overlay]')).toHaveCount(0)
  await expect(add).toBeFocused()
  await check(['work-surface-in', 'work-veil-in', 'work-surface-out', 'work-veil-out'])
  await reset()
  const menu = page.locator('.account-menu-trigger')
  await menu.click()
  await expect(page.locator('.account-menu-popup')).toBeVisible()
  await check(['work-surface-in'])
  await page.keyboard.press('Escape')
  await expect(page.locator('.account-menu-popup')).toHaveCount(0)
  await expect(menu).toBeFocused()
  await check(['work-surface-in', 'work-surface-out'])

  await page.goto('/settings?project=project&section=repositories')
  const help = page.locator('.repository-access .context-help-trigger')
  await help.click()
  await expect(page.locator('.context-help-popup')).toBeVisible()
  await check(['work-surface-in'])
  await page.keyboard.press('Escape')
  await expect(page.locator('.context-help-popup')).toHaveCount(0)
  await expect(help).toBeFocused()
  await check(['work-surface-in', 'work-surface-out'])

  await page.goto('/learn')
  await menu.click()
  await expect(page.locator('.account-menu-popup')).toHaveCSS('animation-name','none')
  await page.keyboard.press('Escape')
  await expect(menu).toBeFocused()
  expect(await trace()).toEqual([])
})

for (const reduced of [false, true]) test('project tab, skeleton and dialog panel handoffs: ' + reduced, async ({ page }) => {
  await fixture(page)
  await page.emulateMedia({ reducedMotion: reduced ? 'reduce' : 'no-preference' })
  await page.route('**/api/v1/organizations/current', route => route.fulfill({ json: { id: 'company', name: 'Smart Labs', isManager: true } }))
  let release!: () => void
  const gate = new Promise<void>(resolve => { release = resolve })
  await page.route('**/projects/project/members*', async route => { await gate; await route.fallback() })
  await page.goto('/work?project=project&section=overview')
  const nav = page.locator('.v2-work-tabs')
  const team = nav.locator('a[href*="section=team"]')
  await expect(team).toBeVisible()
  await page.evaluate(() => document.addEventListener('animationstart', event => {
    if (event.animationName === 'spp-content-in' && (event.target as HTMLElement).matches('.project-v2-management'))
      document.documentElement.dataset.arrivals = (document.documentElement.dataset.arrivals ?? '') + 'x'
  }))
  await team.click()
  const active = page.locator(".v2-panel")
  await expect(active).toHaveCSS("animation-name", reduced ? "none" : "work-panel-in")
  if (!reduced) await expect(active).toHaveCSS("animation-duration", "0.4s")
  const skeleton = page.locator('.v2-content .spp-loading-shapes')
  let before
  try {
    await expect(skeleton).toBeVisible()
    await expect(skeleton).toHaveCSS('animation-name', reduced ? 'none' : 'spp-placeholder-in')
    expect(await team.evaluate(node => getComputedStyle(node, '::after').animationName)).toBe(reduced ? 'none' : 'work-tab-in')
    before = await nav.boundingBox()
  } finally { release() }
  const roster = page.locator('.project-v2-management')
  await expect(roster).toHaveCSS('animation-name', reduced ? 'none' : 'spp-content-in')
  if (!reduced) await expect(roster).toHaveCSS('animation-duration','0.4s')
  const add = roster.getByRole('button', {name: 'Add member', exact:true})
  await expect(add).toBeEnabled()
  await expect(skeleton).toHaveCount(0)
  expect(await nav.boundingBox()).toEqual(before)
  await roster.evaluate(node => Promise.all(node.getAnimations().map(a => a.finished.then(() => undefined))))
  const refreshed = page.waitForResponse(r => r.url().includes('/projects/project/members'))
  await page.evaluate(() => window.dispatchEvent(new Event('focus')))
  await refreshed
  await expect(add).toBeEnabled()
  expect(await page.evaluate(() => document.documentElement.dataset.arrivals ?? '')).toBe(reduced ? '' : 'x')
  await add.click()
  const panel = page.locator('[role=tabpanel]:not([inert])')
  await expect(panel).toHaveCSS('animation-name','none')
  const invite = page.getByRole('tab', { name: 'Invite new employee' })
  await invite.click()
  await expect(invite).toHaveAttribute('aria-selected', 'true')
  await expect(page.locator('[role=tabpanel]:visible')).toHaveCount(1)
  await expect(panel).toHaveCSS('animation-name', reduced ? 'none' : 'spp-content-in')
  await expect(panel.getByRole('textbox').first()).toBeEditable()
  await invite.press('ArrowLeft')
  await expect(page.getByRole('tab', {name:'Existing employee'})).toBeFocused()
  await page.keyboard.press('Escape')
  await expect(add).toBeFocused()
})


for (const reduced of [false, true]) test('GitLab discovery animates only added rows and verified details: ' + reduced, async ({page}) => {
  await fixture(page)
  await page.emulateMedia({ reducedMotion: reduced ? 'reduce' : 'no-preference' })
  let release!: () => void
  let pending = new Promise<void>(resolve => { release = resolve })
  let fail = false
  const projects = ['smart', 'project', 'smart'].map(id => ({
    id, name: id === 'smart' ? 'SmartSaved' : 'StockLab', repositories: [{ id: 1, name: 'API' }]
  }))
  await page.route('**/gitlab/project-discovery', async route => {
    await pending
    if (fail) return route.fulfill({ status: 503, json: {} })
    await route.fulfill({json:{connected: true, incomplete: false, projects}})
  })
  await page.goto('/work')
  const rows = page.locator('.v2-project-rows > li')
  const assigned = page.getByRole('link', {name:'StockLab'})
  const added = page.getByRole('link', {name:'SmartSaved'})
  await expect(assigned).toBeVisible()
  await expect(rows).toHaveCount(1)
  await assigned.focus()
  await page.evaluate(async () => {
    await document.fonts.ready
    await Promise.all(document.getAnimations().filter(a=>a instanceof CSSAnimation && !a.animationName.includes('spin')).map(a=>a.finished.catch(()=>{})))
    document.addEventListener('animationstart', event => {
      if (event.animationName === 'git-arrival') document.documentElement.dataset.gitEntries = (document.documentElement.dataset.gitEntries ?? '')+'x'
    })
  })
  const entries = () => page.evaluate(() => document.documentElement.dataset.gitEntries ?? '')
  const before = await assigned.boundingBox()
  release()
  await expect(added).toBeVisible()
  await expect(rows).toHaveCount(2)
  await expect(assigned).toBeFocused()
  expect(await assigned.boundingBox()).toEqual(before)
  await expect(rows.first()).toHaveCSS('animation-name','none')
  for (const target of [rows.last(), rows.first().locator('.v2-git-badge'), rows.first().locator('.v2-repo-count')])
    await expect(target).toHaveCSS('animation-name',reduced?'none':'git-arrival')
  if (!reduced) {
    await expect(rows.last()).toHaveCSS('animation-duration','0.4s')
    for (const target of ['.v2-git-badge', '.v2-repo-count'])
      await expect(rows.first().locator(target)).toHaveCSS('animation-duration','0.32s')
  }
  await expect(rows.last().locator('.v2-git-badge')).toHaveCSS('animation-name','none')
  await expect.poll(entries).toBe(reduced ? '' : 'xxx')
  await expect(added).toHaveAttribute('href',/project=smart&section=repositories/)
  await added.focus()
  projects.push(projects.shift()!)
  pending = new Promise<void>(resolve => {release = resolve})
  await page.evaluate(() => window.dispatchEvent(new Event('focus')))
  try {
    await expect(added).toHaveAttribute('aria-disabled','true')
    await expect(added).toBeFocused()
    await expect(rows).toHaveCount(2)
  } finally { release() }
  await expect(added).not.toHaveAttribute('aria-disabled','true')
  await expect(added).toBeFocused()
  const filter = page.getByRole('searchbox')
  await filter.fill('Stock')
  await expect(rows).toHaveCount(1)
  await filter.clear()
  await expect(rows).toHaveCount(2)
  await expect(rows.last()).toHaveCSS('animation-name','none')
  expect(await entries()).toBe(reduced ? '' : 'xxx')
  const refresh = page.getByRole('button',{name:'Refresh GitLab access'})
  await refresh.click()
  await expect(refresh).toBeVisible()
  await expect(added).toBeVisible()
  await expect(rows.first().locator('.v2-git-badge')).toHaveCSS('animation-name','none')
  await expect(rows.last()).toHaveCSS('animation-name','none')
  fail = true
  await page.evaluate(() => window.dispatchEvent(new Event('focus')))
  await expect(page.getByText('Could not check GitLab repository access.')).toBeVisible()
  await expect(added).toHaveCount(0)
  await expect(rows.locator('.v2-git-badge')).toHaveCount(0)
  await expect(assigned).toBeVisible()
})
