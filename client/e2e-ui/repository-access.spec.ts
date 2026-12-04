import { expect, test } from '@playwright/test'
import ru from '../src/i18n/ru.json' with { type: 'json' }

for (const locale of ['en', 'ru'] as const) {
  test(`project repository grants require verified access and survive reload (${locale})`, async ({ page }, info) => {
    const text = (key: string) => locale === 'ru' ? (ru as Record<string, string>)[key] ?? key : key
    const repos = ['backend', 'web', 'infra'].map(id => ({ id, name: `burmalda-${id}`, remote: `https://gitlab.com/burmalda_dev/burmalda-${id}.git`, versionToken: 'repo-v1' }))
    const granted = new Set<string>()
    const writes: { path: string; version: string | undefined }[] = []
    let version = 1, verified = false
    const project = () => ({ id: 'project-1', name: 'Burmalda', summary: '', role: 'Developer', versionToken: `v${version}` })
    await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
    await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
    await page.route('**/api/v1/**', async route => {
      const req = route.request(), path = new URL(req.url()).pathname
      if (path.endsWith('/auth/me')) return route.fulfill({ json: { id: 'kaban', email: 'kaban@burmalda.test', displayName: 'Kaban Kabanich', accountType: 'Work', organizationId: 'company-1', uiLocale: locale, timeZone: 'UTC' } })
      if (path.endsWith('/auth/csrf')) return route.fulfill({ json: { token: 'csrf' } })
      if (path.endsWith('/organizations/current')) return route.fulfill({ json: { id: 'company-1', name: 'Burmalda', isManager: true } })
      if (path.endsWith('/projects')) return route.fulfill({ json: { items: [project()], nextCursor: null } })
      if (path.endsWith('/projects/project-1')) return route.fulfill({ json: project() })
      if (path.endsWith('/projects/project-1/members')) return route.fulfill({ json: { items: [{ id: 'kaban', displayName: 'Kaban Kabanich', role: 'Developer' }, { id: 'observer', displayName: 'Observer account', role: 'Observer' }], nextCursor: null } })
      if (path.endsWith('/repository-links')) return route.fulfill({ json: { items: repos, nextCursor: null } })
      const grant = path.match(/\/repositories\/(backend|web|infra)\/members\/kaban$/)
      if (grant && req.method() === 'PUT') {
        writes.push({ path, version: req.headers()['if-match'] })
        if (!verified) return route.fulfill({ status: 403, json: { title: 'Repository permission is not verified.' } })
        if (req.headers()['if-match'] !== `"v${version}"`) return route.fulfill({ status: 412, json: { title: 'Stale version' } })
        granted.add(grant[1]); version++
        return route.fulfill({ json: project() })
      }
      if (path.endsWith('/projects/project-1/repositories')) return route.fulfill({ json: { items: repos.filter(r => granted.has(r.id)), nextCursor: null } })
      if (path.endsWith('/repositories')) return route.fulfill({ json: { items: repos, nextCursor: null } })
      return route.fulfill({ json: { items: [], nextCursor: null } })
    })
    await page.goto('/work')
    await page.getByRole('button', { name: 'Burmalda', exact: true }).click()
    await expect(page.getByText(text('No repositories are available to this account.'), { exact: true })).toBeVisible()
    await expect(page.getByRole('combobox', { name: text('Project member'), exact: true }).locator('option')).toHaveText(['Kaban Kabanich'])
    const grant = page.getByRole('button', { name: text('Grant repository access'), exact: true })
    await grant.click()
    await expect(page.getByRole('alert')).toContainText('Repository permission is not verified.')
    expect(granted.size).toBe(0)
    verified = true
    for (const repo of repos) {
      await page.getByRole('combobox', { name: text('Linked repository'), exact: true }).selectOption(repo.id)
      await grant.click()
      await expect(page.getByRole('status').filter({ hasText: text('Repository access granted.') })).toBeVisible()
      await expect(page.locator('.company-rows strong', { hasText: repo.name })).toBeVisible()
    }
    expect(writes.map(w => w.version)).toEqual(['"v1"', '"v1"', '"v2"', '"v3"'])
    expect(writes.every(w => w.path.endsWith('/members/kaban'))).toBe(true)
    await page.reload()
    await page.getByRole('button', { name: 'Burmalda', exact: true }).click()
    for (const repo of repos) await expect(page.locator('.company-rows strong', { hasText: repo.name })).toBeVisible()
    await grant.scrollIntoViewIfNeeded()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: info.outputPath(`repository-access-${locale}.png`), fullPage: true })
  })
}
