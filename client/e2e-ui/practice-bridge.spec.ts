import { expect, test } from '@playwright/test'

for (const locale of ['en', 'ru']) test('reading and profile hand off to existing practice in ' + locale, async ({ page }) => {
  const ru = locale === 'ru'
  const title = ru ? 'Материал для проверки' : 'Reading fixture'
  const supported = [
    { id: 'ack', key: 'messaging-mechanisms-acknowledgements', scenario: 'message-ack' },
    { id: 'scope', key: 'csharp-30-aspnet-03-02-lifetimes', scenario: 'di-scope' },
    { id: 'retry', key: 'http-semantics-idempotency', scenario: 'http-retry' },
  ]
  const unsupported = { id: 'other', key: 'reading-fixture', scenario: null }
  const topics = [...supported, unsupported].map(topic => ({
    ...topic, name: topic.id, description: '', isActive: true, estimate: topic.scenario ? 1 : null,
    practiceEstimate: topic.scenario ? 1 : null, practiceHelpCount: topic.scenario ? 2 : 0,
    experienceEstimate: null, codeChecks: 0, learningFamilies: topic.scenario ? 1 : 0,
  }))
  let work = false
  const cards = topics.map(topic => ({
    id: 'material-' + topic.id, title, summary: '', locale, concepts: [topic],
    reading: { lastOpenedAt: null, isRead: false, isBookmarked: false, blockIndex: 0, version: 0 },
  }))
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  await page.route('**/health', route => route.fulfill({json: {status:'healthy'}}))
  await page.route('**/api/v1/**', async route => {
    const url = new URL(route.request().url())
    const path = url.pathname.replace(/\/$/, '')
    const json = (value: unknown) => route.fulfill({ json: value })
    const account = { id: work ? 'work-owner' : 'reader', displayName: 'Reader', email: 'reader@example.test', uiLocale: locale, accountType: work ? 'Work' : 'Personal' }
    if (path.endsWith('/auth/me')) return json(account)
    if (path.endsWith('/auth/csrf')) return json({token:'test-csrf'})
    if (path.endsWith('/profile')) return json({ account, focus:{specialization:'',stack:''},topics,recentChanges:[],statistics:{totalTopics:4,assessedTopics:3},updatedAt:'2026-12-03T09:00:00Z' })
    if (path.endsWith('/reading-catalogue')) return json({
      topics: topics.map(topic => ({ concept: topic, materialVersions:['material-'+topic.id], availableFamilies:1, relations:[] })),
      materials: cards,
    })
    if (path.endsWith('/learning/reading-materials')) return json(cards.filter(card => !url.searchParams.has('conceptId') || card.concepts[0].id===url.searchParams.get('conceptId')))
    if (path.endsWith('/learning/material-views')) return json({ ...route.request().postDataJSON(), replayed:false })
    const material = cards.find(card => path.endsWith('/reading-materials/'+card.id))
    if (material) return json({material,blocks:[{kind:'paragraph',text:'Example'}]})
    return json({items:[],nextCursor:null})
  })
  const readPath = (id: string) => '/learn/materials/material-' + id + '?topic=' + id + '&language=all'
  const introPath = (scenario: string, returnTo: string) => '/practice/scenarios/' + scenario + '?' + new URLSearchParams({returnTo})
  for (const topic of supported) {
    await page.goto(readPath(topic.id))
    await expect(page.locator('.material-practice-link a')).toHaveAttribute('href', introPath(topic.scenario, readPath(topic.id)))
    await expect(page.locator('.learning-nav a[href*="session-setup"]')).toHaveCount(0)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    const profilePath = '/profile/concepts/' + topic.id + '?section=concepts'
    await page.goto(profilePath)
    await expect(page.locator('.concept-page .profile-library-link')).toHaveAttribute('href', introPath(topic.scenario, profilePath))
    const result = page.locator('.concept-estimate')
    await expect(result).toContainText(ru ? 'Последний случай: верный ответ' : 'Last case: correct')
    await expect(result).toContainText(ru ? 'Случаи с подсказками: 2' : 'Cases with help: 2')
    await expect(result).not.toContainText(/100\s*%/)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  }
  await page.goto(readPath(unsupported.id))
  await expect(page.getByRole('heading',{name:title,exact:true})).toBeVisible()
  await expect(page.locator('.material-practice-link')).toHaveCount(0)
  await page.goto('/profile/concepts/' + unsupported.id)
  await expect(page.getByRole('link',{name:ru?'Открыть раздел практики':'Browse practice'})).toHaveAttribute('href','/practice')
  work = true
  await page.goto(readPath('ack'))
  await expect(page.getByRole('heading',{name:title,exact:true})).toBeVisible()
  await expect(page.locator('.material-practice-link')).toHaveCount(0)
})
