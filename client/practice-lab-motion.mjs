import { chromium } from 'playwright'
import assert from 'node:assert/strict'
const browser=await chromium.launch({channel:'msedge'})
try{
 const page=await browser.newPage({viewport:{width:1440,height:960}})
 const errors=[]
 let calls=0
 page.on('pageerror',e=>errors.push(e.message))
 page.on('request',r=>{if(r.url().endsWith('/simulate'))calls++})
 await page.goto('http://127.0.0.1:52790/practice-lab.html')
 await page.waitForSelector('.traffic .packet')
 const position=()=>page.locator('.traffic .packet').getAttribute('transform')
 const frames=await page.evaluate(()=>new Promise(resolve=>{
   const start=performance.now(), points=[]
   const loop=time=>{
    const el=document.querySelector('.traffic .packet')
    const r=el.getBoundingClientRect()
    points.push([Math.round(time-start),r.x,r.y,el.textContent])
    if(time-start<350)requestAnimationFrame(loop)
    else resolve(points)
   }
   requestAnimationFrame(loop)
 }))
 console.log('Distinct positions',new Set(frames.map(p=>p[1])).size)
 assert(new Set(frames.map(p=>p[1])).size>3)
 await page.getByLabel('Пауза',{exact:true}).click()
 const frozen=await position()
 await page.waitForTimeout(550)
 assert.equal(await position(),frozen)
 await page.getByText('К сбою').click()
 await page.getByLabel('Назад',{exact:true}).click()
 const held=page.locator('.traffic .pending')
 await held.waitFor()
 assert.equal(await held.textContent(),'11')
 assert.equal(await page.locator('.traffic .packet').textContent(),'11')
 assert.equal(await page.locator('.traffic .packet').getAttribute('data-location'),'ledger')
 if(process.env.LAB_SCREENSHOTS)await page.screenshot({path:process.env.LAB_SCREENSHOTS+'/overlap.png'})
 await page.getByLabel('Воспроизвести',{exact:true}).click()
 await page.waitForTimeout(1550)
 await held.waitFor({timeout:150})
 await page.locator('.traffic[data-kind=crash]').waitFor({timeout:1700})
 await page.getByLabel('Пауза',{exact:true}).click()
 await page.getByLabel('Скорость').selectOption('8')
 assert.equal(calls,1)
 await page.getByLabel('Действие 1').selectOption('upsert')
 assert.equal(await page.locator('.traffic').count(),0)
 await page.getByText(/Сдать ·/).click()
 await page.getByText('Миссия пройдена',{exact:true}).waitFor()
 assert.equal(calls,2)
 assert.deepEqual(errors,[])
 console.log('PASS: paused; 11 simultaneous at handler and ledger, held then crash; replay not graded; invalidate; grade')
} finally{await browser.close()}
