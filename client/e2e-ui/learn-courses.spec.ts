import { toggleNightAppearance } from './helpers/account-menu'
import { expect, test, type Page } from '@playwright/test'

async function fixtures(page: Page, locale: string, accountType='Personal') {
  const ru = locale === 'ru'
  const topics: unknown[] = []
  function topic(id: string, name: string, parent?: string) {
    const concept = { id, key: id, name, description: '' }
    topics.push({ concept, materialVersions: [], availableFamilies: 0, relations: parent ? [{ sourceId: id, targetId: parent, kind: 'PartOf' }] : [] })
    return concept
  }
  const reading = { isRead: false, isBookmarked: false, lastOpenedAt: null, blockIndex: 0, version: 0 }
  function article(id: string, title: string, concept: ReturnType<typeof topic>, index = 0) {
    return { id, materialId: id, title, concepts: [concept], locale, summary: '', blockCount: 12, reading: {
      ...reading, blockIndex: index, lastOpenedAt: index ? '2026-12-10T10:10:00Z' : null,
    } }
  }
  topic('messaging', 'Messaging')
  topic('rabbitmq', 'RabbitMQ', 'messaging')
  topic('messaging-mechanisms', 'Delivery', 'messaging')
  topic('kafka', 'Kafka', 'messaging')
  topic('empty', 'Unpublished folder', 'messaging')
  const delivery = topic('messaging-mechanisms-acknowledgements', 'Delivery', 'messaging-mechanisms')
  const rabbit = topic('rabbitmq-routing', 'Routing', 'rabbitmq')
  const kafka = topic('kafka-delivery', 'Kafka', 'kafka')
  const first = article('kafka-0', ru ? 'Разделы и смещения' : 'Partitions and offsets', kafka)
  first.reading.isRead = true
  const intro = article('intro', ru ? 'Гарантии доставки' : 'Delivery guarantees', delivery, 5)
  const materials = [
    first, article('kafka-1', ru ? 'Группы потребителей' : 'Consumer groups', kafka, 3),
    intro, { ...intro, id:'other', locale: ru ? 'en' : 'ru', title: 'Translation', reading },
    article('i2', ru ? 'Отказ после обработки' : 'Failure after processing', delivery),
    ...['AMQP', 'Fanout', 'ACK', 'Dead letters', 'TTL', 'Prefetch', 'Publisher confirms'].map((title, i) => article('r' + i, title, rabbit)),
  ]
  for (const [key, name] of [['csharp', 'C#'], ['databases', 'Databases'], ['docker','Docker'], ['architecture','Architecture']]) {
    topic(key, name)
    topic(key + '-sub', name + ' Basics', key)
    materials.push(article(key + '-lesson', name + ' intro', topic(key + '-leaf', name, key + '-sub')))
  }
  let details = 0
  const account = { id: 'reader', displayName: 'Reader', accountType, uiLocale: locale, email: 'reader@example.test' }
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  await page.route('**/health', route => route.fulfill({ json: { status: 'Healthy' } }))
  await page.route('**/api/v1/**', async route => {
    const req = route.request(), path = new URL(req.url()).pathname
    const json = (value: unknown) => route.fulfill({ json: value })
    if (path.endsWith('/auth/me')) return json(account)
    if (path.endsWith('/auth/csrf')) return json({ token: 'fixture' })
    if (path.endsWith('/profile')) return json({ account, topics: [], recentChanges: [], statistics: {} })
    if (path.endsWith('/reading-catalogue')) return json({ topics, materials })
    if (path.endsWith('/material-views')) return json({ replayed: false })
    const material = materials.find(item => path.endsWith('/reading-materials/' + item.id))
    if (material) {
      details++
      return json({ material, blocks: Array.from({ length: 12 }, () => ({ kind: 'paragraph', text: material.title })) })
    }
    if (path.endsWith('/state')) return json(reading)
    return json({ items: [], nextCursor: null })
  })
  return () => details
}

for (const locale of ['en', 'ru']) test('learn courses, chapter jumps, saved percentages and unlocked lessons: ' + locale, async ({ page }, info) => {
  const details = await fixtures(page, locale)
  const check = async () => expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.goto('/learn')
  const covers = page.locator('.course-list .course-cover')
  await expect(covers).toHaveCount(5)
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'coastal-night')
  const darkHeading = await covers.first().locator('h3').evaluate(el => getComputedStyle(el).color)
  await toggleNightAppearance(page)
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'coastal')
  const lightHeading = await covers.first().locator('h3').evaluate(el => getComputedStyle(el).color)
  expect(lightHeading).toBe('rgb(22, 32, 51)')
  expect(darkHeading).toBe('rgb(236, 238, 241)')
  await toggleNightAppearance(page)
  await expect(covers.first().locator('h3')).toHaveCSS('color', darkHeading)
  const positions = await covers.evaluateAll(items => items.map(item => item.getBoundingClientRect().y))
  expect(positions.every((y,i) => !i || y > positions[i - 1])).toBe(true)
  await check()
  await page.screenshot({ path: info.outputPath('courses.png') })
  await page.locator('a[href="/learn/courses/messaging"]').press('Enter')
  const dots = page.locator('.lesson-link')
  await expect(dots).toHaveCount(11)
  await expect(page.locator('.course-summary h2')).toHaveCSS('color', darkHeading)
  await expect(page.locator('.course-chapter')).toHaveCount(3)
  await expect(page.locator('[data-lesson="intro"]')).toHaveAttribute('data-state', 'started')
  await expect(dots.first()).toHaveAttribute('data-state', 'read')
  await expect(page.locator('.lesson-progress, .lesson-link[data-gold=true]')).toHaveCount(0)
  await check()
  await expect(page.locator('.course-scroll-buttons button').last()).toBeEnabled()
  await page.screenshot({ path: info.outputPath('course-map.png') })
  await page.locator('.course-controls [role=combobox]').click()
  await page.getByRole('option', { name:/RabbitMQ/ }).click()
  await expect(page.locator('[data-lesson="r0"]')).toBeInViewport()
  await page.locator('[data-lesson="r0"]').press('End')
  await expect(dots.last()).toBeFocused()
  await expect(dots.last()).toBeInViewport()
  expect(details()).toBe(0)
  await page.screenshot({ path: info.outputPath('last-lesson.png') })
  await dots.last().press('Enter')
  await expect(page.locator('.material-reader h1')).toHaveText('Publisher confirms')
  await page.locator('.reading-breadcrumbs a').first().click()
  await expect(dots.last()).toBeInViewport()
  await dots.last().press('Home')
  await expect(dots.first()).toBeFocused()
  await page.locator('[data-lesson="intro"]').click()
  await expect(page).toHaveURL(/reading-block-5$/)
  await expect(page.locator('.material-practice-link a')).toHaveAttribute('href', /message-ack/)
  await check()
})

for (const locale of ['en','ru']) test('Course practice uses published exercises and respects the workspace '+locale,async({page},info)=>{
  await fixtures(page,locale)
  const chapter={courseKey:'messaging',chapterKey:'messaging-mechanisms',conceptKey:'messaging-mechanisms-acknowledgements'}
  await page.route('**/practice/scenarios?*',route=>route.fulfill({json:[
    {...chapter,key:'message-ack',title:'RabbitMQ'},
    {...chapter,key:'procedure-abc',title:'Delivery v1'}
  ]}))
  await page.goto('/learn/courses/messaging')
  const link=page.locator('.chapter-task[href*="procedure-abc"]')
  await expect(link).toContainText('Delivery v1')
  await expect(link).toHaveAttribute('href',/returnTo=/)
  await link.scrollIntoViewIfNeeded()
  await page.screenshot({path:info.outputPath('chapter.png')})
  expect(await page.evaluate(()=>document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await fixtures(page,locale,'Work')
  await page.reload()
  await expect(page.locator('.course-chapter')).toHaveCount(3)
  await expect(page.locator('.chapter-task')).toHaveCount(0)
})
