import { expect, test } from '@playwright/test'
test('Group mapping uses explicit opt-in; selective import is unchanged', async ({ page }) => {
  const requests: Record<string, unknown>[] = []
  await page.route('**/health', r => r.fulfill({ json: {} }))
  await page.route('**/api/v1/**', r => {
    const req = r.request()
    const path = new URL(req.url()).pathname
    const json = (v: unknown) => r.fulfill({ json: v })
    if (path.endsWith('/auth/me')) return json({ id: 'u', organizationId: 'org', email: 'u@example.test', displayName: 'Manager', accountType: 'Work', uiLocale: 'en', timeZone: 'UTC' })
    if (path.endsWith('/auth/csrf')) return json({ token: 'token' })
    if (path.endsWith('/organizations/current')) return json({ id: 'org', name: 'Smart Labs', isManager: true })
    if (path.endsWith('/org/projects')) return json({ items: [{ id: 'stock', name: 'StockLab' }], nextCursor: null })
    if (path.endsWith('/gitlab/instances') || path.endsWith('/gitlab/pending')) return json([])
    if (path.endsWith('/gitlab/repository-import')) {
      if (req.method() === 'GET') return json({ repositories: [{ id: 1, name: 'Server', group: 'stock', path: 'stock/server' }, { id: 2, name: 'Client', group: 'stock', path: 'stock/client' }] })
      requests.push(req.postDataJSON())
      return json({ registered: 1, linked: 1, mappedGroups: requests[requests.length - 1].groupMappings ? 1 : 0 })
    }
    return json({ items: [], nextCursor: null })
  })
  await page.goto('/work?section=integrations&integration=gitlab')
  const picker = page.getByRole('region', { name: 'Import from GitLab', exact: true })
  await picker.getByRole('button', { name: 'Discover GitLab repositories' }).click()
  await picker.getByRole('combobox', { name: 'Choose a Sensei project' }).selectOption('stock')
  const whole = picker.getByRole('checkbox', { name: 'Map the whole GitLab group' })
  const client = picker.getByRole('checkbox', { name: 'Client (stock/client)' })
  await expect(whole).not.toBeChecked()
  await client.uncheck()
  await expect(whole).toBeDisabled()
  await picker.getByRole('button', { name: 'Import selected repositories' }).click()
  await expect.poll(() => requests.length).toBe(1)
  expect(requests[0]).toEqual({ mappings: [{ repositoryId: 1, projectId: 'stock' }] })
  await client.check()
  await whole.check()
  await expect(client).toBeDisabled()
  await picker.getByRole('button', { name: 'Save GitLab group mappings' }).click()
  await expect.poll(() => requests.length).toBe(2)
  expect(requests[1].groupMappings).toEqual([{ groupPath: 'stock', projectId: 'stock' }])
})

