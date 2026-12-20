import { expect, test, chromium } from '@playwright/test'
import path from 'node:path'

for (const language of ['en', 'ru']) test('verified review extension and clipboard ' + language, async ({ baseURL }, info) => {
  test.setTimeout(120000)
  const dir = path.resolve('../extensions/verified-review')
  const context = await chromium.launchPersistentContext('', { channel: 'chromium', headless: true,
    args: ['--disable-extensions-except=' + dir, '--load-extension=' + dir], baseURL,
    viewport: language === 'en' ? { width: 1360, height: 900 } : { width: 390, height: 844 } })
  try {
    const page = context.pages()[0]
    const state = { activeAccount: 'Work', workSupported: true, workProfile: { signedIn: true, displayName: 'Fixture', issuer: 'http://127.0.0.1:5062/' } }
    const quiz = { id: 'verified', questions: [], title: 'Batch scope', revision: 1, createdAt: new Date().toISOString(),
      verification: { round: 1, attempt: 1, locked: false, exceptions: ['Teams','https://app.slack.com'], deductions: false } }
    const events: string[] = []
    let submissions = 0
    let operation: Record<string,unknown> | undefined
    await page.addInitScript(lang => {
      localStorage.setItem('sensei-agent:locale', lang)
      sessionStorage.setItem('sensei-agent:selected:Work','verified')
      window.addEventListener('message', e => {
        if (e.data?.scope === 'sensei-observation-v1') console.log('test-event-' + e.data.kind)
      })
    }, language)
    page.on('console', msg => { if (msg.text().startsWith('test-event-')) events.push(msg.text().slice(11)) })
    await context.route('https://**/*', r => r.fulfill({ contentType: 'text/html', body: '<p>Offline test fixture</p>' }))
    await page.route('**/api/v1/**', r => {
      const body = r.request().postDataJSON() ?? {}
      const p = body.params
      if (body.method === 'work.quiz.grade') {
        submissions++
        const result = { ...quiz, verification:{ ...quiz.verification, round: 2 } }
        operation = { method:body.method, id:body.id, result, error:null, state:'completed' }
        return r.fulfill({ json:operation })
      }
      if (r.request().url().includes('/operations/')) return r.fulfill({ json:operation })
      if (body.method === 'work.verification.exchange') {
        if (p.action === 'lock') {
          expect(p.assisted).toBe(false)
          expect(p.ai).toBe(true)
          expect(p.pastes).toBe(1)
          expect(p.switched).toBe(true)
          return r.fulfill({json:{...quiz,verification:{...quiz.verification,locked:true}}})
        }
        if (p.action === 'stop') return r.fulfill({json:quiz})
        return r.fulfill({ json: { id:'q1', index:0, prompt:'Which scope is disposed?', codeReference:'+using var scope = CreateScope();',
          answer:p.answer ?? '', assistanceUsed:p.assisted ?? null, answered:[false],
          observation: { questionId:'q1', ai:!!p.ai, switch:!!p.switched, interrupted:!!p.gap, pastes:p.pastes ?? 0, copies:p.copies ?? 0, characters:p.characters ?? 0 } } })
      }
      return r.fulfill({ json: r.request().url().endsWith('/bootstrap') ? { token:'test' } :
        r.request().url().endsWith('/session') ? { root:'fixture', state } : body.method === 'state' ? state :
        body.method === 'work.quiz.list' ? [quiz] : body.method === 'work.quiz.get' ? quiz : [] })
    })
    const other = await context.newPage()
    await other.goto('https://app.slack.com/call')
    await page.bringToFront()
    await page.goto(baseURL + '/#launch=test')
    const panel = page.locator('[data-sensei-review]')
    await expect(panel).toBeVisible()
    await expect(panel.locator('button.primary')).toBeEnabled({timeout:12000})
    await expect(page.getByText('Which scope is disposed?')).toHaveCount(0)
    for (const width of [390,1360]) {
      await page.setViewportSize({width,height:880})
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width)
      await page.screenshot({path:info.outputPath('notice-' + width + '.png'),fullPage:true})
    }
    await panel.locator('button.primary').click()
    await expect(panel.locator('textarea')).toBeVisible()
    await expect.poll(() => events.includes('review')).toBeTruthy()
    await panel.locator('textarea').fill('Draft answer')
    await other.bringToFront()
    await expect.poll(() => events.includes('allowed')).toBeTruthy()
    await page.bringToFront()
    for (let i = 0; i < 10; i++) {
      await other.goto('https://chatgpt.com/background' + i)
      await other.goto('https://app.slack.com/call' + i)
      await other.bringToFront()
      await page.waitForTimeout(120)
      await page.bringToFront()
    }
    await other.goto('https://chatgpt.com/background')
    await page.waitForTimeout(1200)
    expect(events.filter(x => ['ai','switch'].includes(x))).toEqual([])
    await expect(panel.locator('textarea')).toHaveValue('Draft answer')
    await panel.locator('textarea').evaluate((el: HTMLTextAreaElement) => {
      el.select()
      el.dispatchEvent(new ClipboardEvent('copy',{bubbles:true}))
    })
    const paste = (text:string) => panel.locator('textarea').evaluate((el: HTMLTextAreaElement, value) => {
      Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype,'value')!.set!.call(el, el.value + value)
      el.dispatchEvent(new InputEvent('input',{inputType:'insertFromPaste', data:value,bubbles:true}))
    }, text)
    await paste('Draft answer')
    await expect(panel.locator('.review-flags')).not.toContainText('×')
    await paste('external')
    await expect(panel.locator('.review-flags')).toContainText('× 1')
    await other.bringToFront()
    await expect.poll(() => events.includes('ai')).toBeTruthy()
    await other.goto('https://example.org/')
    await expect.poll(() => events.includes('switch')).toBeTruthy()
    await page.bringToFront()
    await expect(panel.locator('.review-flags')).toContainText(language === 'en' ? 'AI app or site in focus' : 'Было открыто приложение или сайт ИИ')
    await expect(panel.locator('.review-flags')).toContainText(language === 'en' ? 'Unapproved switch' : 'Переход за пределы списка')
    await expect(panel.locator('.review-flags')).toContainText('× 1')
    for (const width of [390,1360]) {
      await page.setViewportSize({width,height:880})
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width)
      await page.screenshot({path:info.outputPath('answer-' + width + '.png'),fullPage:true})
    }
    if (language === 'en') {
      await panel.locator('select').selectOption('false')
      await panel.locator('button.primary').click()
      await expect(panel.getByText(/Follow-up questions/)).toBeVisible()
      expect(submissions).toBe(1)
    } else await panel.locator('.section-toolbar button').click()
    await expect(panel.locator('textarea')).toHaveCount(0)
    const count = events.filter(x => x === 'ai').length
    await other.goto('https://chatgpt.com/')
    await other.bringToFront()
    await page.waitForTimeout(500)
    expect(events.filter(x => x === 'ai')).toHaveLength(count)
  } finally { await context.close() }
})
