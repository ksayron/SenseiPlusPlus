import { test, expect } from '@playwright/test'

for (const locale of ['en', 'ru']) test('Work issues follow project, repository, scope and current permissions: ' + locale, async ({ page }, info) => {
  const ru = locale === 'ru'
  const issues = ru ? 'Задачи' : 'Issues'
  const link = (name: string) => page.getByRole('link', { name, exact: true })
  const errors: string[] = [], paths: string[] = []
  let denied = false, unavailable = false
  const scans: string[] = []
  let hold:Promise<void>|undefined
  let release!:()=>void
  const stock = { id: 'stock', role: 'Lead', name: 'StockLab', summary: '', versionToken: 'v1' }
  const ops = { ...stock, id: 'ops', role: null, name: 'Platform' }
  const repo = (id: number, path: string) => ({ id, path, instanceId: 'git', remote: 'https://gitlab.com/' + path + '.git', name: path.split('/')[1] })
  const repos = [repo(1, 'stocklab_dev/stocklab_backend'), repo(2, 'stocklab_dev/client'), repo(3, 'smartsaved/bot')]
  const report = { id: 'r1', projectId: 'stock', title: 'Authorized submission', mode: 'HOTFIX', submittedAt: '2026-12-10T10:00:00Z' }
  await page.addInitScript(language => localStorage.setItem('sensei:locale:v1', language), locale)
  page.on('pageerror', e => errors.push(e.message))
  await page.route('**/health', r => r.fulfill({ json: {} }))
  await page.route('**/api/v1/**', async r => {
    const req = r.request(), url = new URL(req.url()), path = url.pathname
    const json = (value: unknown, status = 200) => r.fulfill({ status, json: value })
    paths.push(path)
    if (path.endsWith('/auth/me')) return json({ id: 'user', accountType: 'Work', uiLocale: locale, displayName: 'laoban', email: 'user@example.test', timeZone: 'UTC', organizationId: 'org' })
    if (path.endsWith('/organizations/current')) return json({ id: 'org', name: 'Smart Labs', isManager: true })
    if (path.endsWith('/org/projects')) return json({ items: [stock, ops], nextCursor: null })
    if (path.endsWith('/project-discovery')) {
      scans.push(url.search)
      if(hold)await hold
      return json({ connected: true, incomplete: false,
        initialIssues: url.searchParams.get('project')==='stock' && url.searchParams.has('firstIssues') ? [] : undefined,
        projects: [
      { id: 'stock', name: 'StockLab', repositories: repos.slice(0, 2) },
      { id: 'saved', name: 'Smart Saved', repositories: repos.slice(2) }
    ] })
    }
    if (path.endsWith('/issues')) {
      expect(req.method()).toBe('GET')
      expect(req.headers()['x-expected-owner']).toBe('user')
      expect(url.searchParams.get('instance')).toBe('git')
      if (denied) return json({}, 404)
      if (unavailable) return json({}, 503)
      const id = Number(url.searchParams.get('repository'))
      expect(path).toBe('/api/v1/organizations/org/gitlab/projects/' + (id === 3 ? 'saved' : 'stock') + '/issues')
      const mine = url.searchParams.get('mine') === 'true'
      if (id === 1 && mine) return json([])
      const issue = (iid: number) => ({
        iid, title: ['Prevent duplicate watchlist entries', 'Preserve the order form', 'Index notes'][id - 1],
        assignees: id === 1 ? [] : ['ksayronin'], updatedAt: '2026-12-11T17:30:00Z',
        url: repos[id - 1].remote.replace(/\.git$/, '') + '/-/issues/' + iid
      })
      if (url.searchParams.get('page') !== '1') return json([])
      return json(id === 2 ? Array.from({ length: 25 }, (_, i) => issue(i + 4)) : [issue(4)])
    }
    if (path.endsWith('/reports/recent-for-issue')) {
      expect(path).toBe('/api/v1/organizations/org/projects/stock/reports/recent-for-issue')
      expect(url.searchParams.get('instance')).toBe('git')
      expect(url.searchParams.get('iid')).toBe('4')
      return json(url.searchParams.get('repository') === '1' ? [report] : [])
    }
    if (path.endsWith('/work/me/reports')) return json({ items: [report], nextCursor: null })
    if (path.endsWith('/projects/stock/reports/r1')) return json({ ...report, summary: 'Authorized details' })
    if (path.endsWith('/connections')) return json([])
    return json({ items: [], nextCursor: null })
  })
  await page.goto('/work')
  await expect(link('Smart Saved')).toBeVisible()
  await link('StockLab').click()
  await expect(link('stocklab_dev/client')).toBeVisible()
  await link(issues).click()
  await page.getByRole('button', { name: ru ? 'Показать все открытые задачи' : 'Show all open issues' }).click()
  expect(scans).toEqual(['','?project=stock&firstIssues=true','?project=stock&firstIssues=true'])
  const watchlist = page.getByRole('link', { name: /#4 Prevent duplicate/ })
  await expect(watchlist).toHaveAttribute('href', 'https://gitlab.com/stocklab_dev/stocklab_backend/-/issues/4')
  // The initial assigned page was part of discovery, so only All open issues needed a separate read.
  expect(paths.filter(p=>p.endsWith('/issues'))).toHaveLength(1)
  hold = new Promise<void>(resolve=>{release=resolve})
  await page.evaluate(()=>document.dispatchEvent(new Event('visibilitychange')))
  await expect.poll(()=>scans.length).toBe(4)
  await page.evaluate(()=>window.dispatchEvent(new Event('focus')))
  await page.evaluate(()=>new Promise<void>(r=>requestAnimationFrame(()=>requestAnimationFrame(()=>r()))))
  release()
  hold=undefined
  await expect(watchlist).toBeVisible()
  expect(scans).toHaveLength(4)
  await expect(page.getByText(ru ? 'Нет исполнителя' : 'Unassigned', { exact: true })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  const related = page.getByRole('button', { name: ru ? 'Последние проверки по задаче' : 'Recent related reviews' })
  expect(paths.some(path => path.endsWith('/reports/recent-for-issue'))).toBe(false)
  await related.click()
  await expect(link(report.title)).toHaveAttribute('href', '/work?project=stock&report=r1')
  await expect(page.locator('.work-issue-reviews [data-slot=badge]')).toContainText('HOTFIX')
  await page.screenshot({ path: info.outputPath('issues-' + locale + '.png') })
  await page.getByRole('combobox', { name: ru ? 'Репозиторий' : 'Repository' }).click()
  await page.getByRole('option', { name: 'stocklab_dev/client' }).click()
  await expect(page.getByText('@ksayronin').first()).toBeVisible()
  await expect(watchlist).toHaveCount(0)
  await expect(link(report.title)).toHaveCount(0)
  await related.first().click()
  await expect(page.locator('.work-issue-reviews [role=status]').first()).toHaveText(ru ? 'Нет доступных недавних проверок по этой задаче.' : 'No recent related reviews available.')
  await page.getByRole('button', { name: ru ? 'Далее' : 'Next', exact: true }).click()
  await expect(page.getByText(ru ? 'Больше задач нет.' : 'No more issues.')).toBeVisible()
  await page.getByRole('button', { name: ru ? 'Назад' : 'Previous', exact: true }).click()
  await expect(page.getByText('@ksayronin').first()).toBeVisible()
  expect(scans).toHaveLength(4) // Changes of repository and page never rescan the directory.
  await page.goBack()
  await expect(link('stocklab_dev/client')).toBeVisible()
  await link(issues).click()
  await expect(page.getByRole('combobox',{name:ru?'Репозиторий':'Repository'})).toContainText('stocklab_dev/client')
  await expect(page.getByText('@ksayronin').first()).toBeVisible()
  await expect(watchlist).toHaveCount(0)
  denied = true
  await page.getByRole('button', { name: ru ? 'Обновить' : 'Refresh', exact: true }).click()
  await expect(page.locator('.work-issues [role=alert]')).toBeVisible()
  await expect(page.locator('.work-issues')).not.toContainText(/ksayronin|stocklab_dev|Preserve the order/)
  denied = false
  unavailable = true
  await page.goto('/work?project=saved&section=repositories')
  await link(issues).click()
  await expect(page.locator('.work-issues [role=alert]')).toBeVisible()
  unavailable = false
  await page.locator('.work-issues button').click()
  await expect(page.getByRole('link', { name: /#4 Index notes/ })).toHaveAttribute('href', 'https://gitlab.com/smartsaved/bot/-/issues/4')
  await expect(watchlist).toHaveCount(0)
  await page.goto('/work?project=ops&section=reviews')
  await expect(page.locator('.v2-content [role=status]')).toContainText(ru ? 'нужна роль' : 'project role')
  await expect(page.locator('.v2-work-tabs [href*="section=reviews"]')).toHaveCount(0)
  expect(paths.some(p => p.includes('/projects/ops/reports') || p.includes('/agent/') || p.includes('/projects/saved/reports'))).toBe(false)
  await page.goto('/profile?tab=work')
  await link(report.title).click()
  await expect(page).toHaveURL('/work?project=stock&report=r1')
  await expect(page.getByText('Authorized details')).toBeVisible()
  expect(errors).toEqual([])
})
