import { expect, test } from '@playwright/test'

test('Work account opens its own Profile, updates identity and reads only My work', async ({page})=>{
  const api:string[]=[]
  const writes:unknown[]=[]
  let name='Smart engineer', avatar:string|null=null, ver='fixture1'
  await page.addInitScript(()=>localStorage.setItem('sensei:locale:v1','en'))
  await page.route('**/health',r=>r.fulfill({json:{status:'healthy'}}))
  await page.route('**/api/v1/**', async r=>{
    const u=new URL(r.request().url()),p=u.pathname;api.push(p)
    if(p==='/api/v1/auth/me')return r.fulfill({json:{id:'engineer',email:'engineer@example.test',displayName:name,accountType:'Work',organizationId:'smart',avatar,uiLocale:'en',answerLanguage:'en',timeZone:'UTC'}})
    if(p==='/api/v1/auth/csrf')return r.fulfill({json:{token:'csrf-fixture'}})
    if(p==='/api/v1/organizations/current')return r.fulfill({json:{id:'smart',name:'Smart Labs',isManager:false}})
    if(p.endsWith('/gitlab/connection'))return r.fulfill({json:{state:'Connected',username:'fixture-engineer'}})
    if(p.endsWith('/gitlab/instances'))return r.fulfill({json:[]})
    if(p==='/api/v1/work/me/profile'){
      if(r.request().method()==='PUT'){
        expect(r.request().headers()['if-match']).toBe('"'+ver+'"')
        const b=r.request().postDataJSON();expect(Object.keys(b).sort()).toEqual(['avatar','displayName'])
        writes.push(b);name=b.displayName;avatar=b.avatar;ver='fixture2'
      }
      return r.fulfill({json:{displayName:name,avatar,versionToken:ver}})
    }
    if(p==='/api/v1/work/me/reports')return r.fulfill({json:{items:[{id:'mine',title:'My submitted change',mode:'HOTFIX',submittedAt:'2026-12-01T14:23:00Z',projectName:'StockLab',repositoryName:'stock/server'}],nextCursor:null}})
    return r.fulfill({json:{items:[],nextCursor:null}})
  })
  await page.goto('/work')
  await page.getByRole('button',{name:/Account menu for/}).click()
  await page.getByRole('link',{name:'Profile',exact:true}).press('Enter')
  await expect(page).toHaveURL(/\/profile$/)
  await expect(page.getByText('engineer@example.test',{exact:true}).first()).toBeVisible()
  await page.getByRole('button',{name:'Edit profile',exact:true}).click()
  const field=page.getByRole('textbox',{name:'Display name',exact:true})
  await field.fill('Updated engineer')
  await page.getByRole('button',{name:/Save (changes|profile)/i}).click()
  await expect.poll(()=>writes.length).toBe(1)
  await expect(page.getByRole('button',{name:/Account menu for Updated engineer/})).toBeVisible()
  await page.getByRole('link',{name:'My work',exact:true}).press('Enter')
  await expect(page).toHaveURL(/tab=work/)
  await page.reload()
  await expect(page.getByText('My submitted change',{exact:true})).toBeVisible()
  await expect(page.getByText('StockLab / stock/server',{exact:true})).toBeVisible()
  expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true)
  expect(api).not.toContain('/api/v1/profile')
  expect(api.some(p=>p.includes('/projects/')&&p.includes('/reports'))).toBe(false)
})
