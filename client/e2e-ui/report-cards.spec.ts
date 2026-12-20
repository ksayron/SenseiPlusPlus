import { expect, test, type Page } from '@playwright/test'
import en from '../src/i18n/en.json' with { type: 'json' }
import ru from '../src/i18n/ru.json' with { type: 'json' }
import { toggleNightAppearance } from './helpers/account-menu'

const summary = 'Added duplicate detection and recovery for message processing.'
const tr = (locale: string, key: string) => ((locale === 'ru' ? ru : en) as Record<string, string>)[key] ?? key
async function setup(page: Page, locale: 'en' | 'ru', role: 'Lead' | 'Observer' | 'Personal', mode: 'Quiz' | 'Reviewed' | 'HOTFIX' = 'Quiz', context = false) {
  const errors: string[] = [], state = { denied: false, expired: false, contextDenied: false }
  page.on('pageerror', e => errors.push(e.message))
  await page.addInitScript(locale => localStorage.setItem('sensei:locale:v1', locale), locale)
  const account = { id: 'owner', email: 'owner@example.test', displayName: 'Developer', accountType: role === 'Personal' ? 'Personal' : 'Work', organizationId: role === 'Personal' ? null : 'company', uiLocale: locale, answerLanguage: 'en', timeZone: 'UTC' }
  const project = { id: 'project', name: 'Message service', summary: 'Processing messages', role, versionToken: 'djE6MQ' }
  const snapshot = { approvedAt: '2026-12-08T10:00:00Z', sources: [{ url: 'https://gitlab.company.test/gitlab/company/messages/-/issues/1', title: 'Message processing requirements', author: 'project-lead', revision: 'requirement-version-one', fetchedAt: '2026-12-08T09:55:00Z', text: 'Return the original result for a repeated message.\nPreserve authorization and cancellation.', limitations: [] }] }
  const unavailable = { id: 'report', title: '', summary: '', contextAccess: 'Denied' }
  const safe = { id: 'report', title: 'Message retries', summary, ...(mode === 'HOTFIX' ? { mode } : {}) }
  await page.route('**/health', route => route.fulfill({ json: { status: 'Healthy' } }))
  await page.route('**/api/v1/**', async route => {
    const path = new URL(route.request().url()).pathname.replace(/\/$/, '')
    if (path === '/api/v1/auth/me') return route.fulfill({ json: account })
    if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'csrf' } })
    if (path === '/api/v1/organizations/current') return route.fulfill({ json: { id: 'company', name: 'Example company', isManager: false } })
    if (path === '/api/v1/organizations/company/projects') return route.fulfill({ json: { items: [project], nextCursor: null } })
    if (path === '/api/v1/organizations/company/projects/project') return route.fulfill({ json: project })
    if (path.endsWith('/reports/report')) return state.denied ? route.fulfill({ status: 404, json: { detail: 'Unavailable' } }) : state.contextDenied ? route.fulfill({ json: unavailable }) : route.fulfill({ json: role === 'Observer' ? safe : { ...safe, mode, fileChanges: mode === 'Reviewed' && !state.expired ? [{path:'src/worker.cs',added:12,removed:2,summary:'Checks for duplicate message IDs before processing.'}] : null, externalContext: context ? snapshot : null, contextWarningAccepted: context, organizationId: 'company', projectId: 'project', repositoryId: 'repository', checkRevision: 2, fingerprint: 'a'.repeat(64), review: mode === 'Reviewed' ? { revision: 4, rulesRevision: 3, limitations: ['No tests were executed'], findings: [{ id: 'f1', path: 'src/worker.cs', sourceLine: 8, severity: 'Low', confidence: 'Medium', message: 'Naming ambiguity', reason: 'The local name needs context.', suggestedAction: 'Clarify or explain the convention.', resolution: 'Disputed', explanation: 'The project convention is intentional.', limitations: [] }] } : null, authorName: 'Former developer', authorActive: false, submittedAt: '2026-12-07T09:00:00Z', detailsExpireAt: '2027-01-07T09:00:00Z', detailsExpired: state.expired, model: 'company/model', assisted: true, answerAware: false,
      verification: state.expired || mode === 'HOTFIX' ? null : { attempt: 1, deductions: false, raw: 0.5, adjusted: 0.5,
        observations: [{questionId:'q1', ai:true, interrupted:true}], credits:[{id:'q1', raw:0.5, adjusted:0.5, flagged:true, recovery:null}] },
      questions: state.expired ? null : mode === 'HOTFIX' ? [] : [{ id: 'q1', prompt: 'How are duplicate messages detected?', answer: 'Record a stable operation identity.', score: .5, feedback: 'Explain atomicity as well.', criterion: 'Identify the atomicity boundary.' }] } })
    if (path.endsWith('/reports') && path.includes('/organizations/')) return route.fulfill({ json: { items: [state.contextDenied ? unavailable : safe], nextCursor: null } })
    if (path.endsWith('/review-rules')) return route.fulfill({ status: 404, json: {} })
    if (path === '/api/v1/profile') return route.fulfill({ json: { account: { ...account, createdAt: '2026-11-01T00:00:00Z' }, focus: { specialization: '', stack: '' }, topics: [{ id: 'topic', name: 'Message processing', key: 'messages', estimate: null, experienceEstimate: .4, codeChecks: 1, learningFamilies: 0 }], statistics: { assessedTopics: 0, totalTopics: 1, codeChecks: 1 }, recentChanges: [], updatedAt: '2026-12-07T09:00:00Z' } })
    if (path === '/api/v1/work-knowledge/values') return route.fulfill({ json: { items: [{ conceptId: 'topic', name: 'Message processing', value: .4, version: 1, reportId: 'personal-report' }] } })
    if (path === '/api/v1/work-knowledge/reports') return route.fulfill({ json: { items: [{ id: 'personal-report', state: 'Applied', digest: 'digest', createdAt: '2026-12-07T09:00:00Z', appliedAt: '2026-12-07T09:00:00Z', report: { model: 'agent/model', assessmentPolicy: 'own-project-experience-v2', presentation: { title: safe.title, summary }, concepts: [{ conceptId: 'topic', previousValue: .6, newValue: .4, state: 'Changed', feedback: 'Reasoning requires an explicit atomicity boundary.', assistance: 'ModelAssisted', answerAware: false }] } }], nextCursor: null } })
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
  return { errors, state }
}

for (const locale of ['en', 'ru'] as const) for (const role of ['Lead', 'Observer'] as const) {
  test(`report projection ${role} ${locale}`, async ({ page }, info) => {
    const f = await setup(page, locale, role)
    await page.goto('/work?project=project&report=report')
    const report = page.getByRole('article', { name: 'Message retries' })
    await expect(report).toContainText(summary)
    if (role === 'Lead') await expect(report).toContainText(tr(locale, 'AI app or site in focus'))
    else await expect(report).not.toContainText(tr(locale, 'AI app or site in focus'))
    if (role === 'Lead') { await expect(report).toContainText('Record a stable operation identity.'); await expect(report).toContainText(tr(locale, 'Former Work account')) }
    else { await expect(report).not.toContainText('Record a stable operation identity.'); await expect(report).not.toContainText('company/model') }
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: info.outputPath(`report-${role}-${locale}-dark.png`), fullPage: true, animations: 'disabled' })
    await toggleNightAppearance(page)
    await page.screenshot({ path: info.outputPath(`report-${role}-${locale}-light.png`), fullPage: true, animations: 'disabled' })
    if (role === 'Lead') {
      f.state.expired = true
      await page.getByRole('button', { name: tr(locale, 'Refresh reports'), exact: true }).click()
      await expect(report).not.toContainText('Record a stable operation identity.')
      await expect(report).toContainText(tr(locale, 'The retention period for questions and answers has ended. The summary remains available.'))
      f.state.denied = true
      await page.getByRole('button', { name: tr(locale, 'Refresh reports'), exact: true }).click()
      await expect(report).toHaveCount(0)
    }
    expect(f.errors).toEqual([])
  })
}
for (const locale of ['en', 'ru'] as const) test(`personal report preserves decreases and copies the bullet ${locale}`, async ({ page }, info) => {
  const f = await setup(page, locale, 'Personal')
  await page.addInitScript(() => Object.defineProperty(navigator, 'clipboard', { value: { writeText: async (text: string) => { (window as unknown as { copied: string }).copied = text } } }))
  await page.goto('/profile')
  const report = page.locator('#private-report-personal-report')
  await expect(report).toContainText(/60\s*% → 40\s*%/)
  await expect(report).toContainText(summary)
  await report.getByRole('button', { name: tr(locale, 'Copy bullet'), exact: true }).click()
  expect(await page.evaluate(() => (window as unknown as { copied: string }).copied)).toBe(summary)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.screenshot({ path: info.outputPath(`personal-report-${locale}-dark.png`), fullPage: true, animations: 'disabled' })
  await toggleNightAppearance(page)
  await page.screenshot({ path: info.outputPath(`personal-report-${locale}-light.png`), fullPage: true, animations: 'disabled' })
  expect(f.errors).toEqual([])
})

for (const locale of ['en', 'ru'] as const) for (const role of ['Lead', 'Observer'] as const) for (const mode of ['Reviewed', 'HOTFIX'] as const) {
  test(`review report ${mode} ${role} ${locale}`, async ({ page }, info) => {
    const f = await setup(page, locale, role, mode)
    await page.goto('/work?project=project&report=report')
    const report = page.getByRole('article', { name: 'Message retries' })
    await expect(report).toContainText(summary)
    if (mode === 'HOTFIX') {
      await expect(report).toContainText(tr(locale, 'HOTFIX / unchecked'))
      await expect(report).not.toContainText(tr(locale, 'AI assessment reported by the agent. Limited to the questions in this check.'))
    } else if (role === 'Lead') {
      await expect(report).toContainText('The project convention is intentional.')
      await expect(report).toContainText('No tests were executed')
      await expect(report).toContainText(tr(locale, 'Low severity'))
    } else {
      await expect(report).not.toContainText('The project convention is intentional.')
      await expect(report).not.toContainText('No tests were executed')
      f.state.expired = true
      await page.getByRole('button', { name: tr(locale, 'Refresh reports'), exact: true }).click()
      await expect(report).not.toContainText('The project convention is intentional.')
      await expect(report).not.toContainText(tr(locale, 'Former Work account'))
    }
    if (role === 'Lead') {
      if (mode !== 'HOTFIX') await report.getByRole('tab',{name:tr(locale, 'Details')}).click()
      await expect(report.getByText(tr(locale,'Submission attributes'),{exact:true})).toBeVisible()
      await expect(report).toContainText('a'.repeat(64))
    } else await expect(report.getByText(tr(locale, 'Submission attributes'), { exact: true })).toHaveCount(0)
    if (mode === 'HOTFIX') {
      await page.getByRole('button', { name: 'Message retries', exact: true }).click()
      const card = page.getByRole('listitem').filter({has:page.getByRole('button',{name:'Message retries',exact:true})})
      await expect(card.getByRole('button')).toHaveAttribute('aria-expanded','false')
      await expect(report).toHaveCount(0)
      await expect(card.getByText(tr(locale, 'HOTFIX / unchecked'), { exact: true })).toBeVisible()
      await page.getByRole('button', { name: 'Message retries', exact: true }).click()
    }
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: info.outputPath(`review-${mode}-${role}-${locale}.png`), fullPage: true, animations: 'disabled' })
    if (role === 'Lead') {
      f.state.expired = true
      await page.getByRole('button', { name: tr(locale, 'Refresh reports'), exact: true }).click()
      if (mode === 'Reviewed') {
        await expect(report).toContainText(tr(locale,'Review revision'))
        await report.getByRole('tab',{name:tr(locale,'Findings')}).click()
        await expect(report).toContainText('The project convention is intentional.')
        await expect(report).toContainText('No tests were executed')
        await report.getByRole('tab',{name:tr(locale,'Questions')}).click()
        await expect(report).toContainText(tr(locale, 'The report details have expired. The summary remains available.'))
        await expect(report).toContainText(tr(locale, 'Former Work account'))
        await expect(report).not.toContainText('Record a stable operation identity.')
        await expect(report).not.toContainText('Explain atomicity as well.')
        await expect(report).not.toContainText('Identify the atomicity boundary.')
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
      }
      await page.screenshot({ path: info.outputPath(`expired-${mode}-${role}-${locale}.png`), fullPage: true, animations: 'disabled' })
      if (mode === 'HOTFIX') await expect(report).toContainText(tr(locale, 'HOTFIX / unchecked'))
    }
    expect(f.errors).toEqual([])
  })
}

for (const locale of ['en', 'ru'] as const) test(`GitLab report snapshot and access loss ${locale}`, async ({ page }, info) => {
  const f = await setup(page, locale, 'Lead', 'Reviewed', true)
  await page.goto('/work?project=project&report=report')
  const report = page.getByRole('article', { name: 'Message retries' })
  await report.getByRole('tab',{name:tr(locale,'Details')}).click()
  await report.getByText('Message processing requirements', { exact: true }).click()
  await expect(report).toContainText('Return the original result for a repeated message.')
  await expect(report).toContainText('requirement-version-one')
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.screenshot({ path: info.outputPath(`gitlab-report-${locale}-dark.png`), fullPage: true, animations: 'disabled' })
  await toggleNightAppearance(page)
  await page.screenshot({ path: info.outputPath(`gitlab-report-${locale}-light.png`), fullPage: true, animations: 'disabled' })
  f.state.contextDenied = true
  await page.getByRole('button', { name: tr(locale, 'Refresh reports'), exact: true }).click()
  await expect(page.getByRole('article', { name: tr(locale, 'GitLab context unavailable') })).toBeVisible()
  await expect(page.getByText('Return the original result for a repeated message.', { exact: false })).toHaveCount(0)
  await expect(page.getByText('Message retries', { exact: true })).toHaveCount(0)
  expect(f.errors).toEqual([])
})

for (const locale of ['en', 'ru'] as const) {
  test(`reports page on demand and recover from a stale cursor ${locale}`, async ({ page }) => {
    await setup(page, locale, 'Lead')
    let state: 'transient' | 'ok' | 'stale' | 'denied' = 'transient'
    const calls: (string | null)[] = []
    await page.route(/\/projects\/project\/reports\?/, route => {
      const url = new URL(route.request().url())
      const cursor = url.searchParams.get('cursor')
      calls.push(cursor)
      expect(url.searchParams.get('limit')).toBe('25')
      if (!cursor && state === 'denied') return route.fulfill({ status: 403, json: { code: 'unavailable' } })
      if (!cursor) return route.fulfill({ json: { items: [{ id: 'new', title: 'Newest report', summary: '' }], nextCursor: 'older+/=' } })
      if (cursor === 'older+/=' && state === 'ok') return route.fulfill({ json: { items: [{ id: 'report', title: 'Message retries', summary }], nextCursor: 'last' } })
      const status = state === 'stale' ? 400 : state === 'denied' ? 403 : 503
      return route.fulfill({ status, json: { code: state === 'stale' ? 'invalid_cursor' : 'unavailable' } })
    })
    await page.goto('/work?project=project&report=report')
    const latest = page.getByRole('button', { name: 'Newest report' })
    const more = page.getByRole('button', { name: tr(locale, 'Load more reports'), exact: true })
    const reload = page.getByRole('button', { name: tr(locale, 'Refresh reports'), exact: true })
    await expect(latest).toBeVisible()
    await expect(page.getByRole('article', { name: 'Message retries' })).toBeVisible()
    await expect(page.getByRole('heading', { name: 'Message retries', exact: true })).toHaveCount(1)
    expect(calls.filter(Boolean)).toEqual([])
    await more.click()
    await expect(page.getByText(tr(locale, 'Could not load more reports. Try again.'))).toBeVisible()
    await expect(latest).toBeVisible()
    state = 'ok'
    await more.click()
    await expect(page.getByRole('button', { name: 'Message retries', exact: true })).toBeVisible()
    await expect(page.getByRole('heading', { name: 'Message retries', exact: true })).toHaveCount(1)
    state = 'stale'
    await more.click()
    await expect(page.getByText(tr(locale, 'Refresh reports to continue loading the list.'))).toBeVisible()
    await expect(more).toHaveCount(0)
    expect(calls.filter(Boolean)).toEqual(['older+/=', 'older+/=', 'last'])
    await reload.click()
    await expect(more).toBeVisible()
    await expect(page.getByRole('button', { name: 'Message retries', exact: true })).toHaveCount(0)
    const beforeFocus = calls.length
    await page.evaluate(() => window.dispatchEvent(new Event('focus')))
    await expect.poll(() => calls.length).toBeGreaterThan(beforeFocus)
    await expect(more).toBeVisible()
    expect(calls.filter(Boolean)).toHaveLength(3)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    state = 'denied'
    await more.click()
    await expect(page.getByText(tr(locale, 'Could not load check reports. Refresh and try again.'))).toBeVisible()
    await expect(latest).toHaveCount(0)
    await expect(page.getByRole('article', { name: 'Message retries' })).toHaveCount(0)
    await expect(page.getByText('Record a stable operation identity.', { exact: true })).toHaveCount(0)
    await reload.click()
    await expect(page.getByText(tr(locale, 'Could not load check reports. Refresh and try again.'))).toBeVisible()
    await expect(page.getByRole('article', { name: 'Message retries' })).toHaveCount(0)
    state = 'ok'
    await reload.click()
    await expect(page.getByRole('article', { name: 'Message retries' })).toContainText('Record a stable operation identity.')
  })
}

for(const locale of ['en','ru'] as const) test(`report tiles from overview through reviews ${locale}`,async({page},info)=>{
 await setup(page,locale,'Lead','Reviewed')
 const rows=[{id:'report',title:'Keep watchlist additions idempotent',summary:'Adding the same company twice leaves a single saved watchlist entry.'},{id:'hot',title:'Restore the order draft',summary:'Retain the pending order when the submission outcome is unclear.',mode:'HOTFIX'},{id:'restricted',title:'hidden stale title',summary:'hidden stale summary',contextAccess:'Denied'}]
 await page.route('**/organizations/company/projects/project/reports?*',r=>r.fulfill({json:{items:rows,nextCursor:null}}))
 await page.goto('/work?project=project&section=overview')
 const cards=page.locator('.review-tile');await expect(cards).toHaveCount(3);await expect(cards.first()).toContainText(rows[0].summary);await expect(cards.nth(1)).toContainText(tr(locale,'HOTFIX / unchecked'));await expect(cards.last()).not.toContainText('hidden stale')
 const screenshot=async(name:string)=>page.screenshot({path:info.outputPath(name+'.png'),fullPage:true,animations:'disabled'})
 await screenshot('overview');await cards.first().getByRole('link').click();await expect(page).toHaveURL(/report=report/);await expect(page.locator('.report-detail')).toBeVisible()
 await page.getByRole('button',{name:rows[0].title,exact:true}).click();await expect(page.locator('.report-detail')).toHaveCount(0);await expect(cards.first()).toContainText(rows[0].summary);await screenshot('reviews')
 expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true)
})

test('background refresh restores page depth and disclosures without retaining revoked data',async({page})=>{
 const f=await setup(page,'en','Lead','Reviewed')
 let generation=0,revoked=false
 await page.route(/\/projects\/project\/reports\?/,r=>{
   const cursor=new URL(r.request().url()).searchParams.get('cursor')
   if(!cursor){generation++;return r.fulfill({json:{items:[{id:'new',title:'Newest',summary:''}],nextCursor:'page-'+generation}})}
   if(revoked)return r.fulfill({status:403,json:{}})
   return r.fulfill({json:{items:[{id:'report',title:'Message retries',summary}],nextCursor:null}})
 })
 await page.goto('/work?project=project&section=reviews')
 await page.getByRole('button',{name:'Load more reports'}).click()
 await page.getByRole('button',{name:'Message retries'}).click()
 const article=page.getByRole('article',{name:'Message retries'})
 await article.getByRole('tab',{name:/Questions/}).click()
 const question=article.locator('[data-slot=accordion-item]').filter({hasText:'How are duplicate messages detected?'})
 const trigger=question.getByRole('button')
 await trigger.click()
 await expect(trigger).toHaveAttribute('aria-expanded','false')
 await trigger.click()
 await expect(trigger).toHaveAttribute('aria-expanded','true')
 const before=generation;await page.evaluate(()=>window.dispatchEvent(new Event('focus')))
 await expect.poll(()=>generation).toBeGreaterThan(before)
 await expect(page.getByRole('button',{name:'Message retries'})).toBeVisible()
 await expect(trigger).toHaveAttribute('aria-expanded','true');await expect(question.getByText('Final answer')).toBeVisible()
 f.state.expired=true;await page.evaluate(()=>window.dispatchEvent(new Event('focus')))
 await expect(article.getByText(tr('en','The report details have expired. The summary remains available.'))).toBeVisible()
 await expect(question).toHaveCount(0)
 revoked=true;await page.evaluate(()=>window.dispatchEvent(new Event('focus')))
 await expect(page.getByRole('alert').filter({hasText:'Could not load check reports'})).toBeVisible()
 await expect(article).toHaveCount(0);await expect(page.getByRole('button',{name:'Message retries'})).toHaveCount(0)
})

test('StockLab report reading, disclosure, keyboard and long text', async ({ page }, info) => {
  const { errors } = await setup(page, 'en', 'Lead', 'Reviewed')
  const watch = { id:'watch', title:'Keep watchlist additions idempotent', summary:'Two requests to follow the same company should leave one watchlist entry, even when the requests overlap. The review distinguishes a duplicate from an unrelated database failure.' }
  const orders = { id:'orders', title:'Keep a draft order after an ambiguous submission', summary:'An order can reach the trading service even if the client never receives a receipt. Preserve the draft until the outcome is known.' }
  const rows = [orders, watch]
  const report = { ...watch, mode:'Reviewed', authorName:'laoban', authorActive:true, submittedAt:'2026-12-11T14:36:00Z', completedAt:'2026-12-11T14:30:00Z', sendingConfirmedAt:'2026-12-11T14:35:00Z', detailsExpireAt:'2027-01-11T14:36:00Z', fingerprint:'b'.repeat(64), organizationId:'company', projectId:'project', repositoryId:'stocklab', checkRevision:1, model:'Qwen · demo fixture', assisted:false, review:{revision:1,rulesRevision:3, limitations:['Synthetic Smart Labs review. No live model or database contention test was run.'], findings:[{
    id:'f', path:'src/StockLab/Watchlists/WatchlistService.cs', sourceLine:84, severity:'Low', confidence:'High', resolution:'LeftUnchanged',
    message:'Sequential retries do not cover overlapping inserts.',
    reason:'Both requests can read an empty watchlist before either insert commits. The sequential test never reaches that branch.',
    suggestedAction:'Start two inserts in separate database sessions. Verify that both calls return the same entry and only one row remains.',
    explanation:'The unique index already prevents duplicate rows. The parallel test will be added to the database suite.', limitations:[]
  }]}, questions:[
    {id:'q1',prompt:'An add succeeded but its response was lost. What should the retry change?',answer:'Nothing. Return the existing entry for the same account and company.',score:1,feedback:'The retry preserves the original entry without creating a second one.',criterion:'Repeat the request without creating another row.'},
    {id:'q2',prompt:'How would you show the duplicate-handling path works under contention?',answer:'Send the same request twice.',score:.5,feedback:'Use separate database sessions and overlap the writes.',criterion:'Exercise two concurrent requests.'}
  ]}
  await page.route('**/api/v1/organizations/current', r => r.fulfill({json:{id:'company', name:'Smart Labs',isManager:false}}))
  await page.route('**/organizations/company/projects*', r => r.fulfill({json:{items:[{id:'project',name:'StockLab',role:'Lead'}],nextCursor:null}}))
  await page.route('**/projects/project/reports?*', r => r.fulfill({json:{items:rows,nextCursor:null}}))
  await page.route('**/projects/project/reports/watch', r => r.fulfill({json:report}))
  await page.goto('/work?project=project&section=reviews&report=watch')
  const article=page.getByRole('article',{name:watch.title})
  await expect(article).toContainText(watch.summary)
  await page.evaluate(()=>document.fonts.ready)
  const capture = (name:string) => page.screenshot({path:info.outputPath(name+'.png'),animations:'disabled',fullPage:true})
  await expect(article.getByRole('heading',{name:watch.title})).toBeVisible()
  const findings=article.getByRole('tab',{name:/Findings/})
  const questions=article.getByRole('tab',{name:/Questions/})
  await expect(findings).toHaveAttribute('aria-selected','true')
  await expect(article.getByText(report.review.findings[0].suggestedAction)).toBeVisible()
  await page.mouse.click(8,900)
  await capture('StockLab-findings')
  await findings.focus()
  await findings.press('ArrowRight')
  await expect(questions).toBeFocused()
  await questions.press('Enter')
  await expect(article.getByText(report.questions[0].answer)).toBeVisible()
  await article.getByRole('button',{name:/How would you/}).press('Enter')
  await expect(article.getByText(report.questions[1].feedback)).toBeVisible()
  await page.mouse.click(8,900)
  await capture('StockLab-questions')
  await toggleNightAppearance(page)
  await capture('StockLab-light')
  await article.getByRole('tab',{name:'Details'}).click()
  await expect(article.getByText(report.fingerprint)).toBeVisible()
  await page.setViewportSize({width:1024,height:800})
  report.review.findings[0].path = 'LongDirectory'.repeat(30) + '/Repository.cs'
  report.questions[0].prompt = 'Identifier'.repeat(40)
  await page.reload()
  await expect(article.getByText(report.review.findings[0].path)).toBeVisible()
  expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true)
  await questions.click()
  await expect(article.getByText(report.questions[0].prompt)).toBeVisible()
  expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true)
  expect(errors).toEqual([])
})

for (const locale of ['en', 'ru'] as const) test('changed files ' + locale, async ({ page }, info) => {
  const { errors } = await setup(page, locale, 'Lead', 'Reviewed')
  await page.goto('/work?project=project&report=report')
  const file = page.getByRole('button', { name: 'src/worker.cs', exact: true })
  const note = page.getByText('Checks for duplicate message IDs before processing.', { exact: true })
  await expect(file).toBeVisible()
  if (info.project.name === 'phone') await file.tap()
  else await file.hover()
  await expect(note).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(note).toBeHidden()
  if (info.project.name !== 'phone') {
    await page.mouse.move(0,0)
    await page.keyboard.press('Tab')
    await file.focus()
    await expect(note).toBeVisible()
  }
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  expect(errors).toEqual([])
})
