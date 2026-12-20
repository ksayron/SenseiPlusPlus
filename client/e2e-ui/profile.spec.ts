import { selectInterfaceLanguage } from './helpers/account-menu'
import { expect, test, type Page } from '@playwright/test'
import type { DeveloperProfile } from '../src/profile/ProfilePage'

function profile(): DeveloperProfile {
  return {
    account: { displayName: 'Developer', email: 'developer@example.test', createdAt: '2026-09-03T09:00:00Z' },
    focus: { specialization: 'backend', stack: 'C#, .NET' },
    statistics: { assessedTopics: 1, totalTopics: 2, codeChecks: 1 },
    topics: [
      { id: 'collections', key: 'collections-fixture', name: 'Collections', description: 'Collection operations and their cost.', estimate: .375, codeChecks: 1, learningFamilies: 2 },
      { id: 'async', key: 'async-fixture', name: 'Async operations', description: 'Asynchronous operations.', estimate: null, codeChecks: 0, learningFamilies: 0 },
      { id: 'folder', key: 'folder-fixture', name: 'Navigation folder', description: 'Grouping only.', isFolder: true, estimate: null, codeChecks: 0, learningFamilies: 0 },
    ],
    recentChanges: [{ id: 'check-1', kind: 'codeCheck', title: 'Personal project check', receivedAt: '2026-12-03T09:00:00Z', path: '/practice/code-checks?check=check-1', impacts: [{ conceptId: 'collections', name: 'Collections', before: .25, after: .375, score: .5, applied: true }] }],
    updatedAt: '2026-12-03T09:00:00Z',
  }
}
async function setup(page: Page, value: DeveloperProfile, failure = false, locale: 'en' | 'ru' = 'en') {
  const control = { fail: failure }
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  await page.route('**/health', route => route.fulfill({ json: { status: 'Healthy' } }))
  await page.route('**/api/v1/**', route => {
    const path = new URL(route.request().url()).pathname.replace(/\/$/, '')
    if (path === '/api/v1/auth/me') return route.fulfill({ json: { id: 'profile-owner', ...value.account, uiLocale: locale } })
    if (path === '/api/v1/profile') return control.fail ? route.fulfill({ status: 503, json: { detail: 'Profile temporarily unavailable.' } }) : route.fulfill({ json: value })
    if (path === '/api/v1/learning/reading-materials') return route.fulfill({ json: [] })
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
  return control
}

test('profile filters concept estimates without treating folders or unknown concepts as zero', async ({ page }) => {
  const value = profile(); await setup(page, value); await page.goto('/profile')
  await expect(page.locator('.profile-topic')).toHaveCount(1)
  await expect(page.locator('.profile-topic')).toContainText('38%')
  await expect(page.locator('.profile-topic a')).toHaveAttribute('href', '/profile/concepts/collections')
  await page.getByRole('combobox', { name: 'Show concepts', exact: true }).selectOption('all')
  await expect(page.locator('.profile-topic')).toHaveCount(2)
  const unknown = page.locator('.profile-topic').filter({ hasText: 'Async operations' })
  await expect(unknown).toContainText('No estimate yet'); await expect(unknown.locator('meter')).toHaveCount(0)
  await page.getByRole('searchbox', { name: 'Find a concept' }).fill('missing')
  await expect(page.getByText('No concepts match this view.', { exact: true })).toBeVisible()
  await page.getByRole('searchbox', { name: 'Find a concept' }).fill('')
  value.topics[0].estimate = 7 / 12
  await page.getByRole('button', { name: 'Refresh profile' }).click()
  await expect(page.locator('.profile-topic').filter({ hasText: 'Collections' })).toContainText('58%')
  await selectInterfaceLanguage(page, 'ru')
  await expect(page.getByRole('heading', { name: 'Оценки концептов', exact: true })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
})

test('first-time profile and a recoverable load error retain concept navigation', async ({ page }) => {
  const value = profile(); value.topics = value.topics.map(concept => ({ ...concept, estimate: null, codeChecks: 0, learningFamilies: 0 })); value.recentChanges = []
  const control = await setup(page, value, true); await page.goto('/profile')
  await expect(page.getByRole('heading', { name: 'Could not load your profile' })).toBeVisible()
  control.fail = false; await page.getByRole('button', { name: 'Try again' }).click()
  await expect(page.locator('.profile-topic')).toHaveCount(0)
  await page.getByRole('button', { name: 'Show all concepts', exact: true }).click()
  await expect(page.locator('.profile-topic')).toHaveCount(2)
  await expect(page.locator('meter')).toHaveCount(0)
  await expect(page.locator('.profile-topic a').first()).toHaveAttribute('href', /^\/profile\/concepts\//)
})

test('long concept lists expand in batches and search includes hidden results', async ({ page }) => {
  const value = profile()
  const sample = value.topics.find(topic => !topic.isFolder && topic.estimate !== null)!
  value.topics = Array.from({ length: 25 }, (_, i) => ({ ...sample, id: 'topic-' + i, key: 'topic-' + i, name: 'Topic ' + i }))
  await setup(page, value)
  await page.goto('/profile')
  await expect(page.locator('.profile-topic')).toHaveCount(10)
  await page.getByRole('button', { name: /Show more/ }).click()
  await expect(page.locator('.profile-topic')).toHaveCount(20)
  await page.getByRole('searchbox').fill('Topic 24')
  await expect(page.locator('.profile-topic')).toHaveCount(1)
  await expect(page.locator('.profile-topic a')).toHaveAttribute('href', '/profile/concepts/topic-24')
  await page.getByRole('searchbox').clear()
  await expect(page.locator('.profile-topic')).toHaveCount(10)
})

for (const locale of ['en', 'ru'] as const) test('practice estimates distinguish zero from missing: ' + locale, async ({ page }) => {
  const value = profile()
  const sample = value.topics.find(topic => !topic.isFolder)!
  value.topics = [0, 1, .625, null].map((practiceEstimate, i) => ({
    ...sample, id: 'score-' + i, name: 'Score ' + i, key: 'fixture-' + i,
    estimate: null, practiceEstimate, learningFamilies: [1, 1, 3, 0][i], experienceEstimate: .7,
  }))
  await setup(page, value, false, locale)
  await page.goto('/profile')
  const rows = page.locator('.profile-topic')
  await expect(rows).toHaveCount(4)
  const expected = [/^0\s*%$/, /^100\s*%$/, /^63\s*%$/, locale === 'ru' ? 'Оценки пока нет' : 'No estimate yet']
  for (const [i, result] of expected.entries()) {
    const row = rows.nth(i)
    const channels = row.locator('.concept-channel-values strong')
    await expect(channels.first()).toHaveText(result)
    await expect(channels.last()).toHaveText(/^70\s*%$/)
    await expect(row.locator('meter')).toHaveCount(i === 3 ? 0 : 1)
  }
  await page.locator('a[href="/profile/concepts/score-0"]').click()
  await expect(page.locator('.concept-estimate .concept-channel-values strong').first()).toHaveText(/^0\s*%$/)
})

for (const locale of ['en', 'ru'] as const) {
  test('recent dashboard results align with header in populated and empty states: ' + locale, async ({ page }) => {
    const value = profile()
    const activity = value.recentChanges[0]
    activity.kind = 'practice'
    activity.title = 'New practice case'
    activity.impacts[0].name = 'DI service lifetimes'
    activity.impacts[0].after = 0
    await setup(page, value, false, locale)
    await page.addInitScript(mode => localStorage.setItem('sensei:appearance:v1', mode), locale === 'en' ? 'coastal-night' : 'coastal')
    await page.goto('/')
    const card = page.locator('.profile-panel')
    const checkInset = async (selector: string) => {
      await expect(card.locator(selector)).toBeVisible()
      const bounds = await card.evaluate((el, sel) => {
        const header = el.querySelector('h2')!.getBoundingClientRect()
        const headerRow = el.querySelector('header')!
        const right = headerRow.getBoundingClientRect().right - parseFloat(getComputedStyle(headerRow).paddingRight)
        const body = el.querySelector(sel)!
        const rect = body.getBoundingClientRect()
        return [rect.left - header.left, rect.right - right, body.scrollWidth - body.clientWidth]
      }, selector)
      expect(bounds).toEqual([0, 0, 0])
    }
    await checkInset('.knowledge-changes')
    await expect(card.locator('.knowledge-change-topics strong')).toContainText(/0\s*%$/)
    value.recentChanges = []
    await page.reload()
    await checkInset('[data-slot=card-content] > p')
  })
}

for(const locale of ['en','ru'] as const) test('Home and profile distinguish reading, unfinished attempts and latest failed results '+locale,async({page},info)=>{
  const value=profile()
  for(let i=0;i<3;i++) value.recentChanges.unshift({...value.recentChanges[0],id:'event-'+i,title:'Practice '+i,kind:'practice',path:'/practice/runs/event-'+i})
  await setup(page,value,false,locale)
  const ru=locale==='ru'
  const title=ru?'Порядок доставки сообщений':'Message delivery order'
  const concept={id:'messaging',key:'messaging',name:'Messaging',description:'',isActive:true}
  const cards=[{key:'one',title:'RabbitMQ'},{key:'two',title:'HTTP'},{key:'three',title:'C#'}]
  const rows=[
    {id:'active',scenarioKey:'one',completedAt:null},
    {id:'pass',scenarioKey:'three',completedAt:'2026-12-10',correct:true},
    {id:'old',scenarioKey:'three',completedAt:'2026-12-09',correct:false},
    {id:'retry',scenarioKey:'two',completedAt:'2026-12-08',correct:false}
  ]
  await page.route('**/practice/runs',route=>route.fulfill({json:rows}))
  await page.route('**/practice/scenarios?*',route=>route.fulfill({json:cards}))
  await page.route('**/learning/reading-catalogue*',route=>route.fulfill({json:{topics:[{concept,relations:[],availableFamilies:0,materialVersions:['material-1']}],materials:[
    {id:'material-1',materialId:'material-1',title,locale,concepts:[concept],blockCount:10,reading:{blockIndex:3,lastOpenedAt:'2026-12-10T12:00:00Z',isRead:false}}
  ]}}))
  await page.goto('/')
  const home=page.locator('.home-continue')
  await expect(home.locator('a[href="/practice/runs/active"]')).toContainText('RabbitMQ')
  await expect(home.locator('a[href="/practice/scenarios/two"]')).toContainText('HTTP')
  await expect(home.locator('a[href="/practice/scenarios/three"]')).toHaveCount(0)
  await expect(home.locator('a[href*="check-1"]')).toHaveCount(1)
  await expect(home.locator('a[href*="material-1"]')).toContainText(title)
  await expect(page.locator('.knowledge-change-title')).toHaveCount(3)
  await page.screenshot({path:info.outputPath('home.png')})
  await page.goto('/profile')
  const filter=page.getByLabel(ru?'Тип активности':'Activity type')
  await filter.selectOption('reading')
  const list=page.locator('.knowledge-change-title')
  await expect(list).toHaveText(title)
  await expect(list).toHaveAttribute('href',/material-1/)
  await filter.selectOption('codeCheck')
  await expect(list).toHaveText('Personal project check')
  await filter.selectOption('practice')
  await expect(list).toHaveCount(3)
  await filter.selectOption('all')
  await expect(list).toHaveCount(5)
  expect(await page.evaluate(()=>document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.screenshot({path:info.outputPath('activity.png'),fullPage:true})
})
