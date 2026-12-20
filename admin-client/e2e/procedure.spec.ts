import { test, expect } from '@playwright/test'
import type { Entry } from '../src/procedure'

for(const locale of ['ru','en'] as const) test('Procedure preview, save and publish: '+locale,async ({page},info)=>{
  const ru=locale==='ru'
  const account={id:'fixture-editor',displayName:'Alex',email:'editor@example.test'}
  const target={courseKey:'messaging',chapterKey:'messaging-mechanisms',conceptKey:'messaging-mechanisms-acknowledgements'}
  const entries:Entry[]=[]
  await page.addInitScript(lang=>localStorage.setItem('sensei:locale:v1',lang),locale)
  await page.route('**/api/**',route=>{
    const req=route.request(),path=new URL(req.url()).pathname
    if(path.endsWith('/auth/me')) return route.fulfill({json:account})
    if(path.endsWith('/csrf')) return route.fulfill({json:{token:'test-csrf'}})
    if(path.endsWith('/session')) return route.fulfill({json:{account,role:'Editor'}})
    if(path.endsWith('/topics')) return route.fulfill({json:{items:Object.values(target).map(key=>({key,name:key})),nextCursor:null}})
    if(path.endsWith('/practice') && req.method()==='GET') return route.fulfill({json:{entries,targets:[target]}})
    expect(req.headers()['x-csrf-token']).toBe('test-csrf')
    if(path.endsWith('/practice')) {
      entries.push({id:'abc',input:req.postDataJSON(),revision:0,versionToken:'v1',hasDraft:true})
      return route.fulfill({json:entries[0]})
    }
    expect(path).toBe('/api/v1/admin/practice/abc/publish')
    expect(req.headers()['if-match']).toBe('"v1"')
    entries[0]={...entries[0],revision:1,published:entries[0].input,versionToken:'v2',hasDraft:false}
    return route.fulfill({json:entries[0]})
  })
  await page.goto('/practice')
  await page.getByRole('button',{name:ru?'Создать задание':'Create exercise'}).click()
  const fields=page.locator('.procedure-fields')
  const board=page.locator('.procedure-preview')
  const save=board.getByRole('button',{name:ru?'Сохранить черновик':'Save draft'})
  await expect(save).toBeDisabled()
  await fields.locator('section select').first().selectOption('1')
  const values=['Доставка','Delivery','Сбой очереди','Queue failure','Исправьте порядок','Reorder actions','Подтверждение','Ack','Потеря сообщения','Message lost','Запись','Write','Лог','Log','Сначала запись','Write first']
  const inputs=fields.locator('input,textarea')
  await expect(inputs).toHaveCount(values.length)
  for(const [i,text] of values.entries()) await inputs.nth(i).fill(text)
  const check=board.getByRole('button',{name:ru?'Проверить без оценки':'Test without grading'})
  await check.click()
  await expect(board.getByRole('status')).toContainText(ru?'Потеря сообщения':'Message lost')
  await board.getByRole('button',{name:ru?'Выше: Запись':'Move up: Write'}).click()
  await check.click()
  await expect(board.getByRole('status')).toHaveText(ru?'Сначала запись':'Write first')
  expect(entries).toHaveLength(0)
  expect(await page.evaluate(()=>document.documentElement.scrollWidth <= innerWidth+1)).toBe(true)
  await save.click()
  await board.getByRole('button',{name:ru?'Опубликовать v1':'Publish v1'}).click()
  await expect(board.getByText(ru?'Задание опубликовано в Практике.':'Exercise published in Practice.')).toBeVisible()
  expect(entries[0].revision).toBe(1)
  const search=page.getByRole('searchbox')
  await search.fill('not present')
  await expect(page.getByText(ru?'Нет совпадений.':'No matches.')).toBeVisible()
  await search.fill(ru?'Delivery':'Доставка')
  await expect(page.getByText(ru?'Нет совпадений.':'No matches.')).toHaveCount(0)
  await page.getByRole('button',{name:ru?'Создать копию':'Duplicate exercise'}).click()
  await expect(inputs.nth(1)).toHaveValue('Copy — Delivery')
  await inputs.nth(1).fill(' DELIVERY ')
  await expect(save).toBeDisabled()
  await inputs.nth(1).fill('Another delivery')
  await expect(save).toBeEnabled()
  page.once('dialog',dialog=>dialog.accept())
  await page.getByLabel(ru?'Открыть задание':'Open exercise').selectOption('abc')
  await inputs.nth(ru?0:1).fill('V2')
  await expect(board.locator('h3')).toHaveText('V2')
  await board.getByRole('button',{name:ru?'Опубликовано v1':'Published v1'}).click()
  await expect(board.locator('h3')).toHaveText(ru?'Доставка':'Delivery')
  await expect(save).toBeDisabled()
  await board.getByRole('button',{name:ru?'Черновик':'Draft',exact:true}).click()
  await expect(board.locator('h3')).toHaveText('V2')
  await expect(save).toBeEnabled()
  expect(await page.evaluate(()=>document.documentElement.scrollWidth <= innerWidth+1)).toBe(true)
  await page.screenshot({path:info.outputPath('editor.png'),fullPage:true})
})
