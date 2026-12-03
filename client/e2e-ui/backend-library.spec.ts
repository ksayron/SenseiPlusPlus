import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { expect, test } from '@playwright/test'
import { toggleNightAppearance } from './helpers/account-menu'

// Real generated catalogue and source excerpts; only accounts and API state are fixtures.
const content = resolve(process.cwd(), '../backend/src/Modules/Learning/Sensei.Modules.Learning.Application/Content/Reading')
const nodes = JSON.parse(readFileSync(resolve(content, 'catalog.json'), 'utf8')) as { key: string; name: string; description: string; parent: string | null; prerequisites: string[] }[]
const packs = JSON.parse(readFileSync(resolve(content, 'packs.json'), 'utf8')) as { key: string; conceptKey: string; materialKey?: string; locale: string; title: string; lesson: { kind: string; text?: string; url?: string }[] }[]
const associations = JSON.parse(readFileSync(resolve(content, 'associations.json'), 'utf8')) as { packKey: string; conceptKeys: string[] }[]
const concept = (key: string) => ({ id: key, ...nodes.find(node => node.key === key)! })
const topics = nodes.map(node => ({ concept: concept(node.key), availableFamilies: 0,
  materialVersions: packs.filter(pack => pack.conceptKey === node.key).map(pack => pack.key),
  relations: [...(node.parent ? [{ kind: 'PartOf', sourceId: node.key, targetId: node.parent }] : []), ...node.prerequisites.map(key => ({ kind: 'Prerequisite', sourceId: key, targetId: node.key }))] }))

for (const locale of ['en', 'ru']) for (const night of [false, true]) test(`backend catalogue ${locale} ${night ? 'night' : 'day'}`, async ({ page }, info) => {
  const errors: string[] = []
  page.on('pageerror', error => errors.push(error.message))
  const cards = packs.map(pack => ({ id: pack.key, materialId: pack.materialKey ?? 'reading:' + pack.conceptKey,
    title: pack.title, summary: pack.lesson.find(block => block.kind === 'paragraph')?.text ?? '', locale: pack.locale,
    concepts: (associations.find(link => link.packKey === pack.key)?.conceptKeys ?? [pack.conceptKey]).map(concept),
    reading: { lastOpenedAt: null, isRead: false, isBookmarked: false, blockIndex: 0, version: 0 } }))
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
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
    const pack = packs.find(item => path === '/api/v1/learning/reading-materials/' + item.key)
    if (pack) return route.fulfill({ json: { material: cards.find(card => card.id === pack.key), blocks: pack.lesson } })
    if (path === '/api/v1/learning/material-views') return route.fulfill({ json: { ...route.request().postDataJSON(), replayed: false } })
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
  await page.goto('/learn/materials?language=all')
  await expect(page.locator('.material-section-card')).toHaveCount(18)
  if (night) await toggleNightAppearance(page)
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

  await page.goto('/learn/materials?topic=csharp-30-aspnet-01-01-http&language=all')
  await expect(page.locator('.reading-breadcrumbs')).toContainText(locale === 'ru' ? 'HTTP и API' : 'HTTP and APIs')
  expect(errors).toEqual([])
})
