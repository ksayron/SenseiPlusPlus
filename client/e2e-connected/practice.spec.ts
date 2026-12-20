import { expect, test, type Page } from '@playwright/test'
import { readFileSync } from 'node:fs'

test('all three scenarios persist to the server and only transfer cases update practice', async ({ page }, info) => {
  await page.addInitScript(() => localStorage.setItem('sensei:locale:v1', 'en'))
  const csrf = await (await page.request.get('/api/v1/auth/csrf')).json()
  const registration = await page.request.post('/api/v1/auth/register', {
    headers: { 'X-CSRF-Token': csrf.token },
    data: { email: `practice-connected-${crypto.randomUUID()}@example.test`, password: 'Practice-Connected-Test1!', displayName: 'Practice acceptance', uiLocale: 'en', answerLanguage: 'en', timeZone: 'UTC' },
  })
  expect(registration.ok(), await registration.text()).toBe(true)
  const profile = async () => (await page.request.get('/api/v1/profile')).json()
  const estimate = async (key: string) => (await profile()).topics.find((x: { key: string }) => x.key === key)

  await page.goto('/practice/scenarios/message-ack')
  await expect(page.locator('.scenario-reading')).toContainText('Publisher confirms')
  await page.getByRole('button', { name: 'Start exercise', exact: true }).click()
  await page.getByText('No', { exact: true }).click()
  await page.getByRole('button', { name: 'Check answer', exact: true }).click()
  await page.getByRole('button', { name: 'Next step', exact: true }).click()
  await model(page)
  await page.getByRole('combobox', { name: 'Predicted outcome', exact: true }).selectOption('safe')
  await page.getByRole('button', { name: 'Test solution', exact: true }).click()
  await expect(page.locator('.scenario-trace')).toContainText('Consumer stopped')
  await page.getByRole('combobox', { name: 'Stop the consumer', exact: true }).selectOption('after-write')
  await page.getByRole('combobox', { name: 'Predicted outcome', exact: true }).selectOption('safe')
  await page.getByRole('button', { name: 'Test solution', exact: true }).click()
  await expect(page.locator('.scenario-trace')).toContainText('Duplicate ID ignored')
  await page.getByRole('button', { name: 'Check answer', exact: true }).click()
  await page.getByRole('button', { name: 'Next step', exact: true }).click()
  await page.getByText('The write may finish while ack never arrives', { exact: true }).click()
  await page.getByRole('button', { name: 'Check answer', exact: true }).click()
  await page.getByRole('button', { name: 'Next step', exact: true }).click()
  expect((await estimate('messaging-mechanisms-acknowledgements')).practiceEstimate).toBeNull()
  await expect(page.getByRole('heading',{name:'One refund, two credits'})).toBeVisible()
  await page.getByLabel('Action 1',{exact:true}).selectOption('atomic')
  await page.getByRole('button',{name:'Test solution',exact:true}).click()
  await expect(page.locator('.sensei-lab .stats')).toContainText('Checks passed')
  await page.screenshot({path:info.outputPath('refund.png'),fullPage:true})
  expect((await estimate('messaging-mechanisms-acknowledgements')).practiceEstimate).toBeNull()
  await page.getByRole('button', { name: 'Submit for grading', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Practice completed' })).toBeVisible()
  await page.locator('.my-attempt summary').click()
  await expect(page.locator('.my-attempt ol')).toContainText('Save ID and amount atomically')
  await page.reload()
  await expect(page.locator('.estimate-details')).toContainText('100%')
  const message = await estimate('messaging-mechanisms-acknowledgements')
  expect(message.practiceEstimate).toBe(1); expect(message.experienceEstimate).toBeNull()

  await page.goto('/practice/scenarios/di-scope')
  await page.getByRole('button', { name: 'Start exercise', exact: true }).click()
  await page.getByText('The dependency outlives its scope', { exact: true }).click()
  await page.getByRole('button', { name: 'Check answer', exact: true }).click()
  await page.getByRole('button', { name: 'Next step', exact: true }).click()
  const source = readFileSync('../backend/src/Modules/Learning/Sensei.Modules.Learning.Application/PracticeCatalogue.cs', 'utf8')
  const reference = source.match(/public const string ReferenceCode = """\r?\n([\s\S]*?)\r?\n\s*""";/)![1]
  await page.locator('.cm-content').fill(reference)
  await expect(page.locator('.scenario-workspace-header [role=status]')).toHaveText('Saved to server')
  await page.reload(); await expect(page.locator('.cm-content')).toContainText('IServiceScopeFactory')
  await page.getByRole('button', { name: 'Compile and run tests', exact: true }).click()
  await expect(page.getByText('Behavioral tests passed', { exact: true })).toBeVisible({ timeout: 60_000 })
  await page.getByRole('button', { name: 'Check answer', exact: true }).click()
  await page.getByRole('button', { name: 'Next step', exact: true }).click()
  expect((await estimate('csharp-30-aspnet-03-02-lifetimes')).practiceEstimate).toBeNull()
  const batchReference = source.match(/public const string StageReference = """\r?\n([\s\S]*?)\r?\n\s*""";/)![1]
  await page.locator('.cm-content').fill(batchReference)
  await page.getByRole('button', { name: 'Submit for grading', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Answer checked', exact: true })).toBeVisible({ timeout: 60_000 })
  await page.getByRole('button', { name: 'Finish practice', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Practice completed' })).toBeVisible()
  const di = await estimate('csharp-30-aspnet-03-02-lifetimes')
  expect(di.practiceEstimate).toBe(1); expect(di.experienceEstimate).toBeNull()

  await page.goto('/practice/scenarios/http-retry')
  await page.getByRole('button', { name: 'Start exercise', exact: true }).click()
  for (const choice of ['retry', 'status', 'unknown']) {
    await page.locator(`.scenario-choices label:has(input[value="${choice}"])`).click()
    await page.getByRole('button', { name: 'Check answer', exact: true }).click()
    await page.getByRole('button', { name: 'Next step', exact: true }).click()
  }
  const actions=['same','get','get','return','new']
  for(const [index,action] of actions.entries())await page.locator('.retry-policy select').nth(index).selectOption(action)
  await page.getByText('Test without grading').click()
  await expect(page.locator('.retry-policy')).toContainText('6 / 6')
  await page.getByRole('button', { name: 'Submit for grading', exact: true }).click()
  await page.getByRole('button', { name: 'Finish practice', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Practice completed' })).toBeVisible()
  await page.locator('.my-attempt summary').click()
  await expect(page.locator('.my-attempt select')).toHaveCount(actions.length)
  for(const [index,value] of actions.entries()) {
    const field=page.locator('.my-attempt select').nth(index)
    await expect(field).toHaveValue(value)
    await expect(field).toBeDisabled()
  }
  const http = await estimate('http-semantics-idempotency')
  expect(http.practiceEstimate).toBe(1); expect(http.experienceEstimate).toBeNull()
  await page.screenshot({ path: info.outputPath('completed.png'), fullPage: true })
})

async function model(page: Page) {
  for (const [signal, label] of [['deliver', 'Broker → Consumer'], ['write', 'Consumer → Database'], ['ack', 'Consumer → Broker']]) {
    await page.locator('[data-signal="' + signal + '"]').click()
    await page.getByRole('option', { name: label, exact: true }).click()
  }
  await page.getByRole('checkbox', { name: /Acknowledge after database commit/ }).check()
  await page.getByRole('checkbox', { name: /Store message ID and effect atomically/ }).check()
}

for(const locale of ['ru','en']) test('RabbitMQ builder uses the selected language '+locale,async({page},info)=>{
  const ru=locale==='ru'
  await page.addInitScript(lang=>localStorage.setItem('sensei:locale:v1',lang),locale)
  const csrf=await (await page.request.get('/api/v1/auth/csrf')).json()
  const res=await page.request.post('/api/v1/auth/register',{
    headers:{'X-CSRF-Token':csrf.token},
    data:{email:'builder-'+crypto.randomUUID()+'@example.test',password:'Practice-Connected-Test1!',displayName:'Practice builder',uiLocale:locale,answerLanguage:locale,timeZone:'UTC'}
  })
  expect(res.ok(),await res.text()).toBe(true)
  await page.goto('/practice/scenarios/message-ack/build')
  await expect(page.locator('.sensei-lab h1')).toContainText(ru?'надёжная доставка':'reliable delivery')
  await page.getByRole('button',{name:ru?'Добавить правило':'Add rule'}).click()
  await expect(page.getByLabel(ru?'Условие 1':'Condition 1')).toBeVisible()
  for (const width of [1366,390]) {
    await page.setViewportSize({width,height:844})
    await page.screenshot({path:info.outputPath('assembly-'+width+'.png')})
    expect(await page.locator('.practice-lab-full').evaluate(el=>el.scrollWidth<=el.clientWidth+1)).toBe(true)
  }
})
