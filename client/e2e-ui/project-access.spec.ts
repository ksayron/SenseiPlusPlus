import { readFileSync } from 'node:fs'
import { expect, test, type Page } from '@playwright/test'
const ru: Record<string, string> = JSON.parse(readFileSync(new URL('../src/i18n/ru.json', import.meta.url), 'utf8'))
const en: Record<string, string> = JSON.parse(readFileSync(new URL('../src/i18n/en.json', import.meta.url), 'utf8'))

async function setup(page: Page, locale: 'en' | 'ru' = 'en') {
  const control = { manager: false, linked: false, providerManaged: false, assigned: true, role: 'Lead', version: 1, fail: false, conflict: false, denyGrant: false, writes: 0,
    expiry: new Date(Date.now() + 240_000).toISOString() }
  const errors: string[] = []
  page.on('pageerror', error => errors.push(error.message))
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  const text = (key: string) => locale === 'ru' ? ru[key] ?? key : en[key] ?? key
  const project = () => ({ id: 'product', name: 'Purchasing platform', summary: 'Supplier quotations and approvals.', role: control.role, versionToken: `version-${control.version}` })
  const members = [
    { id: 'lead', displayName: 'Alex Morgan', role: 'Lead' },
    { id: 'developer', displayName: 'Blair — разработчик корпоративной платформы', role: 'Developer' },
    { id: 'expired', displayName: 'Casey', role: 'Developer' },
    { id: 'observer', displayName: 'Robin', role: 'Observer' },
  ]
  await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
  await page.route('**/api/v1/**', async route => {
    const request = route.request(), path = new URL(request.url()).pathname.replace(/\/$/, '')
    const account = { id: 'lead', displayName: 'Alex Morgan', email: 'lead@example.test', accountType: 'Work', organizationId: 'company', uiLocale: locale, answerLanguage: 'en', timeZone: 'UTC' }
    const envelope = (items: unknown[]) => route.fulfill({ json: { items, nextCursor: null } })
    if (path === '/api/v1/auth/me') return route.fulfill({ json: account })
    if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'csrf' } })
    if (path === '/api/v1/organizations/current') return route.fulfill({ json: { id: 'company', name: 'Example Engineering', isManager: control.manager, versionToken: 'company-1' } })
    if (path === '/api/v1/organizations/company/projects') return envelope([project()])
    if (path === '/api/v1/organizations/company/employees') return envelope(members.map(member => ({ ...member, email: `${member.id}@example.test` })))
    if (path === '/api/v1/organizations/company/projects/product') return control.fail
      ? route.fulfill({ status: 403, json: { title: 'Access denied' } }) : route.fulfill({ json: project() })
    if (path.endsWith('/members') && request.method() === 'GET') return envelope(members)
    if (path.endsWith('/repository-options')) return envelope([{ id: 'repo', name: 'Platform monorepo' }])
    if (path.endsWith('/review-rules')) return route.fulfill({ json: { versionToken: project().versionToken, rules: { schemaVersion: 1, organizationId: 'company', projectId: 'product', revision: 0,
      settings: { instruction: '', guidelines: '', useCodeStyleFile: false, allowRepositoryContext: false, wikiLinks: [] }, createdBy: null, createdAt: null } } })
    if (path.endsWith('/repository-links')) return envelope(control.linked ? [{ providerManaged: control.providerManaged, id: 'repo', name: 'Platform monorepo' }] : [])
    if (path.endsWith('/repositories')) return envelope(control.linked && control.role !== 'Observer' && new Date(control.expiry).getTime() > Date.now()
      ? [{ id: 'repo', name: 'Platform monorepo', remote: 'https://gitlab.com/example/platform.git', permissionExpiresAt: control.expiry }] : [])
    if (path.endsWith('/access')) return envelope(members.map(member => ({
      ...member, active: true, assigned: member.id === 'observer' ? false : member.id === 'developer' ? control.assigned : true,
      permission: { source: 'GitLab.com', decision: member.id === 'lead' ? 'Allowed' : member.id === 'developer' ? 'Denied' : 'Unknown',
        reason: member.id === 'developer' ? 'permission_denied' : member.id === 'expired' ? 'verification_expired' : 'connection_required',
        checkedAt: new Date(Date.now() - 60_000).toISOString(), expiresAt: member.id === 'lead' ? control.expiry : null },
      effectiveAccess: member.id === 'lead',
    })))
    if (request.method() !== 'GET' && /\/(repository-links|repositories)\/repo/.test(path)) {
      control.writes++
      if (control.denyGrant && request.method() === 'PUT' && path.endsWith('/members/developer'))
        return route.fulfill({ status: 403, json: { detail: 'Repository permission is not verified.' } })
      if (control.conflict) { control.conflict = false; control.version++; return route.fulfill({ status: 412, json: { title: 'Precondition failed' } }) }
      if (path.endsWith('/repository-links/repo')) control.linked = request.method() !== 'DELETE'
      if (path.endsWith('/members/developer')) control.assigned = request.method() !== 'DELETE'
      control.version++; return route.fulfill({ json: project() })
    }
    return envelope([])
  })
  const open = async () => { await page.goto('/work'); await page.getByRole('link', { name: 'Purchasing platform', exact: true }).click(); await page.getByRole('link',{name:locale==='ru'?'Настройки проекта':'Project settings'}).click() }
  return { control, errors, text, open }
}

for (const locale of ['en', 'ru'] as const) {
  test(`lead links a registered repository and removes a denied assignment (${locale})`, async ({ page }, testInfo) => {
    const { control, errors, text, open } = await setup(page, locale)
    await open()
    await expect(page.getByRole('button', { name: text('Repository registry'), exact: true })).toHaveCount(0)
    await page.getByRole('button', { name: text('Link repository'), exact: true }).click()
    await page.locator('.repository-picker select').selectOption('repo')
  const table = page.getByRole('table', { name: 'Platform monorepo' })
    await expect(table).toBeVisible()
    await expect(table.getByRole('rowheader')).toHaveCount(4)
    await page.locator('.repository-picker select').focus()
    await page.keyboard.press('Tab')
    await expect(table.getByRole('button', { name: text('Remove assignment for {name}').replace('{name}', 'Alex Morgan'), exact: true })).toBeFocused()
    await expect(table.getByText(text('GitLab denied repository access.'), { exact: true })).toBeVisible()
    await expect(table.getByText(text('GitLab check expired.'), { exact: true })).toBeVisible()
    await expect(table.getByText(text('Source: {source}').replace('{source}', 'GitLab.com'), { exact: true })).toHaveCount(4)
    const denied = table.getByRole('row').filter({ has: page.getByText('Blair — разработчик корпоративной платформы', { exact: true }) })
    await denied.getByRole('button', { name: text('Remove assignment for {name}').replace('{name}', 'Blair — разработчик корпоративной платформы'), exact: true }).click()
    const confirm = page.getByRole('alertdialog')
    await expect(confirm).toContainText('Blair')
    await expect(confirm).toContainText('Platform monorepo')
    await expect(confirm.getByRole('button', { name: text('Cancel') })).toBeFocused()
    await page.keyboard.press('Escape')
    const remove = denied.getByRole('button', { name: /Blair/ })
    await expect(remove).toBeFocused()
    expect(control.writes).toBe(1)
    await remove.click()
    await expect(confirm).toHaveCSS('opacity','1')
    expect(await confirm.evaluate(dialog => dialog.scrollWidth <= dialog.clientWidth)).toBe(true)
    await page.screenshot({ path: testInfo.outputPath('assignment-dialog.png') })
    await confirm.getByRole('button', { name: text('Remove assignment'), exact: true }).click()
    await expect(denied.getByRole('cell').first()).toContainText(text('Not assigned'))
    expect(control.writes).toBe(2)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: testInfo.outputPath(`project-access-${locale}.png`), fullPage: true })
    control.denyGrant = true
    await denied.getByRole('button', { name: text('Grant repository access to {name}').replace('{name}', 'Blair — разработчик корпоративной платформы'), exact: true }).click()
    await expect(page.locator('[data-tone=error]')).toContainText(text('Repository permission is not verified.'))
    await expect(denied.getByRole('cell').first()).toContainText(text('Not assigned'))
    expect(control.writes).toBe(3)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.getByRole('button', { name: text('Unlink repository'), exact: true }).click()
    await expect(page.getByText(text('Unlinking removes repository assignments in this project.'), { exact: true })).toBeVisible()
    await expect(confirm).toContainText('Platform monorepo')
    await expect(confirm).toContainText('Purchasing platform')
    await confirm.getByRole('button', { name: text('Cancel'), exact: true }).click()
    expect(control.writes).toBe(3)
    await page.getByRole('button', { name: text('Unlink repository'), exact: true }).click()
    await confirm.getByRole('button', { name: text('Confirm unlink repository'), exact: true }).click()
    await expect(table).toHaveCount(0)
    expect(errors).toEqual([])
  })
}

test('focus revalidation clears privileged data after role revocation or failed reads', async ({ page }) => {
  const fixture = await setup(page); fixture.control.linked = true
  await fixture.open()
  await page.locator('.repository-picker select').selectOption('repo')
  await expect(page.getByRole('table')).toBeVisible()
  fixture.control.role = 'Developer'
  await page.evaluate(() => window.dispatchEvent(new Event('focus')))
  await expect(page.getByRole('table')).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Save project', exact: true })).toHaveCount(0)
  fixture.control.role = 'Lead'
  await page.getByRole('button', { name: 'Refresh project', exact: true }).click()
  await page.locator('.repository-picker select').selectOption('repo')
  await expect(page.getByRole('table')).toBeVisible()
  fixture.control.fail = true
  await page.evaluate(() => window.dispatchEvent(new Event('focus')))
  await expect(page.getByRole('table')).toHaveCount(0)
  await expect(page.getByRole('alert')).toHaveText('Could not load project. Refresh the project to try again.')
})

test('stale project mutations refresh data without replaying the write', async ({ page }) => {
  const fixture = await setup(page); fixture.control.linked = true; fixture.control.conflict = true
  await fixture.open()
  await page.locator('.repository-picker select').selectOption('repo')
  const table = page.getByRole('table')
  await table.getByRole('button', { name: 'Remove assignment for Blair — разработчик корпоративной платформы', exact: true }).click()
  await page.getByRole('alertdialog').getByRole('button',{name:'Remove assignment',exact:true}).click()
  await expect(page.locator('[data-tone=error]')).toContainText('Project changed. Review the current data before trying again.')
  await expect(table.getByRole('button', { name: 'Remove assignment for Blair — разработчик корпоративной платформы', exact: true })).toBeEnabled()
  expect(fixture.control.writes).toBe(1); expect(fixture.control.assigned).toBe(true)
})

test('Team draft survives refreshing an unchanged project', async ({ page }) => {
  await setup(page)
  await page.goto('/settings?project=product&section=general')
  const name = page.getByLabel('Project name', { exact: true })
  await name.fill('Unsaved project name')
  await page.getByRole('button', { name: 'Refresh project', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Save project', exact: true })).toBeEnabled()
  await expect(name).toHaveValue('Unsaved project name')
})

test('verification expiry stops showing available access', async ({ page }) => {
  // Advance the browser clock only after the verified grant is actually displayed.
  // The API fixture still returns its original grant, so the UI must enforce expiry.
  const now = Date.now() + 60_000
  await page.clock.install({time: new Date(now - 1000)})
  await page.clock.pauseAt(new Date(now))
  const fixture = await setup(page); fixture.control.linked = true
  fixture.control.expiry = new Date(now + 10_000).toISOString()
  await fixture.open()
  await page.locator('.repository-picker select').selectOption('repo')
  const table = page.getByRole('table')
  await expect(table.getByText('Available', { exact: true })).toBeVisible()
  const remote = page.getByText('https://gitlab.com/example/platform.git', {exact:true})
  await expect(remote).toBeVisible()
  await page.clock.runFor(10_001)
  await expect(table.getByText('Available', { exact: true })).toHaveCount(0)
  await expect(page.getByText('https://gitlab.com/example/platform.git', { exact: true })).toHaveCount(0)
  await expect(table.getByText('GitLab check expired.', { exact: true })).toHaveCount(2)
})

for (const manager of [true, false]) {
  test('Empty registry next step for ' + (manager ? 'manager' : 'lead'), async ({ page }) => {
    const f = await setup(page)
    await page.route('**/api/v1/organizations/current', route => route.fulfill({ json: { id: 'company', name: 'Example Engineering', isManager: manager } }))
    await page.route('**/repository-options*', route => route.fulfill({ json: { items: [], nextCursor: null } }))
    await f.open()
    const action = page.getByRole('link', { name: 'Import or register a repository' })
    if (manager) {
      await action.click()
      await expect(page).toHaveURL(/section=integrations&integration=gitlab/)
      await page.getByRole('tab',{name:'Import',exact:true}).click()
      await expect(page.getByRole('heading', { name: 'Import from GitLab' })).toBeVisible()
    } else {
      await expect(action).toHaveCount(0)
      await expect(page.getByText('No registered repositories. Contact the organization manager.')).toBeVisible()
    }
    expect(f.control.writes).toBe(0)
  })
}

for (const locale of ['en','ru'] as const) test('provider authority handles allowed and denied without duplicate assignment '+locale, async ({page})=>{
  const {control,text}=await setup(page,locale);control.linked=true;control.providerManaged=true;control.assigned=false
  await page.goto('/settings?project=product&section=repositories')
  await page.locator('.repository-picker select').selectOption('repo')
  const table=page.locator('.repository-access-table')
  await expect(table.getByRole('row').filter({hasText:'Alex Morgan'})).toContainText(text('Available'))
  await expect(table.getByRole('row').filter({hasText:'Blair'})).toContainText(text('GitLab denied repository access.'))
  await expect(table.getByRole('button')).toHaveCount(0)
  const help=page.locator('.repository-access .context-help-trigger')
  const tip=page.locator('.context-help-popup')
  await expect(tip).toHaveCount(0)
  await help.focus()
  await page.keyboard.press('Enter')
  await expect(tip).toContainText(locale==='en'?'GitLab controls access':'GitLab')
  await page.keyboard.press('Escape')
  await expect(tip).toHaveCount(0)
  await expect(help).toBeFocused()
  await help.click()
  await expect(tip).toBeVisible()
  await page.getByRole('heading',{name:text('Repository access'),exact:true}).click()
  await expect(tip).toHaveCount(0)
  await expect(page.locator('.repository-access a')).toHaveAttribute('href','/settings?section=integrations&integration=gitlab')
  expect(control.writes).toBe(0)
})

test('Team assignment roster aligns controls and keeps per-member edits independent', async ({page}, info) => {
  const {errors} = await setup(page)
  const writes: string[] = []
  await page.route('**/projects/product/members/observer', async route => {
    writes.push(route.request().method() + ':' + (route.request().postDataJSON()?.role ?? ''))
    await route.fulfill({json:{}})
  })
  await page.goto('/work')
  await page.getByRole('link',{name:'Purchasing platform',exact:true}).click()
  await page.getByRole('navigation',{name:'Project navigation'}).getByRole('link',{name:'Team',exact:true}).click()
  await expect(page).toHaveURL('/work?project=product&section=team')
  await expect(page.getByRole('link',{name:'Project settings'})).toHaveCount(0)
  const roster=page.getByRole('list',{name:'Direct project assignments'})
  const row=roster.getByRole('listitem').filter({hasText:'Robin'})
  const role=row.getByRole('combobox',{name:'Project role: Robin'})
  await expect(role).toHaveValue('Observer')
  const name=await row.getByText('Robin',{exact:true}).boundingBox(), field=await role.boundingBox()
  expect(name).toBeTruthy(); expect(field).toBeTruthy()
  if ((page.viewportSize()?.width ?? 0)>1000) {
    expect(field!.x).toBeGreaterThan(name!.x+name!.width)
    expect(Math.abs(name!.y+name!.height/2-field!.y-field!.height/2)).toBeLessThan(3)
  } else if ((page.viewportSize()?.width ?? 0)<400) expect(field!.y).toBeGreaterThan(name!.y)
  expect(await roster.evaluate(el=>el.scrollWidth<=el.clientWidth+1)).toBe(true)
  await roster.screenshot({path:info.outputPath('team-roster.png')})
  await expect(row.getByRole('button',{name:'Save role'})).toBeDisabled()
  await role.selectOption('Developer')
  await expect(roster.getByRole('combobox',{name:'Project role: Alex Morgan'})).toHaveValue('Lead')
  await row.getByRole('button',{name:'Save role',exact:true}).click()
  await expect.poll(()=>writes).toEqual(['PUT:Developer'])
  await expect(row.getByRole('button',{name:'Remove from project: Robin'})).toHaveAttribute('data-variant','destructive')
  await row.getByRole('button',{name:'Remove from project: Robin'}).click()
  const dialog=page.getByRole('dialog',{name:'Remove from project: Robin'})
  await expect(dialog.getByRole('button',{name:'Cancel'})).toBeFocused()
  await dialog.getByRole('button',{name:'Cancel'}).click()
  await expect(row.getByRole('button',{name:'Remove from project: Robin'})).toBeFocused()
  expect(writes).toEqual(['PUT:Developer'])
  await row.getByRole('button',{name:'Remove from project: Robin'}).click()
  await expect(dialog.getByRole('button',{name:'Remove from project',exact:true})).toHaveAttribute('data-variant','destructive')
  await dialog.getByRole('button',{name:'Remove from project',exact:true}).click()
  await expect.poll(()=>writes).toEqual(['PUT:Developer','DELETE:'])
  await expect(page.getByRole('heading',{name:'Direct project assignments'})).toBeFocused()
  expect(errors).toEqual([])
})

for (const locale of ['en', 'ru'] as const) test('Team role edits report one colored notification per server result: '+locale, async ({page},info)=>{
  const {errors,text}=await setup(page,locale)
  let tries=0
  await page.route('**/projects/product/members/observer',async route=>{
    tries++
    await route.fulfill(tries===1?{status:400,json:{detail:'Invalid role selection.'}}:{json:{}})
  })
  await page.goto('/work')
  await page.getByRole('link',{name:'Purchasing platform',exact:true}).click()
  await page.getByRole('navigation',{name:text('Project navigation')}).getByRole('link',{name:text('Team'),exact:true}).click()
  await expect(page).toHaveURL('/work?project=product&section=team')
  await expect(page.getByRole('link',{name:locale==='ru'?'Настройки проекта':'Project settings'})).toHaveCount(0)
  const row=page.getByRole('listitem').filter({has:page.getByRole('combobox',{name:text('Project role')+': Robin'})})
  const save=row.getByRole('button',{name:text('Save role')})
  await row.getByRole('combobox').selectOption('Developer')
  await save.click()
  const error=page.locator('.v2-org-toast[data-tone="error"]')
  await expect(error).toHaveCount(1)
  await expect(error).toHaveAttribute('role','alertdialog')
  await expect(error).toHaveCSS('background-color','rgb(57, 43, 45)')
  await expect(page.locator('.v2-org-toast[data-tone="success"]')).toHaveCount(0)
  await expect(save).toBeEnabled()
  await save.click()
  const success=page.locator('.v2-org-toast[data-tone="success"]')
  await expect(success).toHaveCount(1)
  await expect(success).toHaveAttribute('role','dialog')
  await expect(success).toHaveCSS('background-color','rgb(36, 51, 43)')
  await expect(success).toContainText(locale==='ru'?'Роль в проекте сохранена.':'Project role saved.')
  for (const [toast,ink] of [[error,'rgb(248, 175, 182)'],[success,'rgb(164, 210, 178)']] as const) {
    await expect(toast).toHaveCSS('color',ink)
    await expect(toast.locator('h2')).toHaveCSS('color',ink)
    await expect(toast.locator('svg').first()).toHaveCSS('color',ink)
    await expect(toast.locator('button')).toHaveCSS('color',ink)
  }
  await expect(row.locator('.team-remove')).toHaveCSS('color','rgb(248, 175, 182)')
  await page.screenshot({path:info.outputPath('team-feedback.png')})
  await page.locator('.account-menu-trigger').click()
  await page.getByRole('switch',{name:text('Night appearance')}).click()
  await page.keyboard.press('Escape')
  await expect(error).toHaveCSS('background-color','rgb(251, 239, 239)')
  await expect(error.locator('h2')).toHaveCSS('color','rgb(150, 41, 53)')
  await expect(success).toHaveCSS('background-color','rgb(237, 244, 239)')
  await expect(success.locator('h2')).toHaveCSS('color','rgb(43, 94, 59)')
  expect(tries).toBe(2);expect(errors).toEqual([])
})

test('Project creation keeps the draft on rejection and notifies once after confirmed navigation', async ({page})=>{
  await setup(page)
  let tries=0
  await page.route('**/api/v1/organizations/current',r=>r.fulfill({json:{id:'company',name:'Smart Labs',isManager:true}}))
  await page.route('**/api/v1/organizations/company/projects',async route=>{
    if(route.request().method()!=='POST')return route.fallback()
    tries++
    return tries===1?route.fulfill({status:409,json:{detail:'Project name already exists.'}}):route.fulfill({json:{id:'product',name:'Purchasing platform',role:'Lead',versionToken:'version-1'}})
  })
  await page.goto('/work')
  await page.getByRole('button',{name:'Create project',exact:true}).click()
  const modal=page.getByRole('dialog',{name:'Create project',exact:true})
  const name=modal.getByRole('textbox',{name:'Project name'}), save=modal.getByRole('button',{name:'Create project',exact:true})
  await name.fill('First project');await save.click()
  await expect(page.locator('.v2-org-toast[data-tone="error"]')).toHaveCount(1)
  await expect(page.locator('.v2-org-toast[data-tone="success"]')).toHaveCount(0)
  await expect(name).toHaveValue('First project')
  await name.fill('Purchasing platform');await save.click()
  await expect(modal).toHaveCount(0);await expect(page).toHaveURL(/project=product/)
  await expect(page.locator('.v2-org-toast[data-tone="success"]')).toHaveText(/Project created/)
  expect(tries).toBe(2)
})

test('Global Settings separates configuration, preserves callback aliases and rejects foreign scopes',async({page})=>{
  const {control}=await setup(page)
  const nav=page.getByRole('navigation',{name:'Main navigation'})
  await page.goto('/work')
  await expect(page.getByRole('heading',{name:'Projects',exact:true})).toBeVisible()
  const menu=page.getByRole('button',{name:'Workspace navigation'})
  if(await menu.isVisible())await menu.click()
  await expect(nav.getByRole('link',{name:'Work',exact:true})).toHaveCount(1)
  await nav.getByRole('link',{name:'Settings',exact:true}).click()
  await expect(page.getByRole('heading',{name:'Work account',exact:true})).toBeVisible()
  await expect(page.getByRole('switch',{name:'Dark theme'})).toBeVisible()
  await page.goto('/work?section=integrations&integration=gitlab&gitlab=cancelled&gitlabInstance=00000000-0000-0000-0000-000000000000')
  await expect(page).toHaveURL(/settings\?.*gitlab=cancelled/)
  await expect(page.getByText('GitLab connection was cancelled.',{exact:true})).toBeVisible()
  await page.goto('/settings?project=product&section=repositories')
  await expect(page.getByRole('navigation',{name:'Project settings'}).getByRole('link',{name:'Team',exact:true})).toHaveCount(0)
  await expect(page.getByRole('button',{name:'Link repository',exact:true})).toBeVisible()
  await page.goto('/settings?project=product&section=team')
  await expect(page).toHaveURL('/work?project=product&section=team')
  await expect(page.getByRole('button',{name:'Save role'})).toHaveCount(4)
  control.role='Developer'
  await page.goto('/settings?project=product&section=team')
  await expect(page).toHaveURL('/work?project=product&section=team')
  await expect(page.locator('.project-v2-personal-role')).toContainText('Developer')
  await expect(page.getByRole('button',{name:'Save role'})).toHaveCount(0)
  await expect(page.getByRole('button',{name:'Assign to project'})).toHaveCount(0)
  await page.goto('/settings?section=people')
  await expect(page).toHaveURL('/work')
  await expect(page.getByRole('heading',{name:'Projects',exact:true})).toBeVisible()
  await expect(page.getByRole('button',{name:'Add employee'})).toHaveCount(0)
  await page.goto('/settings?project=foreign&section=repositories')
  await expect(page.getByText('These project settings are unavailable.')).toBeVisible()
  expect(control.writes).toBe(0)
})


test('Organization managers can assign project members from Work without opening Settings', async ({page}, info) => {
  const {control} = await setup(page)
  control.manager = true
  control.role = 'Developer'
  let assigned: string | null = null
  await page.route('**/api/v1/organizations/company/employees?*', route => route.fulfill({
    json: {items:[{id:'new-teammate', displayName:'Dana Patel', email:'dana@example.test'}],nextCursor:null},
  }))
  await page.route('**/api/v1/organizations/company/projects/product/members?*', route => route.fulfill({
    json: {items: assigned ? [{id:'new-teammate', displayName:'Dana Patel', role:assigned}] : [], nextCursor:null},
  }))
  await page.route('**/api/v1/organizations/company/projects/product/members/new-teammate', route => {
    expect(route.request().method()).toBe('PUT')
    assigned = route.request().postDataJSON().role
    return route.fulfill({json:{}})
  })
  await page.goto('/work?project=product&section=team')
  await expect(page.getByRole('button',{name:'Assign to project',exact:true})).toHaveCount(0)
  const trigger = page.getByRole('button',{name:'Add member',exact:true})
  await trigger.click()
  const modal = page.getByRole('dialog',{name:'Add member'})
  const assign = modal.getByRole('button',{name:'Assign to project',exact:true})
  await expect(assign).toBeDisabled()
  const employee = modal.getByRole('combobox',{name:'Employee',exact:true})
  const tabs = modal.getByRole('tablist')
  await expect.poll(() => tabs.evaluate(list => {
    const box = list.getBoundingClientRect()
    return [...list.querySelectorAll('[role=tab]')].every(tab => {
      const item = tab.getBoundingClientRect()
      return item.top >= box.top && item.bottom <= box.bottom && item.left >= box.left && item.right <= box.right
    })
  })).toBe(true)
  await employee.fill('unavailable person')
  await expect(page.getByText('No matching employees')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(assign).toBeDisabled()
  await employee.fill('dana@')
  await expect(page.getByRole('option',{name:/Dana Patel/})).toBeVisible()
  await expect(page.locator('[data-slot=combobox-content]')).toHaveCSS('opacity', '1')
  await page.screenshot({ path: info.outputPath('employee-combobox.png') })
  await page.keyboard.press('Enter')
  await expect(employee).toHaveValue(/Dana Patel/)
  await employee.fill('different person')
  await expect(page.getByText('No matching employees')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(assign).toBeDisabled()
  await employee.fill('dana@')
  await page.getByRole('option',{name:/Dana Patel/}).click()
  await modal.getByRole('combobox',{name:'Project role',exact:true}).click()
  await page.getByRole('option',{name:'Project lead',exact:true}).click()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await assign.click()
  await expect(modal).toHaveCount(0)
  await expect(page.getByRole('combobox',{name:'Project role: Dana Patel'})).toHaveValue('Lead')
  await expect(page).toHaveURL('/work?project=product&section=team')
})


test('Only organization managers can invite from Add member and see actual delivery state', async ({ page }) => {
  const { control } = await setup(page)
  let invites = 0, assignments = 0
  await page.route('**/api/v1/organizations/company/employees?*', route => route.fulfill({
    json: { items: [{ id: 'employee-5', displayName: 'Dana Patel', email: 'dana@example.test' }], nextCursor: null },
  }))
  await page.route('**/api/v1/organizations/company/invitations', route => {
    invites++
    expect(route.request().method()).toBe('POST')
    expect(route.request().postDataJSON()).toEqual({ displayName: 'New Employee', email: 'new@example.test' })
    if (invites === 1) return route.fulfill({ status: 409, json: { detail: 'An invitation already exists.' } })
    return route.fulfill({ json: { id: 'invite-test', email: 'new@example.test', displayName: 'New Employee', deliveryState: 'LocalAvailable', localActivationUrl: '/company/activate/invite-test', requiresOwnerSignIn: false } })
  })
  await page.route('**/api/v1/organizations/company/projects/product/members/*', route => { assignments++; return route.fulfill({ json: {} }) })
  await page.goto('/work?project=product&section=team')
  await page.getByRole('button', { name: 'Add member', exact: true }).click()
  await expect(page.getByRole('tab', { name: 'Invite new employee' })).toHaveCount(0)
  await page.getByRole('button', { name: 'Cancel', exact: true }).click()
  control.manager = true
  await page.reload()
  await page.getByRole('button', { name: 'Add member', exact: true }).click()
  const dialog = page.getByRole('dialog', { name: 'Add member' })
  await dialog.getByRole('tab', { name: 'Invite new employee' }).click()
  await dialog.getByLabel('Employee name').fill('New Employee')
  const email = dialog.getByLabel('Employee email')
  await email.fill('new@example.test')
  const submit = dialog.getByRole('button', { name: 'Create invitation' })
  await submit.click()
  await expect(dialog.getByRole('alert')).toContainText('An invitation already exists.')
  await expect(email).toHaveValue('new@example.test')
  await submit.click()
  await expect(dialog.getByRole('link', { name: 'Open local activation link' })).toBeVisible()
  await expect(dialog.getByText('Local development delivery. No email was sent.')).toBeVisible()
  expect(invites).toBe(2)
  expect(assignments).toBe(0)
})

test('Leave project asks for confirmation and cancellation does not write', async ({ page }) => {
  const { control } = await setup(page)
  control.role = 'Developer'
  const writes: string[] = []
  await page.route('**/api/v1/organizations/company/projects/product/members/lead', route => {
    writes.push(route.request().method())
    return route.fulfill({ json: {} })
  })
  await page.goto('/work?project=product&section=team')
  const leave = page.getByRole('button', { name: 'Leave project', exact: true })
  await expect(leave).toHaveAttribute('data-variant', 'destructive')
  await leave.click()
  const dialog = page.getByRole('dialog', { name: 'Leave project: Purchasing platform' })
  const cancel = dialog.getByRole('button', { name: 'Cancel' })
  const confirm = dialog.getByRole('button', { name: 'Confirm leave project' })
  await expect(cancel).toBeFocused()
  await expect(confirm).toHaveAttribute('data-variant', 'destructive')
  await cancel.click()
  await expect(leave).toBeFocused()
  expect(writes).toEqual([])
  await leave.click()
  await confirm.click()
  await expect(page).toHaveURL('/work')
  expect(writes).toEqual(['DELETE'])
})

test('a role refresh invalidates a pending repository removal', async ({ page }) => {
  const { control, open } = await setup(page)
  control.linked = true
  await open()
  await page.getByRole('button', { name: 'Unlink repository', exact: true }).click()
  await expect(page.getByRole('alertdialog')).toBeVisible()
  control.version++
  control.role = 'Observer'
  await page.evaluate(() => window.dispatchEvent(new Event('focus')))
  await expect(page.getByRole('alertdialog')).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Unlink repository' })).toHaveCount(0)
  expect(control.writes).toBe(0)
})
