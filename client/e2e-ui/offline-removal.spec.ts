import { expect, test, type Page } from '@playwright/test'

async function seed(page: Page, sequence: number, notify: boolean) {
  await page.evaluate(async ({ sequence, notify }) => {
    await new Promise<void>((resolve, reject) => {
      const request = indexedDB.open('sensei-offline', 2)
      request.onupgradeneeded = () => request.result.createObjectStore('workspaces', { keyPath: 'owner' })
      request.onerror = () => reject(request.error)
      request.onsuccess = () => {
        const tx = request.result.transaction('workspaces', 'readwrite')
        tx.objectStore('workspaces').put({
          owner: 'device-owner', account: { id: 'device-owner', accountType: 'Personal' }, sequence, deviceId: 'fixture',
          enabled: true, activePack: 'fixture-pack', operations: [{ operationId: 'test', kind: 'fixture', payload: { draft: sequence } }],
          server: { sessions: [], goals: [], roadmaps: [], knowledge: [], preferences: [], reviews: [], activity: [], deletedConceptIds: [] },
          packs: [{ manifest: { sha256: 'fixture-pack', size: 45, locale: 'en', reviewIntervals: [1] },
            content: JSON.stringify({ topics: [], exercises: [], materials: [], exerciseConcepts: [], roadmaps: [] }) }],
        })
        tx.onabort = () => reject(tx.error)
        tx.oncomplete = () => { request.result.close(); resolve() }
      }
    })
    if (notify) window.dispatchEvent(new Event('sensei-offline-change'))
  }, { sequence, notify })
}

for (const locale of ['en','ru']) test('device removal protects newer offline work: ' + locale, async ({ page }, info) => {
  const ru = locale === 'ru'
  const account = { id: 'device-owner', displayName: 'Fixture', accountType: 'Personal', uiLocale: locale }
  await page.addInitScript(value => localStorage.setItem('sensei:locale:v1', value), locale)
  await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
  await page.route('**/api/v1/**', route => {
    const path = new URL(route.request().url()).pathname
    if (path.endsWith('/auth/me')) return route.fulfill({ json: account })
    if (path.endsWith('/auth/csrf')) return route.fulfill({ json: { token: 'csrf' } })
    if (path.endsWith('/profile')) return route.fulfill({ json: { account, focus: {}, statistics: {}, topics: [], recentChanges: [] } })
    if (path.endsWith('/connections')) return route.fulfill({ json: [] })
    return route.fulfill({ status: 403, json: { title: 'Fixture only' } })
  })
  await page.goto('/settings#accessability')
  const library = page.locator('.offline-library')
  await expect(library).toBeVisible()
  await seed(page, 1, true)
  const exportButton = library.getByRole('button',{name:ru ? 'Экспортировать данные устройства' : 'Export device data'})
  const remove = library.locator('.offline-removal button')
  const dialog = page.getByRole('alertdialog')
  const confirm = dialog.getByRole('button',{name:ru ? 'Удалить данные с устройства' : 'Remove device data',exact:true})
  await expect(exportButton).toBeVisible()
  await expect(remove).toHaveCount(0)
  async function exportCurrent() {
    const download = page.waitForEvent('download')
    await exportButton.click()
    expect((await download).suggestedFilename()).toBe('sensei-offline-export.json')
    await remove.click()
  }
  await exportCurrent()
  await expect(dialog.getByRole('button',{name:ru?'Отмена':'Cancel'})).toBeFocused()
  await page.keyboard.press('Escape')
  await expect(remove).toBeFocused()
  await remove.click()
  await expect(confirm).toBeVisible()
  await expect(dialog).toHaveCSS('opacity','1')
  await expect(confirm).toHaveCSS('color','rgb(248, 175, 182)')
  await page.screenshot({path:info.outputPath('offline-confirmation.png')})
  // Model an inter-tab update racing the confirmation, before its notification arrives.
  await seed(page, 2, false)
  await confirm.click()
  await expect(library.getByRole('alert')).toContainText(ru ? 'Локальные данные изменились' : 'The offline data changed')
  await page.evaluate(() => window.dispatchEvent(new Event('sensei-offline-change')))
  await expect(remove).toHaveCount(0)
  await exportCurrent()
  await confirm.click()
  await expect(dialog).toHaveCount(0)
  await expect(exportButton).toHaveCount(0)
  await expect(remove).toHaveCount(0)
})
