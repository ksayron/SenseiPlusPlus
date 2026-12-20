import { createHash } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { expect, test, type Page } from '@playwright/test'
import { selectInterfaceLanguage, toggleNightAppearance } from './helpers/account-menu'

// Real generated catalogue and source excerpts; only accounts and API state are fixtures.
const content = resolve(process.cwd(), '../backend/src/Modules/Learning/Sensei.Modules.Learning.Application/Content/Reading')
const nodes = JSON.parse(readFileSync(resolve(content, 'catalog.json'), 'utf8')) as { key: string; name: string; description: string; parent: string | null; prerequisites: string[] }[]
const packs = JSON.parse(readFileSync(resolve(content, 'packs.json'), 'utf8')) as { key: string; revision: number; conceptKey: string; materialKey?: string; locale: string; title: string; lesson: { kind: string; text?: string; url?: string }[] }[]
// Mirror LearningPackDefinition.VersionId("lesson"): new Guid(hash[..16]) uses little-endian fields.
function versionId({ key, revision }: { key: string; revision: number }) {
  const bytes = createHash('sha256').update(`sensei-curated-v1:${key}:${revision}:lesson`).digest()
  return [bytes.subarray(0, 4).reverse(), bytes.subarray(4, 6).reverse(), bytes.subarray(6, 8).reverse(),
    bytes.subarray(8, 10), bytes.subarray(10, 16)].map(value => value.toString('hex')).join('-')
}
const idOf = (key: string) => versionId(packs.find(pack => pack.key === key)!)
const associations = JSON.parse(readFileSync(resolve(content, 'associations.json'), 'utf8')) as { packKey: string; conceptKeys: string[] }[]
const concept = (key: string) => ({ id: key, ...nodes.find(node => node.key === key)! })
const topics = nodes.map(node => ({ concept: concept(node.key), availableFamilies: 0,
  materialVersions: packs.filter(pack => pack.conceptKey === node.key).map(versionId),
  relations: [...(node.parent ? [{ kind: 'PartOf', sourceId: node.key, targetId: node.parent }] : []), ...node.prerequisites.map(key => ({ kind: 'Prerequisite', sourceId: key, targetId: node.key }))] }))

async function useCatalogue(page: Page, locale: string) {
  const writes: { action: string }[] = []
  const errors: string[] = []
  page.on('pageerror', error => errors.push(error.message))
  const cards = packs.map(pack => ({ id: versionId(pack), materialId: pack.materialKey ?? 'reading:' + pack.conceptKey,
    title: pack.title, summary: pack.lesson.find(block => block.kind === 'paragraph')?.text ?? '', locale: pack.locale,
    concepts: (associations.find(link => link.packKey === pack.key)?.conceptKeys ?? [pack.conceptKey]).map(concept),
    reading: { lastOpenedAt: null as string | null, isRead: false, isBookmarked: false, blockIndex: 0, version: 0 } }))
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
  await page.route('**/api/v1/**', async route => {
    const url = new URL(route.request().url()), path = url.pathname.replace(/\/$/, '')
    if (path === '/api/v1/auth/me') return route.fulfill({ json: { id: 'backend-library-reader', displayName: 'Library fixture', email: 'library@example.test', uiLocale: locale } })
    if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'fixture-csrf' } })
    if (path === '/api/v1/profile') return route.fulfill({ json: { account: { displayName: 'Library fixture' }, focus: { specialization: '', stack: '' }, statistics: {}, topics: [], recentChanges: [] } })
    if (path === '/api/v1/learning/reading-catalogue') return route.fulfill({ json: { topics, materials: cards } })
    if (path === '/api/v1/learning/topics') {
      const start = Number(url.searchParams.get('cursor') ?? 0)
      return route.fulfill({ json: { items: topics.slice(start, start + 100), nextCursor: start + 100 < topics.length ? String(start + 100) : null } })
    }
    if (path === '/api/v1/learning/reading-materials') return route.fulfill({ json: cards.filter(card => !url.searchParams.has('conceptId') || card.concepts.some(item => item.id === url.searchParams.get('conceptId'))) })
    if (path.endsWith('/state')) {
      const card = cards.find(item => path.endsWith('/' + item.id + '/state'))!
      const data = route.request().postDataJSON()
      writes.push(data)
      if (data.action === 'position') card.reading.blockIndex = data.blockIndex
      if (data.action === 'read') card.reading.isRead = data.value
      if (data.action === 'bookmark') card.reading.isBookmarked = data.value
      card.reading.version++
      return route.fulfill({ json: card.reading })
    }
    const pack = packs.find(item => path === '/api/v1/learning/reading-materials/' + versionId(item))
    if (pack) return route.fulfill({ json: { material: cards.find(card => card.id === versionId(pack)), blocks: pack.lesson } })
    if (path === '/api/v1/learning/material-views') {
      const data = route.request().postDataJSON()
      const card = cards.find(item => item.id === data.materialVersionId)
      if (card) card.reading.lastOpenedAt = new Date().toISOString()
      return route.fulfill({ json: { ...data, replayed: false } })
    }
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
  return { errors, cards, writes }
}

for (const locale of ['en', 'ru']) for (const night of [false, true]) test(`backend catalogue ${locale} ${night ? 'night' : 'day'}`, async ({ page }, info) => {
  const { errors, cards } = await useCatalogue(page,locale)
  await page.goto('/learn/materials?language=all')
  await expect(page.locator('.material-section-card')).toHaveCount(18)
  if (!night) await toggleNightAppearance(page)
  await expect(page.locator('.material-section-card').getByRole('heading', { name: 'Docker', exact: true })).toBeVisible()
  await expect(page.locator('.material-section-card').getByRole('heading', { name: 'Kubernetes', exact: true })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.screenshot({ path: `test-results/backend-library/${info.project.name}-${locale}-${night}-subjects.png`, fullPage: true })

  await page.goto('/learn/materials?language=all&search=Kafka')
  await expect(page.locator('.material-card')).toHaveCount(3)
  await page.reload()
  await expect(page.locator('.material-card')).toHaveCount(3)
  await page.goto('/learn/materials?topic=sql&language=all&search=Kafka')
  await expect(page.locator('.material-card')).toHaveCount(0)

  await page.goto('/learn/materials?topic=sql-queries-joins&language=all')
  await expect(page.locator('.material-card')).toHaveCount(1)
  await page.locator('.material-card').click()
  await expect(page.locator('.material-reader')).toBeVisible()
  await expect(page.locator('.material-reader')).toContainText(locale === 'ru' ? 'Источник: Microsoft' : 'Source: Microsoft')
  await expect(page.locator('.material-reader a[href*="learn.microsoft.com"]')).not.toHaveCount(0)
  const articleKey = new URL(page.url()).pathname.split('/').pop()
  const card = cards.find(card => card.id === articleKey)!
  const lessonGroup = page.locator('.lesson-exercises')
  await expect(lessonGroup).toHaveAttribute('lang', card.locale)
  const jump = page.locator('.material-reader-actions').getByRole('link', { name: await lessonGroup.getByRole('heading', { level: 2 }).innerText(), exact: true })
  await jump.focus()
  await jump.press('Enter')
  const lessonTitle = lessonGroup.getByRole('heading', { level: 2 })
  await expect(lessonTitle).toBeFocused()
  await expect(lessonTitle).toBeInViewport()
  await expect(page).toHaveURL(/#lesson-exercises$/)
  await page.reload()
  await expect(lessonTitle).toBeInViewport()
  const options = lessonGroup.getByRole('radio')
  const submit = lessonGroup.getByRole('button', { name: locale === 'ru' ? 'Проверить ответ' : 'Check answer' })
  await expect(submit).toBeDisabled()
  await options.first().focus()
  await options.first().press('Space')
  await submit.press('Enter')
  await expect(lessonGroup.getByRole('status')).toContainText(locale === 'ru' ? 'Неверно' : 'Incorrect')
  await expect(lessonGroup.getByRole('status')).toContainText(locale === 'ru' ? 'Объединяет строки' : 'Combines rows')
  await expect(lessonGroup.getByRole('status')).toBeFocused()
  await page.keyboard.press('Tab')
  await expect(lessonGroup.getByRole('link')).toBeFocused()
  await expect(lessonGroup.getByRole('link')).toHaveAttribute('href', '#reading-block-12')
  await page.keyboard.press('Tab')
  const next = lessonGroup.getByRole('button', { name: locale === 'ru' ? 'Следующий вопрос' : 'Next question' })
  await expect(next).toBeFocused()
  await next.press('Enter')
  await expect(lessonGroup.locator('legend')).toBeFocused()
  const field = lessonGroup.getByRole('textbox')
  await field.fill('2')
  await field.press('Enter')
  await expect(lessonGroup.getByRole('status')).toContainText(locale === 'ru' ? 'первых двух' : 'first two')
  for (const choice of [0, 1, 2]) {
    await next.click()
    await options.nth(choice).check()
    await submit.click()
  }
  await expect(lessonGroup.getByRole('status')).toContainText('4 / 5')
  await expect(lessonGroup.locator('.lesson-best')).toHaveAttribute('data-gold', 'false')
  await expect(page.locator('.reader-footer button')).toHaveAttribute('aria-pressed', 'false')
  await lessonGroup.getByRole('button', { name: locale === 'ru' ? 'Пройти ещё раз' : 'Try again' }).click()
  await expect(options.first()).not.toBeChecked()
  await expect(submit).toBeDisabled()
  await expect(lessonGroup.getByRole('link')).toHaveCount(0)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.screenshot({ path: `test-results/backend-library/${info.project.name}-${locale}-${night}-sql.png` })
  await page.reload()
  await expect(page).toHaveURL(/topic=sql-queries-joins/)

  await page.goto('/learn/materials?topic=rabbitmq-confirms&language=all')
  await expect(page.locator('.material-card')).toHaveCount(1)
  await expect(page.locator('.material-card')).toContainText(locale === 'ru' ? 'Английский' : 'English')
  await page.locator('.material-card').click()
  await expect(page.locator('.material-reader')).toContainText('Open the source link for the article text.')
  await expect(page.locator('.material-reader a[href*="rabbitmq.com"]')).not.toHaveCount(0)
  // The article has only one localization, but both interfaces have an authored exercise set.
  await expect(page.locator('.lesson-exercises')).toHaveAttribute('lang', locale)
  await expect(page.locator('.lesson-exercises h2')).toHaveText(locale === 'ru' ? 'Задания по материалу' : 'Lesson exercises')

  // Related topics must not create phantom exercises or duplicate a task per association.
  const dense = cards.filter(item => item.locale === locale && item.id !== idOf('backend-reading-rabbitmq-en')).reduce((a, b) => a.concepts.length >= b.concepts.length ? a : b)
  await page.goto('/learn/materials/' + dense.id)
  await expect(page.locator('.reader-header h1')).toHaveText(dense.title)
  expect(dense.concepts.length).toBeGreaterThan(1)
  await expect(page.locator('.lesson-exercises')).toHaveCount(1)
  // The short external handoff opens directly above its quiz, with no in-page jump.
  await expect(page.locator('.lesson-exercises-jump')).toHaveCount(0)
  await expect(page.locator('.lesson-exercises legend')).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)

  await page.goto('/learn/materials?topic=csharp-30-aspnet-01-01-http&language=all')
  await expect(page.locator('.reading-breadcrumbs')).toContainText(locale === 'ru' ? 'HTTP и API' : 'HTTP and APIs')
  expect(errors).toEqual([])
})

for (const locale of ['en', 'ru']) test('reader on real security and RabbitMQ courses: ' + locale, async ({ page }, info) => {
  const { errors, cards, writes } = await useCatalogue(page, locale)
  const phone = page.viewportSize()!.width < 700
  const fits = async () => expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  const shot = async (name: string) => {
    await fits()
    await page.screenshot({ path: info.outputPath(name + '.png'), animations: 'disabled' })
  }
  await page.addInitScript(() => {
    Object.defineProperty(navigator, 'clipboard', { value: { writeText: async (value: string) => {
      document.documentElement.dataset.copied = value
    } } })
  })
  const open = async (subject: string, lesson: string) => {
    await page.goto('/learn')
    await page.locator('a[href="/learn/courses/' + subject + '"]').click()
    await page.locator('[data-lesson="' + lesson + '"]').click()
    await expect(page.locator('.reader-header h1')).toHaveText(cards.find(card => card.id === lesson)!.title)
    await expect(page.locator('.reader-trail a')).toHaveAttribute('href', new RegExp('lesson=' + lesson + '$'))
    await expect(page.locator('.reader-meta span')).toHaveCount(3)
    await expect(page.locator('.reader-meta')).toContainText(locale === 'ru' ? 'Чтение начато' : 'Reading started')
    await page.mouse.move(0, 0)
  }
  const secrets = idOf('backend-reading-secrets-' + locale)
  await open('security', secrets)
  const blocks = packs.find(pack => versionId(pack) === secrets)!.lesson
  await expect(page.locator('[data-reading-block]')).toHaveCount(blocks.length)
  const outline = page.locator('.reader-outline')
  await expect(outline).toBeVisible()
  await expect(page.locator('[data-callout=warning]').first()).toContainText('Warning')
  await shot('secrets')
  if (phone) {
    await outline.locator('summary').click()
    await shot('outline')
  }
  const rail = outline.locator(phone ? 'details' : '.reader-rail')
  await expect(rail.locator('a')).toHaveCount(blocks.filter((b,i) => i && b.kind === 'heading').length)
  await rail.locator('a').first().press('Enter')
  const target = blocks.findIndex((b, i) => i && b.kind === 'heading')
  await expect(page).toHaveURL(new RegExp('#reading-block-' + target + '$'))
  await expect(page.locator('#reading-block-' + target)).toBeInViewport()
  if (phone) await expect(outline.locator('details')).not.toHaveAttribute('open', '')
  const code = page.locator('.reading-code').first()
  await expect(code).toHaveAttribute('data-slot','code-block')
  await expect(code.locator('pre')).toHaveAttribute('data-slot','code-block-content')
  await code.scrollIntoViewIfNeeded()
  const wrap = code.locator('button[aria-pressed]')
  await wrap.click()
  await expect(code.locator('pre')).toHaveCSS('white-space', 'pre-wrap')
  const sample = blocks.find(b => b.kind === 'code')!
  await code.locator('button').last().click()
  expect(await page.locator('html').getAttribute('data-copied')).toBe(sample.text)
  await shot('sample')
  await page.evaluate(() => { navigator.clipboard.writeText = async () => { throw new Error('Clipboard permission denied') } })
  await code.locator('[data-slot=code-block-copy-button]').click()
  await expect(code.getByRole('status')).toContainText(locale === 'ru' ? /скопировать/i : /Could not copy/i)
  await expect(code.locator('code')).toHaveText(sample.text!)
  await wrap.click()
  await expect(code.locator('pre')).toHaveCSS('white-space', 'pre')
  await page.locator('.lesson-exercises-jump').click()
  await expect(page.locator('#lesson-exercises')).toBeInViewport()
  await expect(page.locator('.lesson-exercises legend')).toContainText('UserSecretsId')
  await expect(page.locator('.reader-footer button')).toHaveAttribute('aria-pressed', 'false')
  await shot('finish')
  await page.locator('.reader-footer button').click()
  await expect(page.locator('.reader-footer button')).toHaveAttribute('aria-pressed', 'true')
  await page.locator('.reader-neighbours a').first().click()
  await expect(page.locator('[data-lesson="' + secrets + '"]')).toBeInViewport()
  await expect(page.locator('[data-lesson="' + secrets + '"]')).toHaveAttribute('data-state','read')

  const rabbit = idOf('backend-reading-rabbitmq-en')
  await open('messaging', rabbit)
  const source = page.locator('.reader-source')
  await expect(source).toHaveAttribute('href','https://www.rabbitmq.com/docs/confirms')
  await expect(source).toHaveAttribute('target','_blank')
  await expect(page.locator('.reader-outline')).toHaveCount(0)
  await expect(page.locator('[data-reading-block]')).toHaveCount(4)
  await expect(page.locator('.lesson-exercises')).toHaveAttribute('lang', locale)
  const exercises = page.locator('.lesson-exercises')
  await expect(exercises.getByRole('radio')).toHaveCount(3)
  await expect(exercises.locator('legend')).toBeInViewport()
  await shot('rabbitmq')
  await toggleNightAppearance(page)
  await shot('rabbitmq-light')
  await exercises.getByRole('radio').nth(1).check()
  await exercises.getByRole('button').click()
  await expect(exercises.getByRole('status')).toContainText(locale === 'ru' ? 'Верно' : 'Correct')
  await expect(page.locator('.material-practice-link a')).toHaveAttribute('href', /message-ack/)
  const next = page.locator('.reader-next')
  await expect(next).toBeVisible()
  const href = await next.getAttribute('href')
  await next.click()
  await expect(page).toHaveURL(href!)
  await expect(page.locator('.reader-header h1')).toBeVisible()
  expect(writes.filter(item => item.action === 'read')).toHaveLength(1)
  expect(errors).toEqual([])
})

for (const locale of ['en', 'ru']) test('numbered C# samples copy the source, not the gutter: ' + locale, async ({ page }, info) => {
  const { cards, errors } = await useCatalogue(page, locale)
  const ru = locale === 'ru'
  const id = idOf('backend-reading-secrets-' + locale)
  const source = [
    'public sealed class Counter',
    '{',
    '    private int count;',
    '',
    '    public int Next() => ++count;',
    '}',
    '',
  ].join('\n')
  const wide = 'Console.WriteLine("' + 'x'.repeat(160) + '");'
  const blocks = [
    { kind: 'heading', text: ru ? 'Пример' : 'Example' },
    { kind: 'code', language: 'csharp', text: source },
    { kind: 'code', language: 'csharp', text: wide },
  ]
  await page.route('**/api/v1/learning/reading-materials/' + id, route =>
    route.fulfill({ json: { material: cards.find(card => card.id === id), blocks } }))
  await page.addInitScript(() => Object.defineProperty(navigator, 'clipboard', {
    value: { writeText: async (text: string) => { document.documentElement.dataset.copied = text } },
  }))
  await page.goto('/learn/materials/' + id + '#reading-block-1')
  const code = page.locator('#reading-block-1 .reading-code')
  const pre = code.locator('pre')
  await expect(pre).toHaveAttribute('data-numbered', 'true')
  const lines = code.locator('[data-slot=code-block-line]')
  await expect(lines).toHaveCount(6)
  expect(await lines.first().evaluate(el => getComputedStyle(el,'::before').content)).toContain('counter(line)')
  const title = ru ? 'Перенос строк' : 'Wrap lines'
  const wrap = code.getByRole('button', { name: title })
  const copy = code.getByRole('button', { name: ru ? 'Скопировать код' : 'Copy code' })
  await expect(wrap.locator('svg')).toBeVisible()
  await expect(copy.locator('svg')).toBeVisible()
  const phone = page.viewportSize()!.width < 700
  if (phone) {
    for (const button of [wrap, copy]) expect((await button.boundingBox())!.width).toBeGreaterThanOrEqual(40)
  }
  const shot = async (name: string) => {
    await code.evaluate(el => el.scrollIntoView({ block: 'center', behavior: 'instant' }))
    await page.mouse.move(0,0)
    await code.screenshot({ path: info.outputPath(name + '.png'), animations: 'disabled' })
  }
  await shot('numbered-csharp-dark')
  await pre.focus()
  await page.keyboard.press('Shift+Tab')
  await expect(copy).toBeFocused()
  await page.keyboard.press('Shift+Tab')
  await expect(wrap).toBeFocused()
  // Base UI can keep the previous closed tooltip mounted during its exit animation.
  await expect(page.locator('[role=tooltip][data-open]')).toHaveText(title)
  await page.keyboard.press('Enter')
  await expect(wrap).toHaveAttribute('aria-pressed', 'true')
  await page.keyboard.press('Tab')
  await page.keyboard.press('Enter')
  await expect(page.locator('html')).toHaveAttribute('data-copied', source)
  const long = page.locator('#reading-block-2 .reading-code')
  const scroll = long.locator('pre')
  await expect(scroll).toHaveCSS('overflow-x', 'auto')
  expect(await scroll.evaluate(el => el.scrollWidth > el.clientWidth)).toBe(true)
  await long.getByRole('button', { name: title }).click()
  await expect(scroll).toHaveCSS('white-space','pre-wrap')
  expect(await scroll.evaluate(el => el.scrollWidth <= el.clientWidth + 1)).toBe(true)
  await expect(long.locator('[data-slot=code-block-line]')).toHaveCount(1)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await toggleNightAppearance(page)
  await expect(page.locator('html')).not.toHaveClass(/dark/)
  await shot('numbered-csharp-light')
  await expect(page).toHaveURL(/#reading-block-1$/)
  expect(errors).toEqual([])
})

test('unsafe source remains plain text and a downloaded version cannot save marks', async ({ page }) => {
  const { cards, writes, errors } = await useCatalogue(page, 'en')
  const id = idOf('backend-reading-rabbitmq-en')
  const material = { ...cards.find(card => card.id === id), deviceOnly: true }
  const blocks = packs.find(pack => versionId(pack) === id)!.lesson.map(block =>
    block.kind === 'link' ? { ...block, url: 'https://invalid-user@example.test/article' } : block)
  await page.route('**/api/v1/learning/reading-materials/' + id, route => route.fulfill({ json: { material, blocks } }))
  await page.goto('/learn/materials/' + id + '#reading-block-2')
  await expect(page.locator('#reading-block-2')).toBeInViewport()
  await expect(page.locator('.material-reading-content a, .reader-source')).toHaveCount(0)
  await expect(page.locator('[data-reading-block]')).toHaveCount(4)
  await expect(page.locator('.reader-header button')).toBeDisabled()
  await expect(page.locator('.reader-footer button')).toBeDisabled()
  await expect(page.locator('.reader-meta')).toContainText('Downloaded material')
  expect(writes).toEqual([])
  expect(errors).toEqual([])
})

for (const locale of ['en', 'ru']) test('exercise result and gold follow the reader back to SQL, not scrolling or another account: ' + locale, async ({ page }, info) => {
  const { errors } = await useCatalogue(page, locale)
  const id = idOf('backend-reading-sql-joins-' + locale)
  const oldIds = ['en', 'ru'].map(lang => idOf('backend-reading-sql-joins-' + lang)).sort().join('.')
  await page.addInitScript(ids => localStorage.setItem('sensei:lesson-best:v1:backend-library-reader:' + ids + ':2:3:3', '1'), oldIds)
  const dot = page.locator('[data-lesson="' + id + '"]')
  const exercise = page.locator('.lesson-exercises')
  const options = exercise.getByRole('radio')
  const submit = exercise.getByRole('button', { name: locale === 'ru' ? 'Проверить ответ' : 'Check answer' })
  const next = exercise.getByRole('button', { name: locale === 'ru' ? 'Следующий вопрос' : 'Next question' })
  const best = exercise.locator('.lesson-best')
  const back = page.locator('.reader-trail a').first()
  await page.goto('/learn')
  await page.locator('a[href="/learn/courses/sql"]').click()
  await expect(dot).toBeVisible()
  await expect(dot.locator('.lesson-progress')).toHaveCount(0)
  await dot.click()
  await page.locator('.reader-footer button').click()
  await expect(page.locator('.reader-footer button')).toHaveAttribute('aria-pressed', 'true')
  await back.click()
  await expect(dot).toHaveAttribute('data-state', 'read')
  await expect(dot.locator('.lesson-progress')).toHaveCount(0)
  await expect(dot).toHaveAttribute('data-gold', 'false')

  await dot.click()
  await options.nth(1).check()
  await submit.click()
  await expect(best).toContainText('20%')
  await back.click()
  await expect(dot.locator('.lesson-progress')).toHaveAttribute('data-score', '20')
  await page.reload()
  await expect(dot).toContainText('20%')
  await dot.click()
  await options.nth(1).check()
  await submit.click()
  await next.click()
  await exercise.getByRole('textbox').fill('2')
  await submit.click()
  await expect(best).toContainText('40%')
  await expect(exercise.getByRole('link')).toHaveAttribute('href', '#reading-block-22')
  for (const [choice, percent, block] of [[0, 60, 22], [1, 80, 16], [2, 100, 25]]) {
    await next.click()
    await options.nth(choice).check()
    await submit.click()
    await expect(best).toContainText(percent + '%')
    await expect(best).toHaveAttribute('data-gold', String(percent === 100))
    await expect(exercise.getByRole('link')).toHaveAttribute('href', '#reading-block-' + block)
  }
  await expect(exercise.getByRole('status')).toContainText('5 / 5')
  await expect(best).toHaveAttribute('data-gold', 'true')
  await expect(best).toContainText('100%')
  await expect(exercise.getByRole('link')).toHaveAttribute('href', '#reading-block-25')
  await exercise.screenshot({ path: info.outputPath('gold-lesson.png'), animations: 'disabled' })
  await exercise.getByRole('link').click()
  await expect(page.locator('#reading-block-25')).toBeInViewport()
  await expect(page.locator('#reading-block-25')).toContainText(locale === 'ru' ? '10 долларов' : '$10')
  await exercise.getByRole('button', { name: locale === 'ru' ? 'Пройти ещё раз' : 'Try again' }).click()
  await options.first().check()
  await submit.click()
  await expect(best).toContainText('100%')
  await back.click()
  await expect(dot).toHaveAttribute('data-gold', 'true')
  await expect(dot).toHaveAccessibleName(locale === 'ru' ? /Все задания выполнены верно/ : /All exercises correct/)
  await expect(dot.locator('.lesson-progress')).toHaveAttribute('data-score', '100')
  await page.locator('.course-map').screenshot({ path: info.outputPath('gold-roadmap.png'), animations: 'disabled' })

  // The same reviewed EN/RU set shares one score. A different owner on this browser must see no result.
  const translated = idOf('backend-reading-sql-joins-' + (locale === 'ru' ? 'en' : 'ru'))
  await page.goto('/learn/materials/' + translated)
  await expect(best).toContainText('100%')
  await page.route('**/api/v1/auth/me', route => route.fulfill({ json: { id: 'other-reader', displayName: 'Other', email: 'other@example.test', uiLocale: locale } }))
  await page.reload()
  await expect(exercise).toBeVisible()
  await expect(best).toHaveCount(0)
  expect(errors).toEqual([])
})

test('blocked browser storage does not pretend the exercise result was saved', async ({ page }) => {
  await useCatalogue(page, 'en')
  await page.addInitScript(() => {
    const set = Storage.prototype.setItem
    Storage.prototype.setItem = function (key, value) {
      if (key.startsWith('sensei:lesson-best:')) throw new DOMException('Storage unavailable', 'QuotaExceededError')
      return set.call(this, key, value)
    }
  })
  await page.goto('/learn/materials/' + idOf('backend-reading-sql-joins-en'))
  const exercise = page.locator('.lesson-exercises')
  await exercise.getByRole('radio').nth(1).check()
  await exercise.getByRole('button', { name: 'Check answer' }).click()
  await expect(exercise.getByRole('alert')).toContainText('Could not save this result')
  await expect(exercise.getByRole('status')).toContainText('Correct')
  await expect(exercise.locator('.lesson-best')).toHaveCount(0)
})

for (const language of ['en', 'ru']) test('Joins edition follows reading choice, not the interface: ' + language, async ({page}, info) => {
  const {cards, errors, writes} = await useCatalogue(page, language)
  const other = language === 'en' ? 'ru' : 'en'
  const edition = (lang: string) => cards.find(card => card.id === idOf('backend-reading-sql-joins-' + lang))!
  const from = edition(language), to = edition(other)
  from.reading.isRead = true
  from.reading.isBookmarked = true
  from.reading.lastOpenedAt = new Date().toISOString()
  to.reading.blockIndex = 22
  const heading = page.locator('.material-reader h1')
  const switcher = page.locator('.reader-editions')
  const dot = (id: string) => page.locator('[data-lesson="' + id + '"]')
  const back = page.locator('.reader-trail a').first()
  const next = page.locator('.reader-next')
  const prev = page.locator('.reader-prev')
  await page.goto('/learn')
  if (language === 'ru') await toggleNightAppearance(page)
  await page.locator('a[href="/learn/courses/sql"]').click()
  await dot(from.id).click()
  await expect(heading).toHaveText(from.title)
  await expect(switcher.locator('[aria-current]')).toHaveText(language.toUpperCase())
  const original = page.url()
  await selectInterfaceLanguage(page, other)
  await expect(page.locator('.reader-rail h2')).toHaveText(other === 'ru' ? 'На этой странице' : 'On this page')
  await expect(heading).toHaveText(from.title)
  expect(page.url()).toBe(original)
  await expect(back).toHaveAttribute('href', new RegExp('chapter=sql-queries&lesson=' + to.id))
  await expect(page.locator('.reader-neighbours a').first()).toHaveAttribute('href', (await back.getAttribute('href'))!)
  await expect(prev.locator('strong')).toHaveAttribute('lang', language)
  await expect(next.locator('strong')).toHaveAttribute('lang', language)
  const alternate = switcher.getByRole('link')
  await expect(alternate).toHaveAttribute('hreflang', other)
  await expect(alternate).toHaveAttribute('href', '/learn/materials/' + to.id + '?course=sql&chapter=sql-queries#reading-block-22')
  await alternate.focus()
  await page.screenshot({path: info.outputPath('edition-switch.png')})
  await alternate.press('Enter')
  await expect(heading).toHaveText(to.title)
  await expect(page).toHaveURL(/#reading-block-22$/)
  await expect(page.locator('#reading-block-22')).toBeInViewport()
  await expect(page.locator('.reader-footer button')).toHaveAttribute('aria-pressed', 'false')
  await expect(page.locator('.reader-trail button')).toHaveAttribute('aria-pressed','false')
  await expect(page.locator('.reader-rail h2')).toHaveText(other === 'ru' ? 'На этой странице' : 'On this page')
  await page.goBack()
  await expect(heading).toHaveText(from.title)
  await expect(page).toHaveURL(original)
  await expect(page.locator('.reader-footer button')).toHaveAttribute('aria-pressed', 'true')
  await expect(page.locator('.reader-trail button')).toHaveAttribute('aria-pressed', 'true')
  await next.scrollIntoViewIfNeeded()
  await page.screenshot({path: info.outputPath('reader-neighbours.png')})
  await next.click()
  await expect(heading).toHaveAttribute('lang',language)
  await expect(prev).toContainText(from.title)
  await prev.click()
  await expect(heading).toHaveText(from.title)
  await back.click()
  await expect(dot(to.id)).toBeInViewport()
  await expect(dot(from.id)).toHaveCount(0)
  expect(writes.every(change => change.action === 'position')).toBe(true)
  expect(errors).toEqual([])
})

test('an English deep link and history stay exact; Russian has its own position and library filters', async ({page}) => {
  const {cards, errors} = await useCatalogue(page, 'ru')
  const en = idOf('backend-reading-sql-joins-en'), ru = idOf('backend-reading-sql-joins-ru')
  const heading = page.locator('.material-reader h1')
  const other = page.locator('.reader-editions a')
  const target = cards.find(card => card.id === ru)!
  target.reading.blockIndex = 12
  await page.goto('/learn/materials/' + en + '#reading-block-51')
  await expect(heading).toHaveText('Joins (SQL Server)')
  await expect(page.locator('#reading-block-51')).toBeInViewport()
  await expect(other).toHaveAttribute('href', '/learn/materials/' + ru + '#reading-block-12')
  await page.goto('/learn')
  await page.locator('#course-history .material-card').filter({hasText:'Joins (SQL Server)'}).click()
  await expect(heading).toHaveText('Joins (SQL Server)')
  await expect(other).toHaveAttribute('hreflang', 'ru')
  await page.goto('/learn/materials?search=SQL')
  await page.locator('.material-filters select').first().selectOption('en')
  await page.locator('.material-card').filter({hasText:'Joins (SQL Server)'}).click()
  await expect(other).toHaveAttribute('href','/learn/materials/' + ru + '?search=SQL&language=en#reading-block-12')
  await other.click()
  await expect(heading).toHaveText('Соединения (SQL Server)')
  await expect(page.locator('#reading-block-12')).toBeInViewport()
  await expect(page.locator('.reader-trail a').first()).toHaveAttribute('href','/learn/materials?search=SQL&language=en')
  await expect(page.locator('.reader-neighbours')).toHaveCount(0)
  await page.goto('/learn/materials/' + idOf('backend-reading-rabbitmq-en'))
  await expect(heading).toHaveAttribute('lang','en')
  await expect(page.locator('.reader-meta')).toContainText('Английский')
  await expect(page.locator('.reader-editions')).toHaveCount(0)
  expect(errors).toEqual([])
})

for (const reduced of [false, true]) test('a new perfect result moves once, never on revisit or retry: ' + reduced, async ({ page }) => {
  const locale = reduced ? 'ru' : 'en'
  const { errors } = await useCatalogue(page, locale)
  await page.emulateMedia({ reducedMotion: reduced ? 'reduce' : 'no-preference' })
  await page.addInitScript(() => {
    document.addEventListener('animationstart', event => {
      if (event.animationName.startsWith('lesson-award-'))
        document.documentElement.dataset.awards = (document.documentElement.dataset.awards ?? '') + event.animationName + ' '
    })
  })
  const trace = () => page.evaluate(() => document.documentElement.dataset.awards?.trim() ?? '')
  const dot = page.locator('[data-lesson="' + idOf('backend-reading-sql-joins-' + locale) + '"]')
  const exercise = page.locator('.lesson-exercises')
  const best = exercise.locator('.lesson-best')
  const submit = exercise.getByRole('button', {name: reduced ? 'Проверить ответ' : 'Check answer'})
  const next = exercise.getByRole('button', {name: reduced ? 'Следующий вопрос' : 'Next question'})
  const back = page.locator('.reader-trail a').first()
  await page.goto('/learn/courses/sql')
  if (reduced) await toggleNightAppearance(page)
  await dot.click()
  const complete = async () => {
    for (const [i, choice] of [1, '2', 0, 1, 2].entries()) {
      if (i) await next.click()
      if (typeof choice === 'number') await exercise.getByRole('radio').nth(choice).check()
      else await exercise.getByRole('textbox').fill(choice)
      const height = i === 4 ? await best.evaluate(node => node.offsetHeight) : 0
      await submit.click()
      if (i === 4) {
        await expect(best).toHaveAttribute('data-gold','true')
        expect(await best.evaluate(node => node.offsetHeight)).toBe(height)
      }
    }
  }
  await complete()
  await expect.poll(trace).toBe(reduced ? '' : 'lesson-award-in')
  await expect(best).toHaveAttribute('data-earned','false')
  await back.click()
  await expect(dot).toHaveAttribute('data-gold','true')
  await expect(dot).toBeInViewport()
  const both = reduced ? '' : 'lesson-award-in lesson-award-ring'
  await expect.poll(trace).toBe(both)
  await expect(dot).not.toHaveAttribute('data-earned','')
  await dot.click()
  await expect(best).toContainText('100%')
  await complete()
  await selectInterfaceLanguage(page, reduced ? 'en' : 'ru')
  await back.click()
  await expect(page.locator('[data-gold=true].lesson-link')).toBeInViewport()
  expect(await trace()).toBe(both)
  await page.reload()
  await expect(dot).toHaveAttribute('data-gold','true')
  await dot.click()
  await expect(best).toContainText('100%')
  expect(await trace()).toBe('')
  expect(errors).toEqual([])
})

for (const reduced of [false, true]) test('course skeleton reserves the initial cards and refresh stays quiet: ' + reduced, async ({ page }) => {
  const fixture = await useCatalogue(page, reduced ? 'ru' : 'en')
  await page.emulateMedia({ reducedMotion: reduced ? 'reduce' : 'no-preference' })
  let release!: () => void
  const gate = new Promise<void>(resolve => { release = resolve })
  await page.route('**/learning/reading-catalogue', async route => { await gate; await route.fallback() })
  await page.goto('/learn')
  const boxes = (selector: string) => page.locator(selector).evaluateAll(nodes =>
    nodes.slice(0, 3).map(n => { const r=n.getBoundingClientRect(); return [r.left, r.top, r.width, r.height] }))
  let before
  try {
    const shapes = page.locator('.course-placeholders .spp-loading-shapes')
    await expect(shapes).toBeVisible()
    await expect(shapes).toHaveCSS('animation-name', reduced ? 'none' : 'spp-placeholder-in')
    if (!reduced) await expect(shapes).toHaveCSS('animation-duration','0.32s')
    await page.evaluate(() => document.fonts.ready.then(() => undefined))
    before = await boxes('.course-placeholders .spp-loading-group')
  } finally { release() }
  const cards = page.locator('.course-list > li')
  await expect(cards).toHaveCount(18)
  await expect(cards.first()).toHaveCSS('animation-name',reduced ? 'none' : 'spp-content-in')
  await expect(cards.nth(3)).toHaveCSS('animation-name','none')
  const after = await boxes('.course-list > li')
  expect(before).toEqual(after)
  await cards.first().evaluate(n => Promise.all(n.getAnimations().map(a => a.finished.then(() => undefined))))
  // Wait for the refresh to reach React, not just for network headers.
  const counts = cards.first().locator('.course-meta')
  const original = await counts.textContent()
  fixture.cards.forEach(card => { card.reading.isRead = true })
  await page.evaluate(() => {
    document.addEventListener('animationstart', event => {
      if (event.animationName === 'spp-content-in') document.documentElement.dataset.replayed = 'true'
    })
    window.dispatchEvent(new Event('focus'))
  })
  await expect(counts).not.toHaveText(original!)
  expect(await page.evaluate(() => document.documentElement.dataset.replayed)).toBeUndefined()
})

for (const locale of ['en', 'ru']) test('new Docker lesson reaches gold from the roadmap: ' + locale, async ({ page }) => {
  const { errors } = await useCatalogue(page, locale)
  const id = idOf('backend-reading-docker-' + locale)
  await page.goto('/learn/courses/docker')
  const dot = page.locator('[data-lesson="' + id + '"]')
  await dot.click()
  const exercises = page.locator('.lesson-exercises')
  const answers = locale === 'en'
    ? ['App and dependencies', 'Host OS', 'Isolation', 'Portability', 'More instances']
    : ['Приложение и зависимости', 'ОС хоста', 'Изоляция', 'Переносимость', 'Больше экземпляров']
  for (const [index, name] of answers.entries()) {
    if (index) await exercises.getByRole('button').click()
    await exercises.getByRole('radio', { name, exact: true }).check()
    await exercises.getByRole('button').click()
    await expect(exercises.locator('.lesson-best')).toContainText((index + 1) * 20 + '%')
  }
  await expect(exercises.locator('.lesson-best')).toHaveAttribute('data-gold', 'true')
  await page.locator('.reader-trail a').first().click()
  await expect(dot).toHaveAttribute('data-gold', 'true')
  await expect(dot.locator('.lesson-progress')).toHaveAttribute('data-score', '100')
  expect(errors).toEqual([])
})
