import { expect, test } from '@playwright/test'

test('Work discovers only actor-visible repositories without a second assignment', async ({ page }) => {
  let revoked = false, connected = true, role = 'Lead'
  let actor = 'laoban'
  const paths: string[] = []
  await page.addInitScript(() => localStorage.setItem('sensei:locale:v1', 'en'))
  await page.route('**/health', r => r.fulfill({ json: {} }))
  await page.route('**/api/v1/**', r => {
    const path = new URL(r.request().url()).pathname
    paths.push(path)
    const json = (value: unknown) => r.fulfill({ json: value })
    const stock = { id: 'stock', name: 'StockLab', summary: '', role, versionToken: '1' }
    if (path.endsWith('/auth/me')) return json({ id: actor, displayName: 'laoban', email: 'laoban@example.test', accountType: 'Work', organizationId: 'company', uiLocale: 'en', timeZone: 'UTC' })
    if (path.endsWith('/organizations/current')) return json({ id: 'company', name: 'Smart Labs', isManager: false })
    if (path.endsWith('/projects')) return json({ items: [stock], nextCursor: null })
    if (path.endsWith('/projects/stock')) return json(stock)
    if (path.endsWith('/project-discovery') && actor==='other') {
      expect(r.request().headers()['x-expected-owner']).toBe('other')
      return json({connected:true, incomplete:false, projects:[]})
    }
    if (path.endsWith('/project-discovery')) return json({ connected, incomplete: false, projects: revoked ? [] : [
      { id: 'stock', name: 'StockLab', repositories: [{ id: 1, name: 'Server', path: 'stock/server', remote: 'https://gitlab.com/stock/server.git' }] },
      { id: 'saved', name: 'Smart Saved', repositories: [{ id: 2, name: 'Bot', path: 'saved/bot', remote: 'https://gitlab.com/saved/bot.git' }] },
    ] })
    if (path.endsWith('/connections')) return json([])
    if (path.endsWith('/interviews/access')) return json({ canConduct: false })
    return json({ items: [], nextCursor: null })
  })
  await page.goto('/work')
  await expect(page.getByRole('link', { name: 'StockLab', exact: true })).toHaveCount(1)
  await expect(page.locator('.v2-work-tabs')).toHaveCount(0)
  await page.getByRole('link', { name: 'Smart Saved', exact: true }).click()
  await expect(page).toHaveURL('/work?project=saved&section=overview')
  await expect(page.locator('.v2-work-tabs a')).toHaveText(['Overview','Issues'])
  await page.goto('/work?project=saved&section=reviews')
  await expect(page).toHaveURL('/work?project=saved&section=overview')
  await expect(page.getByRole('heading', { name: 'Smart Saved' })).toBeVisible()
  await expect(page.getByRole('link', { name: 'saved/bot' })).toHaveAttribute('href','https://gitlab.com/saved/bot')
  await expect(page.getByRole('link', {name:'Project settings'})).toHaveCount(0)
  expect(paths.some(p => p.includes('/projects/saved'))).toBe(false)
  for (const name of ['Team','Reviews','Policies']) await expect(page.getByRole('link', { name, exact: true })).toHaveCount(0)
  revoked = true
  await page.getByRole('button', { name: 'Refresh GitLab access' }).click()
  await expect(page.getByText('No GitLab repositories are visible to this account in this project.')).toBeVisible()
  await expect(page.getByRole('link', { name: 'saved/bot' })).toHaveCount(0)
  revoked = false
  await page.getByRole('link', { name: 'All projects', exact:true }).click()
  await page.getByRole('link', { name: 'StockLab', exact: true }).click()
  await expect(page.getByRole('link', { name: 'Repositories', exact: true })).toHaveCount(0)
  await expect(page.getByRole('link', { name: 'Verify my GitLab connection and permissions' })).toHaveAttribute('href','/settings?section=integrations&integration=gitlab')
  await page.goto('/work?project=stock&section=repositories')
  await expect(page).toHaveURL('/work?project=stock&section=overview')
  const repo = page.getByRole('link', { name: 'stock/server' })
  await expect(repo).toBeVisible()
  await expect(page.locator('.v2-work-tabs a')).toHaveText(['Overview','Issues','Reviews','Team'])
  role = 'Developer'
  await page.reload()
  await expect(repo).toBeVisible()
  await expect(page.getByRole('link', { name:'Project settings' })).toHaveCount(0)
  connected = false
  await page.getByRole('button', {name:'Refresh GitLab access'}).click()
  await expect(page.getByRole('button', {name:'Refresh GitLab access'})).toHaveCount(0)
  await expect(page.locator('.work-project-sources [role=status]')).toHaveCount(0)
  await expect(repo).toHaveCount(0)
  actor='other'
  connected=true
  await page.goto('/work?project=saved&section=overview')
  await expect(page.getByText('No GitLab repositories are visible to this account in this project.')).toBeVisible()
  await expect(page.getByRole('link',{name:'saved/bot'})).toHaveCount(0)
})
