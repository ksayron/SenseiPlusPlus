import { expect, test } from '@playwright/test'

test('Work discovers only actor-visible repositories without a second assignment', async ({ page }) => {
  let revoked = false
  const paths: string[] = []
  await page.addInitScript(() => localStorage.setItem('sensei:locale:v1', 'en'))
  await page.route('**/health', r => r.fulfill({ json: {} }))
  await page.route('**/api/v1/**', r => {
    const path = new URL(r.request().url()).pathname
    paths.push(path)
    const json = (value: unknown) => r.fulfill({ json: value })
    const stock = { id: 'stock', name: 'StockLab', summary: '', role: 'Lead', versionToken: '1' }
    if (path.endsWith('/auth/me')) return json({ id: 'laoban', displayName: 'laoban', email: 'laoban@example.test', accountType: 'Work', organizationId: 'company', uiLocale: 'en', timeZone: 'UTC' })
    if (path.endsWith('/organizations/current')) return json({ id: 'company', name: 'Smart Labs', isManager: false })
    if (path.endsWith('/projects')) return json({ items: [stock], nextCursor: null })
    if (path.endsWith('/projects/stock')) return json(stock)
    if (path.endsWith('/project-discovery')) return json({ connected: true, incomplete: false, projects: revoked ? [] : [
      { id: 'stock', name: 'StockLab', repositories: [{ id: 1, name: 'Server', path: 'stock/server', remote: 'https://gitlab.com/stock/server.git' }] },
      { id: 'saved', name: 'Smart Saved', repositories: [{ id: 2, name: 'Bot', path: 'saved/bot', remote: 'https://gitlab.com/saved/bot.git' }] },
    ] })
    if (path.endsWith('/connections')) return json([])
    if (path.endsWith('/interviews/access')) return json({ canConduct: false })
    return json({ items: [], nextCursor: null })
  })
  await page.goto('/work')
  await expect(page.getByRole('link', { name: 'StockLab', exact: true })).toHaveCount(1)
  await page.getByRole('link', { name: 'Smart Saved', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Smart Saved' })).toBeVisible()
  await expect(page.getByRole('link', { name: 'saved/bot' })).toHaveAttribute('href','https://gitlab.com/saved/bot')
  await expect(page.getByText('GitLab repository access does not grant a Sensei project role.')).toBeVisible()
  expect(paths.some(p => p.includes('/projects/saved'))).toBe(false)
  for (const name of ['Team','Reviews','Policies']) await expect(page.getByRole('link', { name, exact: true })).toHaveCount(0)
  revoked = true
  await page.getByRole('button', { name: 'Refresh GitLab access' }).click()
  await expect(page.getByText('No GitLab repositories are visible to this account in this project.')).toBeVisible()
  await expect(page.getByRole('link', { name: 'saved/bot' })).toHaveCount(0)
  revoked = false
  await page.goBack()
  await page.getByRole('link', { name: 'StockLab', exact: true }).click()
  await page.getByRole('link', { name: 'Repositories', exact: true }).click()
  await expect(page.getByRole('link', { name: 'stock/server' })).toBeVisible()
})

