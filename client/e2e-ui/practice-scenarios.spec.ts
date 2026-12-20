import { expect, test } from '@playwright/test'
import type { ScenarioRun } from '../src/practice/scenarios'

for (const locale of ['en', 'ru'] as const) for (const dark of [false, true]) {
  test(`practice graph and editor ${locale} ${dark ? 'dark' : 'light'}`, async ({ page }, info) => {
    const ru = locale === 'ru'
    await page.addInitScript(({ locale, dark }) => { localStorage.setItem('sensei:locale:v1', locale); localStorage.setItem('sensei:appearance:v1', dark ? 'coastal-night' : 'coastal') }, { locale, dark })
    let run: ScenarioRun = { id: 'd73f0a77-3c48-42b7-95eb-a23c0752ac03', scenarioKey: 'message-ack', schemaVersion: 2, definitionHash: 'abc', title: ru ? 'Подтверждение и повторная доставка' : 'Acknowledgements and redelivery', locale, layout: 'lesson', step: 1, stepCount: 4, version: 1, completed: false, current: {
      id: 'model', kind: 'graph', phase: 'learning', title: ru ? 'Соберите обработку' : 'Build the processing flow', prompt: ru ? 'Настройте доставку, запись и ack. До запуска выберите исход. Проверьте остановку до записи и после записи до ack.' : 'Configure delivery, write and ack. Predict the outcome before running. Test a stop before the write and after the write but before ack.', options: [], state: { answer: { choice: null, edges: [], ackAfterWrite: false, deduplicate: false, source: null, jobId: null }, help: 0, submitted: false, correct: null, feedback: null, trace: null, experiments: 0 },
    } }
    await page.route('**/health', route => route.fulfill({ json: { status: 'Healthy' } }))
    await page.route('**/api/v1/**', async route => {
      const path = new URL(route.request().url()).pathname
      if (path === '/api/v1/auth/me') return route.fulfill({ json: { id: 'practice-owner', displayName: 'Developer', email: 'practice@example.test', uiLocale: locale, accountType: 'Personal' } })
      if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'csrf-test' } })
      if (path === '/api/v1/profile') return route.fulfill({ json: { account: { id: 'practice-owner', displayName: 'Developer', email: 'practice@example.test', createdAt: '2026-12-01T10:00:00Z' }, focus: { specialization: '', stack: '' }, topics: [], recentChanges: [], statistics: { assessedTopics: 0, totalTopics: 0, codeChecks: 0 }, updatedAt: '2026-12-06T00:00:00Z' } })
      if (path.endsWith('/commands')) {
        const command = route.request().postDataJSON()
        if (command.action === 'save') run.current.state.answer = command.answer
        if (command.action === 'experiment') { run.current.state.trace = ['delivered', 'consumer_stopped', 'redelivered', 'effect_committed', 'acknowledged']; run.current.state.feedback = 'prediction_matched'; run.current.state.experiments++; run.current.state.experimentMask = 1 }
        run.version++
        return route.fulfill({ json: run })
      }
      if (path.startsWith('/api/v1/practice/runs/')) return route.fulfill({ json: run })
      return route.fulfill({ json: { items: [], nextCursor: null } })
    })
    await page.goto('/practice/runs/' + run.id)
    await expect(page.getByRole('heading', { name: run.current.title })).toBeVisible()
    const deliver = page.locator('[data-signal="deliver"]')
    await deliver.focus()
    await deliver.press('Enter')
    await expect(page.getByRole('listbox')).toBeVisible()
    const firstRoute = page.getByRole('option', {name:ru?'Брокер → Потребитель':'Broker → Consumer',exact:true})
    await expect(firstRoute).toBeVisible()
    await page.keyboard.press('Home')
    await expect(firstRoute).toBeFocused()
    await page.keyboard.press('Enter')
    await expect(deliver).toContainText(ru ? 'Брокер → Потребитель' : 'Broker → Consumer')
    for (const [signal, label] of [['write', ru ? 'Потребитель → База данных' : 'Consumer → Database'], ['ack', ru ? 'Потребитель → Брокер' : 'Consumer → Broker']]) {
      await page.locator('[data-signal="' + signal + '"]').click()
      await page.getByRole('option', { name: label, exact: true }).click()
    }
    await page.getByRole('checkbox', { name: ru ? 'Подтверждать после фиксации в БД' : 'Acknowledge after database commit', exact: false }).check()
    await page.getByRole('combobox', { name: ru ? 'Прогноз результата' : 'Predicted outcome', exact: true }).selectOption('safe')
    await page.getByRole('button', { name: ru ? 'Проверить решение' : 'Test solution' }).click()
    await expect(page.locator('.scenario-trace li')).toHaveCount(5)
    await expect(page.locator('.scenario-workspace-header [role=status]')).toContainText(ru ? 'Сохранено на сервере' : 'Saved to server')
    expect(await page.evaluate(() => Math.max(document.documentElement.scrollWidth,document.body.scrollWidth) <= innerWidth)).toBe(true)
    await page.screenshot({ path: info.outputPath('graph.png'), fullPage: true })
    await page.reload()
    await expect(deliver).toContainText(ru ? 'Брокер → Потребитель' : 'Broker → Consumer')
    expect(run.current.state.answer.edges).toEqual(['broker:consumer:deliver', 'consumer:database:write', 'consumer:broker:ack'])
    run = { ...run, scenarioKey: 'di-scope', title: ru ? 'Scoped-зависимость в singleton' : 'Scoped dependency in a singleton', layout: 'lab', current: { ...run.current, id: 'repair', kind: 'code', title: ru ? 'Исправьте обработчик' : 'Repair the processor', prompt: ru ? 'Сохраните IProcessor как singleton. Каждый Run должен получить новый WorkUnit в отдельном scope и освободить его до возврата.' : 'Keep IProcessor singleton. Each Run must resolve a new WorkUnit in a separate scope and dispose it before returning.', state: { ...run.current.state, answer: { source: 'using Microsoft.Extensions.DependencyInjection;\n\npublic sealed class Processor(WorkUnit unit) : IProcessor\n{\n    public void Run() => unit.Execute();\n}\n' }, trace: null, feedback: null } } }
    await page.reload()
    const editor = page.getByRole('textbox', { name: ru ? 'Редактор решения C#' : 'C# solution editor' })
    await expect(editor).toBeVisible()
    await editor.click(); await page.keyboard.press('Control+End'); await page.keyboard.type('// saved draft')
    await expect(page.locator('.scenario-workspace-header [role=status]')).toContainText(ru ? 'Сохранено на сервере' : 'Saved to server')
    await page.reload(); await expect(page.locator('.cm-content')).toContainText('// saved draft')
    expect(await page.evaluate(() => Math.max(document.documentElement.scrollWidth,document.body.scrollWidth) <= innerWidth)).toBe(true)
    const expectedWidth = page.viewportSize()!.width
    expect(await page.evaluate(() => Math.max(document.documentElement.scrollWidth, document.body.scrollWidth))).toBeLessThanOrEqual(expectedWidth)
    await page.screenshot({ path: info.outputPath('editor.png'), fullPage: true })
  })
}
