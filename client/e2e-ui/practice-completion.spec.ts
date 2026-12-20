import { expect, test } from '@playwright/test'
import { readFileSync } from 'node:fs'
import type { ScenarioRun } from '../src/practice/scenarios'

const catalogue = readFileSync('../backend/src/Modules/Learning/Sensei.Modules.Learning.Application/PracticeCatalogue.cs', 'utf8')
const example = catalogue.match(/public const string StageReference = """\r?\n([\s\S]*?)\r?\n\s*""";/)![1]

function luminance(color: string) {
  const [r, g, b] = color.match(/\d+/g)!.map(component => {
    const x = Number(component) / 255
    return x <= .04045 ? x / 12.92 : ((x + .055) / 1.055) ** 2.4
  })
  return .2126 * r + .7152 * g + .0722 * b
}

for (const locale of ['en', 'ru'] as const) for (const dark of [false, true]) {
  test(`Practice completion ${locale} ${dark ? 'dark' : 'light'}`, async ({page}, info) => {
    const ru = locale === 'ru'
    await page.addInitScript(({locale, dark}) => {
      localStorage.setItem('sensei:locale:v1', locale)
      localStorage.setItem('sensei:appearance:v1', dark ? 'coastal-night' : 'coastal')
    }, {locale, dark})
    const run: ScenarioRun = {
      id: 'd73f0a77-3c48-42b7-95eb-a23c0752ac03', scenarioKey: 'di-scope', schemaVersion: 2,
      definitionHash: 'abc', title: ru ? 'Scoped-зависимость в singleton' : 'Scoped dependency in a singleton',
      locale, layout: 'lab', step: 2, stepCount: 3, version: 5, completed: true,
      summary: { estimate: dark ? 0 : .75, evidenceCount: dark ? 1 : 2 },
      conceptId:'scope',breakdown:{before:.5,after:dark?0:.75,independent:1,assisted:dark?0:1,replaced:true},
      failureReason: dark ? 'stage_two_required' : null,
      current: {
        id: 'transfer-isolated-stages', kind: 'code', phase: 'transfer', title: 'Scope', prompt: 'Create a scope', options: [],
        state: {
          answer: {source:'using var scope = scopes.CreateScope();'}, help: 0, submitted: true, correct: !dark, experiments: 0, trace: null,
          feedback: example
        }
      }
    }
    await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
    await page.route('**/api/v1/**', route => {
      const path = new URL(route.request().url()).pathname
      if (path === '/api/v1/auth/me') return route.fulfill({json: { id: 'practice-owner', displayName: 'Developer', email: 'practice@example.test', uiLocale: locale, accountType: 'Personal' }})
      if (path === '/api/v1/practice/runs/' + run.id) return route.fulfill({json: run})
      if (path === '/api/v1/profile') return route.fulfill({json: {account: {displayName: 'Developer'}, recentChanges: [], statistics: { assessedTopics: 1 }}})
      return route.fulfill({json:{items:[],nextCursor:null}})
    })
    await page.goto('/practice/runs/' + run.id)
    const result = page.locator('.scenario-completion')
    const action = result.locator('a[href="/profile/concepts/scope"]')
    await expect(result.locator('.estimate-details')).toContainText(dark?'50% → 0%':'50% → 75%')
    await expect(result.locator('a[href="/learn/materials?topic=scope"]')).toBeVisible()
    await result.locator('.my-attempt summary').click()
    await expect(result.locator('.my-attempt pre')).toContainText('using var scope')
    await expect(action).toHaveText(ru ? 'Посмотреть оценки концептов' : 'View concept estimates')
    const colors = await action.evaluate(link => [getComputedStyle(link).color, getComputedStyle(link).backgroundColor])
    await expect(result.locator('[data-slot=code-block]')).toContainText('scopes.CreateScope()')
    await expect(result.locator('[data-slot=badge]')).toHaveText(ru ? (dark ? 'Проверка не пройдена' : 'Проверка пройдена') : (dark ? 'Assessment failed' : 'Assessment passed'))
    await expect(result.locator('.practice-score strong')).toContainText(dark ? '0%' : '75%')
    await expect(result.locator('.practice-score span')).toContainText(dark ? ': 1' : ': 2')
    await expect(page.locator('.practice-stages')).toContainText('2/2')
    if (dark) await expect(result).toContainText(ru ? 'два отдельных WorkUnit' : 'two separate WorkUnits')
    const [fg, bg] = colors.map(luminance)
    expect((Math.max(fg, bg) + .05) / (Math.min(fg, bg) + .05)).toBeGreaterThanOrEqual(4.5)
    await expect(result.locator('a[href="/practice"]')).toBeVisible()
    await page.screenshot({path: info.outputPath('practice-completion.png'), fullPage:true, animations:'disabled'})
    const content = result.locator('[data-slot=code-block-content]')
    await result.locator('[data-slot=code-block-actions] button').first().click()
    await expect(content).toHaveAttribute('data-wrap', 'true')
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBeTruthy()
  })
}
