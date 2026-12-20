import { chromium } from 'playwright'
import assert from 'node:assert/strict'
const browser=await chromium.launch({channel:'msedge'})
try {
for(const width of [1440,320]){
const page=await browser.newPage({viewport:{width,height:960},reducedMotion:'reduce'})
const payload=page.waitForResponse(r=>r.url().endsWith('/simulate'))
await page.goto('http://127.0.0.1:52790/practice-lab.html')
const {events}=await (await payload).json()
await page.waitForSelector('.traffic')
for(const type of ['notice','refund']){
 const i=events.findIndex(e=>e.operationType===type&&e.kind==='effect')
 await page.getByLabel('Шаг',{exact:true}).fill(String(i))
 await page.waitForSelector('.traffic[data-type='+type+']')
 const status=await page.evaluate(()=>{
   const nodes=Array.from(document.querySelectorAll('.pending,.packet')).map(g=>{
     const shape=g.querySelector('polygon').getBoundingClientRect().width?'polygon':'.coin'
     const obj=g.querySelector(shape)
     const rect=obj.getBoundingClientRect()
     const text=g.querySelector('text').getBoundingClientRect()
     return [g.textContent,shape,getComputedStyle(obj).fill,Math.abs(rect.x+rect.width/2-text.x-text.width/2),Math.abs(rect.y+rect.height/2-text.y-text.height/2)]
   })
   return [nodes,document.documentElement.scrollWidth<=innerWidth]
 })
 console.log(width,type,JSON.stringify(status))
 assert(status[1])
 for(const [id,shape,fill,x,y] of status[0]){
  assert.equal(id,events[i].id.substring(3).replace(/^0/,''))
  assert.equal(shape,type==='notice'?'polygon':'.coin')
  assert.equal(fill,type==='notice'?'rgb(195, 186, 217)':'rgb(164, 202, 187)')
  assert(x<2&&y<4)
 }
 if(process.env.LAB_SCREENSHOTS)await page.screenshot({path:process.env.LAB_SCREENSHOTS+'/'+width+type+'.png'})
}
await page.close()
}
} finally{await browser.close()}