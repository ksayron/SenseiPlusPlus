import { expect, test } from '@playwright/test'
import en from '../src/i18n/en.json' with { type: 'json' }
import ru from '../src/i18n/ru.json' with { type: 'json' }

for (const locale of ['en', 'ru'] as const) {
  test(`project repository grants require verified access and survive reload (${locale})`, async ({ page }, info) => {
    const text = (key: string) => ((locale === 'ru' ? ru : en) as Record<string, string>)[key] ?? key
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
      const accessed = repos.find(repo => path.endsWith('/repositories/' + repo.id + '/access'))
      if (accessed) {
        const permission = { decision: verified ? 'Allowed' : 'Denied', source: 'GitLab.com', reason: verified ? '' : 'permission_denied',
          expiresAt: new Date(Date.now() + 60_000).toISOString(), checkedAt: new Date().toISOString() }
        return route.fulfill({ json: { items: [
          { id: 'kaban', displayName: 'Kaban Kabanich', role: 'Developer', active: true, assigned: granted.has(accessed.id), effectiveAccess: verified && granted.has(accessed.id), permission },
          { id: 'observer', displayName: 'Observer account', role: 'Observer', active: true, assigned: false, effectiveAccess: false, permission },
        ], nextCursor: null } })
      }
      if (path.endsWith('/repository-links')) return route.fulfill({ json: { items: repos, nextCursor: null } })
      const access = path.match(/\/repositories\/(backend|web|infra)\/access$/)
      if (access && req.method() === 'GET') {
        const assigned = granted.has(access[1])
        const permission = { decision: verified ? 'Allowed' : 'Denied', source: 'GitLab',
          reason: verified ? '' : 'permission_denied', checkedAt: new Date().toISOString(),
          expiresAt: new Date(Date.now() + 300_000).toISOString() }
        return route.fulfill({ json: { items: [
          { id: 'kaban', displayName: 'Kaban Kabanich', role: 'Developer', active: true, assigned, effectiveAccess: assigned && verified, permission },
          { id: 'observer', displayName: 'Observer account', role: 'Observer', active: true, assigned: false, effectiveAccess: false, permission },
        ], nextCursor: null } })
      }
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
    await page.getByRole('listitem').getByRole('link', { name: 'Burmalda', exact: true }).click()
    await page.getByRole('link', { name: text('Repositories'), exact: true }).click()
    await expect(page.getByText(text('No repositories are available to this account.'), { exact: true })).toBeVisible()
    await page.getByRole('link',{name:locale==='en'?'Project settings':'\u041d\u0430\u0441\u0442\u0440\u043e\u0439\u043a\u0438 \u043f\u0440\u043e\u0435\u043a\u0442\u0430'}).click()
    const panel = page.getByRole('region', { name: text('Repository access'), exact: true })
    await panel.getByRole('combobox').selectOption(repos[0].id)
    const developer = panel.getByRole('row').filter({ has: page.getByRole('rowheader', { name: /Kaban Kabanich/ }) })
    const observer = panel.getByRole('row').filter({ has: page.getByRole('rowheader', { name: /Observer account/ }) })
    await expect(observer.getByText(text('Repository assignment is unavailable for this member.'), { exact: true })).toBeVisible()
    await expect(observer.getByRole('button')).toHaveCount(0)
    const grant = developer.getByRole('button', { name: text('Grant repository access to {name}').replace('{name}', 'Kaban Kabanich'), exact: true })
    await grant.click()
    await expect(page.locator('[data-tone=error]').filter({ hasText: text('Repository permission is not verified.') })).toBeVisible()
    expect(granted.size).toBe(0)
    verified = true
    for (const repo of repos) {
      await page.getByRole('combobox', { name: text('Linked repository'), exact: true }).selectOption(repo.id)
      const notifications = page.getByRole('dialog', {name:text('Repository access granted.'), exact:true})
      const previous = await notifications.evaluateAll(nodes => nodes.map(node => node.getAttribute('aria-labelledby')))
      await grant.click()
      await expect.poll(() => notifications.evaluateAll((nodes, old) => nodes.some(node => !old.includes(node.getAttribute('aria-labelledby'))), previous)).toBe(true)
      await expect(page.getByRole('listitem').filter({ has: page.getByText(repo.remote, { exact: true }) }).getByText(repo.name, { exact: true })).toBeVisible()
    }
    expect(writes.map(w => w.version)).toEqual(['"v1"', '"v1"', '"v2"', '"v3"'])
    expect(writes.every(w => w.path.endsWith('/members/kaban'))).toBe(true)
    await page.reload()
    await expect(page).toHaveURL(/project=project-1/)
    for (const repo of repos) await expect(page.getByRole('listitem').filter({ has: page.getByText(repo.remote, { exact: true }) }).getByText(repo.name, { exact: true })).toBeVisible()
    await panel.getByRole('combobox').selectOption(repos[0].id)
    await expect(developer.getByText(text('Available'), { exact: true })).toBeVisible()
    await panel.scrollIntoViewIfNeeded()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: info.outputPath(`repository-access-${locale}.png`), fullPage: true })
  })
}
