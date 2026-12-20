import { expect, test, type Page } from '@playwright/test'
import type { ScenarioRun } from '../src/practice/scenarios'

async function practice(page: Page, locale: string) {
  const options = { code: false, empty: false, disabled: false, historyDown: false, cardsDown: false, rejectSave: false, loseSubmit: false, owner: 'student', tests: 0, starts: 0, accepted: 0 }
  const cards = ['message-ack','di-scope','http-retry'].map((key, i) => ({
    key, title: ['RabbitMQ','Dependency injection','HTTP retry'][i], description: 'Fixture',
    requiresCompiler: key==='di-scope', layout: i ? 'lab' : 'lesson', article: [], sources: []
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
        run.current.state.answer = run.current.kind === 'procedure'
          ? { choice:null, edges:null, ackAfterWrite:false, deduplicate:false, ...cmd.answer } : cmd.answer
      }
      if (cmd.action === 'submit') {
        options.accepted++
        if (run.current.id === 'incident') {
          run.incident = { diagnosisCorrect: true, beforeWrite: ['effect_missing'], afterWrite: ['effect_committed'] }
          Object.assign(run.current.state, { submitted: true, correct: false, feedback: 'Acknowledge after commit.' })
        } else Object.assign(run.current.state, { submitted: true, correct: true, feedback: 'The same operation key prevents a duplicate.' })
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

test('procedure can finish after the server materializes omitted fields', async ({page}) => {
  const {run,commands,status,checkWidth}=await practice(page,'en')
  Object.assign(run,{scenarioKey:'procedure-example',step:0,stepCount:1})
  Object.assign(run.current,{kind:'procedure',id:'sequence',options:[
    {id:'a0',text:'Send confirmation'},{id:'a1',text:'Store order'},{id:'a2',text:'Log result'}]})
  await page.goto('/practice/runs/my-run')
  await page.getByRole('button',{name:'Move up: Store order'}).click()
  await expect.poll(()=>commands.map(x=>x.action)).toEqual(['save'])
  await expect(status).toContainText('Saved to server')
  await checkWidth()
  await page.getByRole('button',{name:'Submit new case'}).click()
  await page.getByRole('button',{name:'Finish practice'}).click()
  await expect(page.locator('.scenario-completion')).toBeVisible()
  expect(commands.map(x=>x.action)).toEqual(['save','submit','next'])
})

test('C# transfer preview keeps the editor live, shows diagnostics and never grades', async ({page}) => {
  const { run, options, commands } = await practice(page, 'en')
  options.code = true
  run.scenarioKey = 'di-scope'
  Object.assign(run.current, { id: 'transfer-isolated-stages', kind: 'code', options: [] })
  run.current.state.answer = { source: 'class Demo {' }
  await page.route('**/code-preview', route => route.fulfill({ json: { id: 'trial', state: 'Queued' } }))
  await page.route('**/code-tests/trial', route => route.fulfill({ json: {
    id: 'trial', state: 'Completed', testVersion: 'di-preview-v1', passed: false,
    output: 'compile_error\nSolution.cs(1,13): error CS1513: } expected'
  } }))
  await page.goto('/practice/runs/my-run')
  await page.locator('.scenario-test-actions button').first().click()
  await expect(page.locator('.scenario-test-result')).toContainText('CS1513')
  await expect(page.locator('.scenario-test-result')).toContainText('not graded')
  expect(options.tests).toBe(0)
  expect(commands).toHaveLength(0)
  await page.locator('.cm-content').press('End')
  await page.keyboard.type('}')
  await expect(page.locator('.scenario-test-result')).toHaveCount(0)
  await page.getByRole('button', { name: 'Submit for grading' }).click()
  await expect.poll(() => options.tests).toBe(1)
})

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

for (const refund of [true, false]) test('incident repair: ' + (refund ? 'refund' : 'credit'), async ({ page }) => {
  const { run, commands } = await practice(page, 'en')
  run.scenarioKey = 'message-ack'
  run.current.kind = 'graph'
  run.current.id = 'incident'
  run.current.prompt = refund ? 'Refund 92: dropped ACK' : 'Credit 71: missing credit'
  run.current.options = [{ id: 'early', text: 'Early ACK' }, { id: 'duplicate', text: 'Repeated credit' }]
  const edges = ['broker:consumer:deliver','consumer:database:write','consumer:broker:ack']
  run.current.state.answer = { edges, ackAfterWrite: refund, deduplicate: !refund }
  await page.goto('/practice/runs/my-run')
  const check = page.getByRole('button', { name: 'Test solution' })
  await check.click()
  await expect(page.locator('[data-signal], input[type=checkbox]')).toHaveCount(0)
  await expect(page.locator('.flow-outcome[data-result=safe]')).toHaveCount(1)
  await expect(page.getByText(refund ? 'Credits: 2' : 'Credits: 0')).toBeVisible()
  expect(commands).toHaveLength(0)
  await page.getByText(refund ? 'Repeated credit' : 'Early ACK').click()
  const fix = page.locator('input[name=strategy]').last()
  await fix.press('Space')
  await expect(page.getByText('Not tested')).toHaveCount(2)
  await check.click()
  await expect(page.getByText('Credits: 1')).toHaveCount(2)
  await expect.poll(() => run.current.state.answer).toMatchObject({ edges, ackAfterWrite: true, deduplicate: true })
  await page.reload()
  await expect(fix).toBeChecked()
  expect(commands.every(c => c.action === 'save')).toBe(true)
  await page.getByRole('button', { name: 'Submit for grading' }).click()
  await expect(page.getByRole('button', { name: 'Finish practice' })).toBeVisible()
  expect(commands.filter(c => c.action === 'submit')).toHaveLength(1)
})

test('incident requires diagnosis and explains a failed window even if the other succeeds', async ({page}) => {
  const { run, commands } = await practice(page, 'en')
  run.scenarioKey = 'message-ack'
  run.current.kind = 'graph'
  run.current.id = 'incident'
  run.current.options = [{ id: 'early', text: 'Acknowledged too soon' }, { id: 'duplicate', text: 'Processed twice' }]
  run.current.state.answer = { edges: ['broker:consumer:deliver','consumer:database:write','consumer:broker:ack'], deduplicate: true }
  await page.goto('/practice/runs/my-run')
  const submit = page.getByRole('button', { name: 'Submit for grading' })
  const testFlow = page.getByRole('button', { name: 'Test solution' })
  await testFlow.press('Enter')
  await expect(page.getByText('Write lost: the broker already received ack')).toBeVisible()
  await expect(page.locator('.flow-outcome[data-result=safe]')).toHaveCount(1)
  await expect(page.locator('.practice-incident')).toHaveCount(0)
  expect(commands).toHaveLength(0)
  const ack = page.getByRole('checkbox').first()
  await ack.press('Space')
  await expect(page.getByText('Not tested')).toHaveCount(2)
  await testFlow.click()
  await expect(page.locator('.flow-outcome[data-result=safe]')).toHaveCount(2)
  await ack.press('Space')
  await expect(page.getByText('Not tested')).toHaveCount(2)
  await expect(submit).toBeDisabled()
  await page.getByText('Acknowledged too soon').click()
  await expect(submit).toBeEnabled()
  await expect.poll(() => run.current.state.answer.choice).toBe('early')
  expect(commands.every(c => c.action === 'save')).toBe(true)
  await page.reload()
  await expect(page.getByRole('radio').first()).toBeChecked()
  await expect(ack).not.toBeChecked()
  await submit.click()
  await expect(page.getByRole('button', {name: 'Finish practice'})).toBeVisible()
  await expect(testFlow).toHaveCount(0)
  expect(commands.filter(c => c.action === 'submit')).toHaveLength(1)
  run.summary = { estimate: 0, evidenceCount: 1 }
  await page.getByRole('button', {name: 'Finish practice'}).click()
  await expect(page.locator('.practice-incident')).toContainText('Correct diagnosis')
  await expect(page.locator('.practice-incident')).toContainText('Database effect missing')
  await expect(page.locator('.practice-incident')).toContainText('Database transaction committed')
  await expect(page.locator('.practice-score')).toContainText('0%')
})

test('practice catalogue combines topic and text, resets without losing reading origin', async ({page}) => {
  await practice(page, 'en')
  await page.goto('/practice?returnTo=%2Flearn%2Fmaterials')
  const search = page.getByRole('searchbox')
  await search.fill('  rAbBit  ')
  await expect(page.locator('.scenario-card')).toHaveCount(1)
  await expect(page.locator('.scenario-card')).toHaveAttribute('href', /^\/practice\/scenarios\/message-ack\?returnTo=%2Flearn%2Fmaterials&q=.*fromExercise=message-ack$/)
  await page.getByRole('combobox', { name:'All courses' }).click()
  await page.getByRole('option', {name:'.NET', exact:true}).click()
  await expect(page.getByText('No exercises match these filters')).toBeVisible()
  await page.getByRole('button', {name:'Clear filters'}).click()
  await expect(page.locator('.scenario-card')).toHaveCount(3)
  await expect(page).toHaveURL(/practice\?returnTo=%2Flearn%2Fmaterials$/)
})

test('Sandbox builds and runs a local packet path without touching graded practice', async ({page}) => {
  await practice(page, 'en')
  await page.emulateMedia({ reducedMotion: 'reduce' })
  const writes: string[]=[]
  page.on('request',req=>{if(req.url().includes('/api/v1/')&&!['GET','HEAD','OPTIONS'].includes(req.method())) writes.push(req.url())})
  await page.goto('/practice?q=retry')
  await page.getByRole('link',{name:'Sandbox'}).click()
  await expect(page.getByRole('heading',{name:'Sandbox'})).toBeVisible()
  await expect(page.locator('.board .react-flow__node')).toHaveCount(0)
  await expect(page.getByRole('button',{name:'Send packet'})).toBeDisabled()
  if(!await page.locator('.sd-library').isVisible()) await page.getByRole('button',{name:'Components',exact:true}).click()
  await page.getByRole('button',{name:'Producer', exact:true}).click()
  if(!await page.locator('.sd-library').isVisible()) await page.getByRole('button',{name:'Components',exact:true}).click()
  await page.getByRole('button',{name:'Ledger', exact:true}).click()
  await page.locator('.react-flow__node').first().click()
  await page.getByRole('combobox',{name:'Producer 1 · Publish'}).selectOption({label:'Ledger 2'})
  await page.getByTitle('Close properties').click()
  const producer = page.getByRole('button',{name:'Move: Producer 1'})
  await producer.press('Enter')
  const original = await producer.evaluate(node=>node.getBoundingClientRect().left)
  await producer.press('ArrowRight')
  expect(await producer.evaluate(node=>node.getBoundingClientRect().left)).toBeGreaterThan(original)
  await page.getByRole('button',{name:'Send packet'}).click()
  await expect(page.locator('.trace')).toContainText('Packet recorded.')
  await expect(page.locator('.trace')).toContainText('Delivered: 1 / 1')
  await expect(page.locator('.board .traffic')).toHaveAttribute('data-type','credit')
  if(await page.getByTitle('Close properties').isVisible()) await page.getByTitle('Close properties').click()
  await page.locator('.react-flow__node').last().click()
  await page.getByRole('button',{name:'Delete Ledger 2'}).click()
  await expect(page.locator('[data-wire]')).toHaveCount(0)
  await page.getByRole('button',{name:'Send packet'}).click()
  await expect(page.locator('.trace')).toContainText('Output not connected: packet stopped.')
  await page.getByRole('button',{name:'Clear board'}).click()
  await expect(page.locator('.board .react-flow__node')).toHaveCount(0)
  await page.getByRole('link',{name:'Back to Practice'}).click()
  await expect(page).toHaveURL(/\/practice\?q=retry$/)
  expect(writes).toEqual([])
})

for(const ru of [false,true])test('Sandbox replays load and recovers the edited design '+(ru?'RU':'EN'),async({page},info)=>{
  const fixture=await practice(page,ru?'ru':'en')
  const t=(en:string,local:string)=>ru?local:en
  const byButton=(name:string)=>page.getByRole('button',{name,exact:true})
  await page.emulateMedia({reducedMotion:'reduce'})
  await page.goto('/practice/sandbox')
  await byButton(t('Cached web API','Веб-API с кешем')).click()
  await expect(page.locator('[data-wire]')).toHaveCount(6)
  await byButton(t('Load test','Нагрузка')).click()
  const run=byButton(t('Run test','Запустить тест'))
  await run.click()
  await expect(page.locator('.sd-results')).toContainText('479 / 500')
  await page.locator('.sd-results .sd-danger').click()
  await expect(page.locator('.sd-log')).toContainText(t('Rate limit exceeded','Превышен лимит запросов'))
  const db=page.locator('[data-id="sql-6"].react-flow__node')
  await expect.poll(()=>db.evaluate(node=>node.getBoundingClientRect().bottom<=document.querySelector('.sd-zoom')!.getBoundingClientRect().top)).toBe(true)
  await page.screenshot({path:info.outputPath('load.png')})
  await db.click()
  await page.getByLabel(t('Replicas','Реплики'),{exact:true}).fill('2')
  await expect(page.locator('.trace')).toHaveCount(0)
  await page.getByTitle(t('Close properties','Закрыть свойства')).click()
  await run.click()
  await expect(page.locator('.sd-results')).toContainText('500 / 500')
  await expect(page.locator('.sd-results')).toContainText('479 / 500')
  await page.reload()
  await expect(db).toContainText('2 × 30')
  await page.locator('.sd-actions button').last().click()
  const download=page.waitForEvent('download')
  await byButton(t('Export board','Экспортировать схему')).click()
  const file=await (await download).path()
  await page.getByTitle(t('Clear board','Очистить доску')).click()
  await expect(db).toHaveCount(0)
  await page.getByTitle(t('Undo','Отменить')).click()
  await expect(db).toHaveCount(1)
  await page.getByTitle(t('Redo','Повторить')).click()
  const input=page.locator('.sensei-sandbox input[type=file]')
  await input.setInputFiles(file)
  await expect(db).toContainText('2 × 30')
  await input.setInputFiles({name:'invalid.json',mimeType:'application/json',buffer:Buffer.from('{}')})
  await expect(page.locator('.sd-warning')).toBeVisible()
  await expect(db).toHaveCount(1)
  await fixture.checkWidth()
  fixture.options.owner='another-student'
  await page.reload()
  await expect(page.locator('.sd-empty')).toBeVisible()
})

test('Sandbox connects ports, drags and copies a wired selection',async({page},info)=>{
  test.skip(info.project.name!=='desktop','Pointer and keyboard workflow')
  await practice(page,'en')
  await page.goto('/practice/sandbox')
  await page.getByRole('button',{name:'Web client',exact:true}).click()
  const handle=page.locator('.react-flow__handle.source').first()
  const start=await handle.boundingBox()
  await page.mouse.move(start!.x+7,start!.y+7)
  await page.mouse.down()
  await page.mouse.move(start!.x+280,start!.y+35,{steps:10})
  await page.mouse.up()
  await expect(page.locator('.sd-origin')).toContainText('Web client 1')
  await page.getByRole('button',{name:'Service',exact:true}).click()
  await expect(page.locator('[data-wire]')).toHaveCount(1)
  const service=page.locator('[data-id="service-2"].react-flow__node')
  const p=await service.boundingBox()
  await page.mouse.move(p!.x+45,p!.y+30)
  await page.mouse.down()
  await page.mouse.move(p!.x+45,p!.y+160,{steps:10})
  await page.mouse.up()
  await page.keyboard.press('Escape')
  await page.reload()
  await expect(service).toBeVisible()
  const saved=await page.evaluate(()=>JSON.parse(localStorage.getItem('sensei:sandbox:v1:student')!))
  expect(saved.blocks[1].y-saved.blocks[0].y).toBeGreaterThan(100)
  await page.locator('.react-flow__edge').first().focus()
  await page.keyboard.press('Enter')
  await page.getByLabel('Accept packets').selectOption('read')
  await page.getByLabel('Retries on link failure').fill('2')
  await page.getByTitle('Close properties').click()
  await page.getByRole('button',{name:'Send packet'}).click()
  await expect(page.locator('.trace')).toContainText('No connection accepts this packet type.')
  await page.getByLabel('Packet type').selectOption('read')
  await page.getByRole('button',{name:'Send packet'}).click()
  await expect(page.locator('.trace')).toContainText('Delivered: 1 / 1')
  await page.keyboard.press('Control+a')
  await page.keyboard.press('Control+c')
  await page.keyboard.press('Control+v')
  await expect(page.locator('.react-flow__node')).toHaveCount(4)
  await expect(page.locator('[data-wire]')).toHaveCount(2)
  await page.keyboard.press('Delete')
  await expect(page.locator('[data-wire]')).toHaveCount(1)
  await page.keyboard.press('Control+z')
  await expect(page.locator('[data-wire]')).toHaveCount(2)
})

for (const locale of ['ru','en'] as const) test('Sandbox keeps named copies per learner '+locale,async({page},info)=>{
  const fixture=await practice(page,locale)
  const ru=locale==='ru'
  const designs=page.locator('.sd-actions button').last()
  await page.goto('/practice/sandbox')
  await page.getByRole('button',{name:ru?'Веб-API с кешем':'Cached web API',exact:true}).click()
  await expect(page.locator('[data-wire]')).toHaveCount(6)
  await designs.click()
  await page.getByLabel(ru?'Название схемы':'Design name').fill('API v1')
  await page.getByRole('button',{name:ru?'Сохранить копию':'Save a copy'}).click()
  await page.getByRole('button',{name:ru?'Дублировать':'Duplicate',exact:true}).click()
  await expect(page.locator('.sd-design')).toHaveCount(2)
  await fixture.checkWidth()
  await page.screenshot({path:info.outputPath('copies.png')})
  await designs.click()
  await page.getByTitle(ru?'Очистить доску':'Clear board').click()
  await expect(page.locator('[data-wire]')).toHaveCount(0)
  await page.reload()
  await designs.click()
  await page.getByRole('button',{name:'API v1 (2)',exact:true}).click()
  await expect(page.locator('[data-wire]')).toHaveCount(6)
  fixture.options.owner='another-student'
  await page.reload()
  await designs.click()
  await expect(page.locator('.sd-menu')).toBeVisible()
  await expect(page.locator('.sd-design')).toHaveCount(0)
})

for (const locale of ['en','ru']) test('Practice catalogue keeps results visible with 20 drafts '+locale,async({page},info)=>{
  const fixture=await practice(page,locale)
  const ru=locale==='ru'
  const drafts=Array.from({length:20},(_,i)=>({id:'draft-'+i,scenarioKey:'message-ack',version:7,step:1,correct:null,completedAt:null}))
  const result={id:'result',scenarioKey:'http-retry',completedAt:'2026-12-01T10:00:00Z',correct:false,assisted:true}
  await page.route('**/practice/runs',route=>route.fulfill({json:[...drafts,result]}))
  await page.route('**/practice/runs/draft-0',route=>{
    expect(route.request().method()).toBe('DELETE')
    expect(route.request().headers()['if-match']).toBe('"djE6Nw"')
    drafts.shift()
    return route.fulfill({status:204})
  })
  await page.goto('/practice?status=failed')
  await expect(page.locator('.scenario-card')).toHaveCount(1)
  await expect(page.locator('.scenario-card')).toContainText('HTTP retry')
  await expect(page.locator('.scenario-history a')).toHaveCount(1)
  const list=page.locator('.scenario-resume:not(.scenario-history)')
  await expect(list.locator('a')).toHaveCount(3)
  await list.getByRole('button',{name:ru?'Показать ещё':'Show more'}).click()
  await expect(list.locator('a')).toHaveCount(13)
  const discard=list.getByRole('button',{name:ru?'Удалить':'Discard'}).first()
  page.once('dialog',dialog=>dialog.dismiss())
  await discard.click()
  expect(drafts).toHaveLength(20)
  page.once('dialog',dialog=>dialog.accept())
  await discard.click()
  await expect(list.locator('h2')).toContainText('19')
  await page.locator('a[href="#practice-results"]').click()
  await expect(page.locator('#practice-results')).toBeInViewport()
  await fixture.checkWidth()
  await page.screenshot({path:info.outputPath('history.png')})
})
