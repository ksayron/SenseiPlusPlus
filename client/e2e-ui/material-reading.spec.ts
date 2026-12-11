import { selectInterfaceLanguage, toggleNightAppearance } from './helpers/account-menu'
import { expect, test, type Page } from '@playwright/test'

async function setup(page: Page, locale: string) {
  const concept = { id: 'concept-1', key: 'reading-fixture', name: 'Cancellation', description: 'Passing cancellation through asynchronous operations.', estimate: .375, codeChecks: 1, learningFamilies: 2 }
  const concepts = [concept, { ...concept, id: 'concept-2', key: 'async-fixture', name: 'Async operations', estimate: null, codeChecks: 0 }, { ...concept, id: 'empty-concept', key: 'empty-fixture', name: 'Concept without articles', estimate: null, codeChecks: 0 }]
  const progress = { lastOpenedAt: '2026-12-03T09:00:00Z', isRead: false, isBookmarked: false, blockIndex: 0, version: 1 }
  const materials = [
    { id: 'material-1', title: 'Cancellation in practice', summary: 'Cancellation travels through the entire operation.', locale, concepts: [concept, concepts[1]], reading: progress },
    { id: 'material-2', title: 'Another explanation', summary: 'A second explanation for the same concept.', locale, concepts: [concept], reading: { ...progress, lastOpenedAt: null, version: 0 } },
  ]
  const catalogue: { topics: unknown[]; materials: typeof materials } = { topics: [], materials }
  let failRead = true
  const opened = new Set<string>()
  const writes: { action: string; blockIndex?: number; owner?: string }[] = []
  const errors: string[] = []
  page.on('pageerror', error => errors.push(error.message))
  const blocks = [{ kind: 'heading', text: materials[0].title }, ...Array.from({ length: 12 }, (_, index) => ({ kind: index % 3 === 0 ? 'heading' : 'paragraph', text: `Section ${index + 1}. ` + 'A cancellation signal must be passed to the operation that performs the work. '.repeat(6) }))]
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  await page.route('**/health', route => route.fulfill({ json: { status: 'Healthy' } }))
  await page.route('**/api/v1/**', async route => {
    const url = new URL(route.request().url()); const path = url.pathname.replace(/\/$/, '')
    if (path === '/api/v1/auth/me') return route.fulfill({ json: { id: 'reading-owner', displayName: 'Reader', email: 'reader@example.test', uiLocale: locale } })
    if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'reading-csrf' } })
    if (path === '/api/v1/learning/reading-catalogue') return route.fulfill({ json: catalogue })
    if (path === '/api/v1/profile') return route.fulfill({ json: { account: { displayName: 'Reader', email: 'reader@example.test', createdAt: '2026-11-01T00:00:00Z' }, focus: { specialization: '', stack: '' }, statistics: { assessedTopics: 1, totalTopics: 3, codeChecks: 1 }, topics: concepts, recentChanges: [], updatedAt: '2026-12-03T09:00:00Z' } })
    if (path === '/api/v1/learning/reading-materials') return route.fulfill({ json: materials.filter(material => !url.searchParams.has('conceptId') || material.concepts.some(c => c.id === url.searchParams.get('conceptId'))) })
    if (path === '/api/v1/learning/material-views') {
      const body = route.request().postDataJSON(); const material = materials.find(m => m.id === body.materialVersionId)!
      if (!opened.has(body.operationId)) { opened.add(body.operationId); material.reading.lastOpenedAt = new Date().toISOString(); material.reading.version++ }
      return route.fulfill({ json: { ...body, replayed: false } })
    }
    if (path.endsWith('/state')) {
      const body = route.request().postDataJSON(); const material = materials.find(m => path.includes(m.id))!
      writes.push({ ...body, owner: route.request().headers()['x-expected-owner'] })
      if (body.action === 'read' && failRead) return route.fulfill({ status: 503, json: { detail: 'Unavailable' } })
      if (body.version !== material.reading.version) return route.fulfill({ status: 412, json: { detail: 'Stale reading state' } })
      if (body.action === 'read') material.reading.isRead = body.value
      if (body.action === 'bookmark') material.reading.isBookmarked = body.value
      if (body.action === 'position') material.reading.blockIndex = body.blockIndex
      material.reading.version++
      return route.fulfill({ json: material.reading })
    }
    const material = materials.find(m => path === `/api/v1/learning/reading-materials/${m.id}`)
    if (material) return route.fulfill({ json: { material, blocks } })
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
  return { catalogue, materials, progress, writes, errors, allowRead: () => { failRead = false } }
}

for (const locale of ['en', 'ru']) test(`material reading and concept knowledge stay separate in ${locale}`, async ({ page }, info) => {
  const fixture = await setup(page, locale)
  const labels = locale === 'ru'
    ? { read: 'Отметить прочитанным', saved: 'Добавить закладку', retry: 'Повторить', concepts: 'Концепты в материале', all: 'Все концепты' }
    : { read: 'Mark as read', saved: 'Add bookmark', retry: 'Try again', concepts: 'Concepts in this material', all: 'All concepts' }
  await page.goto('/learn/materials')
  await expect(page.locator('.material-card')).toHaveCount(2)
  await page.screenshot({ path: `test-results/material-reading/${info.project.name}-${locale}-library.png`, fullPage: true })
  await expect(page.locator('meter')).toHaveCount(0)
  await page.getByRole('link').filter({ has: page.getByRole('heading', { name: 'Cancellation in practice', exact: true }) }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Cancellation in practice' })).toBeVisible()
  await page.getByRole('button', { name: labels.read, exact: true }).click()
  await expect(page.getByRole('alert')).toBeVisible()
  await expect(page.getByRole('button', { name: labels.read, exact: true })).toHaveAttribute('aria-pressed', 'false')
  fixture.allowRead()
  await page.getByRole('alert').getByRole('button').click()
  await expect(page.getByRole('button', { name: locale === 'ru' ? 'Снять отметку о прочтении' : 'Mark as unread' })).toHaveAttribute('aria-pressed', 'true')
  await page.getByRole('button', { name: labels.saved, exact: true }).click()
  await expect.poll(() => fixture.progress.isBookmarked).toBe(true)
  await expect(page.locator('.material-save-status')).toHaveCount(0)
  await page.reload()
  await expect(page.getByRole('button', { name: locale === 'ru' ? 'Убрать закладку' : 'Remove bookmark' })).toHaveAttribute('aria-pressed', 'true')
  await expect(page.locator('meter')).toHaveCount(0)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.screenshot({ path: `test-results/material-reading/${info.project.name}-${locale}-reader.png` })
  await page.locator('#reading-block-6').evaluate(element => element.scrollIntoView())
  await page.waitForTimeout(150)
  await page.locator('.material-concepts a').first().evaluate((element: HTMLAnchorElement) => element.click())
  await expect(page).toHaveURL('/profile/concepts/concept-1')
  await expect.poll(() => fixture.progress.blockIndex).toBeGreaterThan(0)
  await expect(page.getByRole('heading', { level: 1, name: 'Cancellation' })).toBeVisible()
  await expect(page.locator('.concept-estimate')).toContainText(/38\s*%/)
  await expect(page.locator('.material-card')).toHaveCount(2)
  await toggleNightAppearance(page)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.screenshot({ path: `test-results/material-reading/${info.project.name}-${locale}-concept.png`, fullPage: true })
  await page.goto('/profile/concepts/empty-concept')
  await expect(page.getByText(locale === 'ru' ? 'Опубликованных материалов по этому концепту пока нет.' : 'No published materials are linked to this concept yet.')).toBeVisible()
  await page.goto('/profile')
  await expect(page.locator('.profile-topic')).toHaveCount(1)
  await page.getByRole('combobox', { name: locale === 'ru' ? 'Показать концепты' : 'Show concepts', exact: true }).selectOption('all')
  await expect(page.locator('.profile-topic')).toHaveCount(3)
  await page.screenshot({ path: `test-results/material-reading/${info.project.name}-${locale}-profile.png`, fullPage: true })
  await page.goto('/learn')
  await expect(page.locator('meter')).toHaveCount(0)
  await expect(page.locator('.material-card')).toHaveCount(1)
  await expect(page.locator('input')).toHaveCount(0)
  await page.screenshot({ path: `test-results/material-reading/${info.project.name}-${locale}-learn.png`, fullPage: true })
  await page.getByRole('link', { name: locale === 'ru' ? 'Закладки' : 'Bookmarks', exact: true }).click()
  await expect(page).toHaveURL('/learn/bookmarks')
  await expect(page.locator('.material-card')).toHaveCount(1)
  await page.screenshot({ path: `test-results/material-reading/${info.project.name}-${locale}-bookmarks.png`, fullPage: true })
  await page.locator('.material-card').click()
  await page.getByRole('button', { name: locale === 'ru' ? 'Убрать закладку' : 'Remove bookmark', exact: true }).click()
  await expect.poll(() => fixture.progress.isBookmarked).toBe(false)
  await expect(page.locator('.material-save-status')).toHaveCount(0)
  await page.goto('/learn/bookmarks')
  await expect(page.locator('.material-card')).toHaveCount(0)
  await page.goto('/learn')
  await expect(page.locator('.material-card')).toHaveCount(1)
  await page.goto('/learn/topics/concept-1')
  await expect(page).toHaveURL('/learn/materials?topic=concept-1')
  expect(fixture.errors).toEqual([])
})

test('queued reading changes cannot move to a newly selected account', async ({ page }) => {
  const fixture = await setup(page, 'en')
  let release!: () => void
  const gate = new Promise<void>(resolve => { release = resolve })
  let opening = false
  await page.route('**/api/v1/learning/material-views', async route => {
    opening = true
    await gate
    await route.fulfill({ json: { replayed: false } })
  })
  await page.goto('/learn/materials/material-1')
  await expect.poll(() => opening).toBe(true)
  await page.getByRole('button', { name: 'Add bookmark', exact: true }).click()
  // Import the same Vite module used by the reader, then switch during its queue.
  const original = await page.evaluate(async () => (await import('/src/api.ts')).getOwnerId())
  expect(original).toBe('reading-owner')
  await page.evaluate(async () => (await import('/src/api.ts')).setAuthenticatedOwner('another-owner'))
  release()
  await page.waitForTimeout(300)
  expect(fixture.writes.filter(write => write.action === 'bookmark')).toEqual([])
  expect(fixture.progress.isBookmarked).toBe(false)
})

test('learning overview shows each translated article once and keeps distinct articles', async ({ page }, info) => {
  await setup(page, 'ru')
  const concept = { id: 'shared', key: 'shared', name: 'Same concept', description: '' }
  const reading = { lastOpenedAt: '2026-12-03T09:00:00Z', isRead: false, isBookmarked: true, blockIndex: 4, version: 1 }
  await page.route('**/api/v1/learning/reading-catalogue*', route => route.fulfill({ json: { topics: [], materials: [
    { id: 'english', translationGroup: 'article', title: 'English translation', summary: '', locale: 'en', concepts: [concept], reading: { ...reading, blockIndex: 9, lastOpenedAt: '2026-12-03T12:00:00Z' } },
    { id: 'russian', translationGroup: 'article', title: 'Русский материал', summary: '', locale: 'ru', concepts: [concept], reading },
    { id: 'alternative', translationGroup: 'another-article', title: 'Другая статья по тому же концепту', summary: '', locale: 'ru', concepts: [concept], reading },
  ] } }))
  await page.goto('/learn')
  await expect(page.locator('.material-card')).toHaveCount(2)
  await expect(page.getByRole('heading', { name: 'Русский материал', exact: true })).toBeVisible()
  await expect(page.locator('.material-card').first()).toHaveAttribute('href', '/learn/materials/russian#reading-block-4')
  await expect(page.getByRole('heading', { name: 'English translation', exact: true })).toHaveCount(0)
  await expect(page.getByRole('heading', { name: 'Закладки', exact: true })).toHaveCount(0)
  await page.goto('/learn/bookmarks')
  await expect(page.locator('.material-card')).toHaveCount(2)
  await page.goto('/learn')
  await expect(page.locator('.material-card')).toHaveCount(2)
  await page.screenshot({ path: `test-results/material-reading/${info.project.name}-translations-ru.png`, fullPage: true })
  await selectInterfaceLanguage(page, 'en')
  await expect(page.locator('.material-card')).toHaveCount(2)
  await expect(page.locator('.material-card').first()).toHaveAttribute('href', '/learn/materials/english#reading-block-9')
  await page.goto('/learn/materials?language=all')
  await expect(page.locator('.material-card')).toHaveCount(2)
})

for (const locale of ['en', 'ru']) test(`material library preserves language and topic hierarchy in ${locale}`, async ({ page }, info) => {
  const fixture = await setup(page, locale)
  fixture.materials[0].concepts = [fixture.materials[0].concepts[0]]
  fixture.materials[1].concepts = [{ id: 'loops', key: 'csharp-02-04-loops', name: 'Loops', description: 'Repeating operations.' }]
  const node = (id: string, key: string, name: string, parent: string | null, materialVersions: string[] = []) => ({
    concept: { id, key, name, description: '', locale: 'en', difficulty: 'Beginner', isActive: true }, availableFamilies: 0, materialVersions,
    relations: parent ? [{ sourceId: id, targetId: parent, kind: 'PartOf' }] : [],
  })
  const topics = [node('csharp', 'csharp', 'C#', null), node('async', 'csharp-16-async', 'Asynchronous programming', 'csharp'),
    node('concept-1', 'csharp-16-03-cancellation', 'CancellationToken', 'async', ['material-1']),
    node('basics', 'csharp-02-basics', 'C# syntax and types', 'csharp'), node('loops', 'csharp-02-04-loops', 'Loops', 'basics', ['material-2']),
    node('empty-language', 'empty-language', 'Empty language', null)]
  fixture.catalogue.topics = topics
  await page.route('**/api/v1/learning/topics?*', route => route.fulfill({ json: { items: topics, nextCursor: null } }))
  const asyncName = locale === 'ru' ? 'Асинхронное программирование' : 'Asynchronous programming'
  const searchName = locale === 'ru' ? 'Найти материал' : 'Search materials'
  const folder = (name: string) => page.locator('.material-section-card').filter({ has: page.getByRole('heading', { name, exact: true }) })
  const navigation = () => page.getByRole('navigation', { name: locale === 'ru' ? 'Навигация по материалу' : 'Material navigation', exact: true })
  await page.goto('/learn/materials')
  await expect(page.locator('.material-section-card')).toHaveCount(1)
  await expect(page.locator('.material-card')).toHaveCount(0)
  await page.screenshot({ path: `test-results/material-hierarchy/${info.project.name}-${locale}-root.png`, fullPage: true })
  await folder('C#').focus()
  await page.keyboard.press('Enter')
  await expect(page).toHaveURL('/learn/materials?topic=csharp')
  await expect(page.locator('.material-section-card')).toHaveCount(2)
  await folder(asyncName).click()
  await expect(page.locator('.material-section-card')).toHaveCount(1)
  await folder('CancellationToken').click()
  await expect(page.locator('.material-card')).toHaveCount(1)
  await expect(navigation().getByText('CancellationToken', { exact: true })).toHaveAttribute('aria-current', 'page')
  await page.getByRole('combobox', { name: locale === 'ru' ? 'Язык материала' : 'Content language', exact: true }).selectOption('all')
  await page.screenshot({ path: `test-results/material-hierarchy/${info.project.name}-${locale}-articles.png`, fullPage: true })
  await page.locator('.material-card').click()
  await expect(page).toHaveURL(/\/learn\/materials\/material-1\?topic=concept-1&language=all/)
  await expect(navigation().getByRole('link', { name: 'C#', exact: true })).toBeVisible()
  await expect(navigation().getByRole('link', { name: asyncName, exact: true })).toBeVisible()
  await page.reload()
  await expect(navigation().getByRole('link', { name: 'CancellationToken', exact: true })).toBeVisible()
  await page.screenshot({ path: `test-results/material-hierarchy/${info.project.name}-${locale}-reader.png` })
  await navigation().getByRole('link', { name: 'CancellationToken', exact: true }).click()
  await expect(page.getByRole('combobox', { name: locale === 'ru' ? 'Язык материала' : 'Content language', exact: true })).toHaveValue('all')
  await navigation().getByRole('link', { name: 'C#', exact: true }).click()
  await page.getByRole('searchbox', { name: searchName }).fill(locale === 'ru' ? 'циклы' : 'loops')
  await expect(page.locator('.material-card')).toHaveCount(1)
  await expect(page).toHaveURL(url => url.searchParams.get('topic') === 'csharp' && url.searchParams.get('language') === 'all' && url.searchParams.get('search') === (locale === 'ru' ? 'циклы' : 'loops'))
  await expect(page.locator('.material-card')).toContainText('Another explanation')
  await expect(page.locator('.material-section-card')).toHaveCount(0)
  await page.getByRole('searchbox', { name: searchName }).fill('')
  await expect(page.locator('.material-section-card')).toHaveCount(2)
  await folder(asyncName).click()
  await page.getByRole('searchbox', { name: searchName }).fill(locale === 'ru' ? 'циклы' : 'loops')
  await expect(page.locator('.material-card')).toHaveCount(0)
  await expect(page.getByText(locale === 'ru' ? 'Материалы по этим условиям не найдены.' : 'No materials match these filters.')).toBeVisible()
  await page.getByRole('button',{name:locale==='ru'?'Сбросить фильтры':'Clear filters'}).click()
  await expect(folder('CancellationToken')).toBeVisible()
  await page.goto('/learn/topics/async?language=all')
  await expect(page).toHaveURL('/learn/materials?language=all&topic=async')
  await expect(folder('CancellationToken')).toBeVisible()
  await page.goto('/learn/materials?topic=missing')
  await expect(page.getByRole('alert')).toContainText(locale === 'ru' ? 'Этот раздел материалов недоступен.' : 'This material section is unavailable.')
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  expect(fixture.errors).toEqual([])
})

test('Personal account shares global Settings without organization configuration',async({page})=>{
  await setup(page,'en')
  await page.route('**/api/v1/auth/methods',r=>r.fulfill({json:{hasPassword:true,profiles:[]}}))
  await page.route('**/api/v1/auth/connections',r=>r.fulfill({json:[]}))
  await page.route('**/api/v1/auth/providers',r=>r.fulfill({json:[]}))
  await page.goto('/settings?section=people')
  const menu=page.getByRole('button',{name:'Workspace navigation'})
  await expect(page.getByRole('switch',{name:'Night appearance'})).toBeVisible()
  if(await menu.isVisible())await menu.click()
  await expect(page.getByRole('navigation',{name:'Main navigation'}).getByRole('link',{name:'Settings',exact:true})).toHaveCount(1)
  await expect(page.getByRole('switch',{name:'Night appearance'})).toBeVisible()
  await expect(page.getByRole('navigation',{name:'Settings sections'})).toHaveCount(0)
  await expect(page.getByRole('button',{name:'Add employee'})).toHaveCount(0)
})
