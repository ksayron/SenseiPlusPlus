import { expect, test, type Page } from '@playwright/test'
import type { ScenarioRun } from '../src/practice/scenarios'

async function practice(page: Page, locale: string) {
  const options = { code: false, empty: false, disabled: false, historyDown: false, cardsDown: false, rejectSave: false, loseSubmit: false, owner: 'student', tests: 0, starts: 0, accepted: 0 }
  const cards = ['message-ack','di-scope','http-retry'].map((key, i) => ({
    key, title: ['RabbitMQ','Dependency injection','HTTP retry'][i], description: 'Fixture',
    layout: i ? 'lab' : 'lesson', article: [], sources: []
  }))
  const run: ScenarioRun = {
    id: 'my-run', scenarioKey: 'http-retry', title: 'HTTP retry', schemaVersion: 2, definitionHash: 'http-abc',
    layout: 'lab', version: 1, step: 3, stepCount: 4, completed: false, locale,
    current: {
      kind: 'choice', id: 'transfer', phase: 'transfer', title: 'Retry policy', prompt: 'What happens next?',
      options: [{ id: 'safe', text: 'Retry safely' }, { id: 'unsafe', text: 'Issue another payment' }],
      state: { answer: { choice: null }, help: 0, submitted: false, correct: null, feedback: null, trace: null, experiments: 0 }
    }
  }
  const commands: { action: string; body: string; version: string; owner: string }[] = []
  const receipts = new Map<string, string>()
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
  await page.route('**/api/v1/**', async route => {
    const req = route.request()
    const path = new URL(req.url()).pathname
    const json = (value: unknown, status = 200) => route.fulfill({ json: value, status })
    const account = { id: options.owner, displayName: 'Reader', email: 'reader@example.test', uiLocale: locale, accountType: 'Personal' }
    if (path.endsWith('/auth/me')) return json(account)
    if (path.endsWith('/auth/csrf')) return json({ token: 'fixture' })
    if (path.endsWith('/profile')) return json({ account, topics: [], recentChanges: [], statistics: {} })
    if (options.disabled && path.includes('/practice/')) return json({}, 404)
    if (path.endsWith('/scenarios')) return options.cardsDown ? json({}, 503) : json(options.empty ? [] : cards.map(c => ({...c, codeAvailable: options.code})))
    if (path.includes('/scenarios/')) return json(cards.find(card => path.endsWith('/' + card.key)))
    if (path.endsWith('/runs') && req.method() === 'POST') { options.starts++; return json(run) }
    if (path.endsWith('/runs')) return options.historyDown ? json({}, 503) : json(options.empty ? [] : [{
      id: run.id, scenarioKey: run.scenarioKey, createdAt: '2026-12-01T09:00:00Z', completedAt: run.completed ? '2026-12-01T10:00:00Z' : null
    }])
    if (path.endsWith('/runs/my-run')) return json(run)
    if (path.endsWith('/code-tests/first-job')) return json({ id: 'first-job', passed: true, state: 'Completed', output: 'previous source' })
    if (path.endsWith('/code-tests')) { options.tests++; return json({ code: 'runner_unavailable' }, 503) }
    if (path.endsWith('/commands')) {
      const cmd = req.postDataJSON()
      commands.push({ action: cmd.action, body: req.postData()!, version: req.headers()['if-match'], owner: req.headers()['x-expected-owner'] })
      if (receipts.has(cmd.operationId)) return json(JSON.parse(receipts.get(cmd.operationId)!))
      if (cmd.action === 'save') {
        if (options.rejectSave) return json({}, 503)
        run.current.state.answer = cmd.answer
      }
      if (cmd.action === 'submit') {
        options.accepted++
        Object.assign(run.current.state, { submitted: true, correct: true, feedback: 'The same operation key prevents a duplicate.' })
      }
      if (cmd.action === 'next') run.completed = true
      run.version++
      receipts.set(cmd.operationId, JSON.stringify(run))
      if (cmd.action === 'submit' && options.loseSubmit) { options.loseSubmit = false; return json({}, 503) }
      return json(run)
    }
    return json({ items: [], nextCursor: null })
  })
  const status = page.locator('.scenario-workspace-header [role=status]')
  const retry = page.locator('.practice-notice button').first()
  const answer = page.locator('.scenario-choices label').first()
  const checkWidth = async () => expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  return { run, options, commands, status, retry, answer, checkWidth }
}

for (const locale of ['en','ru']) {
  const ru = locale === 'ru'
  test('practice keeps edits across immediate Back, refresh and a lost submit response: ' + locale, async ({page}, info) => {
    const { options, commands, answer, status, retry, checkWidth } = await practice(page, locale)
    const submit = page.locator('.scenario-actions > button')
    await page.goto('/practice/scenarios/http-retry?returnTo=%2Flearn%2Fmaterials%2Farticle%3Flanguage%3Dall')
    await page.locator('.scenario-start button').press('Enter')
    await expect(page.locator('.practice-back a').last()).toHaveAttribute('href','/learn/materials/article?language=all')
    await answer.click()
    await page.locator('.scenario-workspace-header a').first().click()
    await page.locator('.scenario-resume a').first().click()
    await expect(answer.locator('input')).toBeChecked()
    await page.locator('.scenario-choices label').last().click()
    await page.reload()
    await expect(page.locator('.scenario-choices input').last()).toBeChecked()
    await expect(status).toHaveText(ru ? 'Сохранено на сервере' : 'Saved to server')
    options.rejectSave = true
    await answer.click()
    await expect(retry).toBeVisible()
    await expect(status).toHaveText(ru ? 'Не сохранено на сервере' : 'Not saved to server')
    const failedSave = commands.at(-1)
    await page.reload()
    await expect(retry).toBeVisible()
    await expect(answer.locator('input')).toBeChecked()
    options.rejectSave = false
    await retry.press('Enter')
    await expect(status).toHaveText(ru ? 'Сохранено на сервере' : 'Saved to server')
    expect(commands.at(-1)).toEqual(failedSave)
    options.loseSubmit = true
    await submit.click()
    await expect(retry).toBeVisible()
    await checkWidth()
    await page.screenshot({ path: info.outputPath('retry.png'), fullPage: true })
    const firstSubmit = commands.at(-1)
    await retry.click()
    await expect(page.locator('.scenario-feedback')).toContainText('same operation key')
    expect(commands.at(-1)).toEqual(firstSubmit)
    expect(options.accepted).toBe(1)
    expect(commands.every(c => c.owner === 'student')).toBe(true)
    await submit.click()
    await expect(page.locator('.scenario-completion')).toContainText('same operation key')
    await page.goto('/practice')
    await page.locator('.scenario-history a').click()
    await expect(page.locator('.scenario-completion')).toContainText('same operation key')
    await checkWidth()
  })

  test('runner-disabled lab keeps code drafts; non-code scenarios remain available: ' + locale, async ({page}, info) => {
    const {options, run, checkWidth, status, retry} = await practice(page, locale)
    const start = page.locator('.scenario-start button')
    await page.goto('/practice')
    await expect(page.locator('.scenario-card-action')).toHaveCount(2)
    await page.locator('a[href*="/scenarios/di-scope"]').click()
    await expect(page.locator('.practice-notice')).toContainText('C#')
    await expect(start).toHaveCount(0)
    expect(options.starts).toBe(0)
    for (const key of ['message-ack','http-retry']) {
      await page.goto('/practice/scenarios/' + key)
      await expect(start).toBeEnabled()
    }
    run.scenarioKey = 'di-scope'
    run.current.kind = 'code'
    run.current.phase = 'learning'
    run.current.id = 'repair'
    run.current.state.answer = { source: 'class Runner {}', jobId: 'first-job' }
    await page.goto('/practice/runs/my-run')
    const compile = page.locator('.scenario-test-actions button').first()
    await expect(compile).toBeDisabled()
    await expect(page.locator('.scenario-test-result')).toContainText('previous source')
    const editor = page.locator('.cm-content')
    await editor.click()
    await page.keyboard.press('Control+End')
    await page.keyboard.type(' // first')
    await page.reload()
    await expect(editor).toContainText('// first')
    await editor.click()
    await page.keyboard.press('Control+End')
    await page.keyboard.type(' second')
    await page.goBack()
    await page.goForward()
    await expect(editor).toContainText('// first second')
    await expect(status).toHaveText(ru ? 'Сохранено на сервере' : 'Saved to server')
    expect(run.current.state.answer.jobId).toBeNull()
    await expect(page.locator('.scenario-test-result')).toHaveCount(0)
    options.code = true
    await retry.click()
    await expect(compile).toBeEnabled()
    await compile.click()
    await expect(page.locator('.practice-notice')).toContainText('C#')
    await expect(compile).toBeDisabled()
    await expect(editor).toContainText('// first second')
    await expect(status).toHaveText(ru ? 'Сохранено на сервере' : 'Saved to server')
    expect(options.tests).toBe(1)
    await checkWidth()
    await page.screenshot({ path: info.outputPath('runner.png'), fullPage: true })
  })

  test('practice isolates catalogue and history errors and offers a genuine empty state: ' + locale, async ({page}) => {
    const {options,retry,checkWidth} = await practice(page,locale)
    options.historyDown = true
    await page.goto('/practice')
    await expect(page.locator('.scenario-card')).toHaveCount(3)
    options.historyDown = false
    await retry.click()
    await expect(page.locator('.scenario-resume a')).toHaveCount(1)
    options.cardsDown = true
    await page.reload()
    await expect(page.locator('.scenario-resume a')).toHaveCount(1)
    options.cardsDown = false
    options.empty = true
    await retry.click()
    await expect(page.locator('.practice-notice a')).toHaveAttribute('href','/learn/materials')
    options.disabled = true
    await page.reload()
    await expect(page.locator('.scenario-home > p[role=status]')).toContainText(ru ? 'практика не включена' : 'not enabled')
    await checkWidth()
  })

  test('newer answers and a different owner never get an automatic stale draft: ' + locale, async ({page}) => {
    const { options, run, answer, commands } = await practice(page, locale)
    await page.goto('/practice/runs/my-run')
    await answer.click()
    run.version++
    run.current.state.answer = { choice: 'unsafe' }
    await page.reload()
    await expect(page.locator('.practice-notice .practice-back button')).toHaveCount(2)
    await expect(answer.locator('input')).toBeChecked()
    expect(commands).toHaveLength(0)
    await page.locator('.practice-notice .practice-back button').last().click()
    await expect(page.locator('.scenario-choices input').last()).toBeChecked()
    await answer.click()
    options.owner = 'other'
    await page.reload()
    await expect(page.locator('.scenario-choices input').last()).toBeChecked()
    expect(commands).toHaveLength(0)
  })
}
