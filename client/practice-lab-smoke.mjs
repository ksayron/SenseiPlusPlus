import { chromium } from 'playwright'
import assert from 'node:assert/strict'
;(async()=>{
const browser=await chromium.launch({channel:'msedge'})
try{
for(const width of [1440,320]){
const page=await browser.newPage({viewport:{width,height:960}})
page.setDefaultTimeout(7000)
page.on('pageerror',e=>console.log(e.message))
page.on('response',r=>{if(!r.ok())console.log(r.status(),r.url())})
await page.goto('http://127.0.0.1:52790/practice-lab.html')
await page.waitForSelector('.player')
const snap=async name=>{
assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth))
if(process.env.LAB_SCREENSHOTS) await page.screenshot({path:process.env.LAB_SCREENSHOTS+'/'+width+name+'.png',fullPage:true})}
assert.match(await page.innerText('.stats'),/19/)
assert.match(await page.innerText('.trace'),/OP-11/)
await snap('beforelab')
await page.getByLabel('Вперёд').click()
await page.getByLabel('Назад').click()
await page.getByLabel('Выход: Возврат').click()
await page.getByLabel('Вход: Почта').click()
await page.getByText('Проверить',{exact:true}).click()
await page.waitForSelector('.player')
assert(await page.locator('.stats .bad').count())
await page.getByText('Сбросить',{exact:true}).click()
await page.waitForSelector('.player')
await page.getByLabel('Действие 1').selectOption(width===1440?'atomic':'upsert')
await page.getByText('Проверить',{exact:true}).click()
await page.waitForSelector('.player')
assert.match(await page.innerText('.stats'),/Проверка пройдена/)
await page.getByText(/Сдать ·/).click()
await page.getByText('Миссия пройдена',{exact:true}).waitFor()
assert.equal(await page.locator('.cases .ok').count(),3)
await snap('afterlab')
await page.getByLabel('Выше 3').click()
await page.getByLabel('Выше 2').click()
await page.getByText(/Сдать ·/).click()
await page.getByText('Тест не пройден',{exact:true}).waitFor()
await page.locator('.cases .bad').first().click()
await page.waitForSelector('.player')
assert.match(await page.innerText('.trace'),/195/)
console.log('PASSED',width)
await page.close()
}
}finally{await browser.close()}
})().catch(e=>{console.log(e.message);process.exitCode=1})
