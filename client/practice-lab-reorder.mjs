import {chromium} from 'playwright'
import assert from 'node:assert/strict'
const browser=await chromium.launch({channel:'msedge'})
try {
for(const width of [1440,320]){
  const page=await browser.newPage({viewport:{width,height:960},hasTouch:width===320})
  page.setDefaultTimeout(5000)
  const errors=[]
  page.on('pageerror',e=>errors.push(e.message))
  let calls=0
  page.on('request',r=>{if(r.url().endsWith('/simulate')){
    calls++
    assert(!r.postDataJSON().solution.rules.some(rule=>'id' in rule))
  }})
  await page.goto('http://127.0.0.1:52790/practice-lab.html')
  await page.waitForSelector('.traffic')
  await page.getByLabel('Действие 1').selectOption('atomic')
  const grade=page.getByText(/Сдать ·/)
  await grade.click()
  await page.getByText('Миссия пройдена',{exact:true}).waitFor()
  const first=page.locator('.grip-rule').first()
  await page.locator('aside').evaluate(el=>el.scrollIntoView({block:'center'}))
  const a=await first.boundingBox(),b=await page.locator('.grip-rule').last().boundingBox()
  const x=Math.round(a.x+a.width/2), y=Math.round(a.y+a.height/2),end=Math.round(b.y+b.height/2)
  if(width===1440){
    await page.mouse.move(x,y);await page.mouse.down();await page.mouse.move(x,end,{steps:10})
    assert.equal(await page.locator('.traffic').count(),1)
    await page.mouse.up()
  }else{
    const session=await page.context().newCDPSession(page)
    const input=(type,Y)=>session.send('Input.dispatchTouchEvent',{type,touchPoints:Y?[{x,y:Y}]:[]})
    await input('touchStart',y)
    for(let s=1;s<=10;s++)await input('touchMove',Math.round(y+(end-y)*s/10))
    await input('touchEnd')
  }
  await page.waitForSelector('.traffic',{state:'detached'})
  assert.equal(calls,2)
  assert.equal(await page.getByLabel('Действие 3').inputValue(),'atomic')
  await grade.click()
  await page.getByText('Тест не пройден',{exact:true}).waitFor()
  assert.equal(await page.locator('.cases .bad').count(),1)
  assert.match(await page.locator('.cases .bad').innerText(),/195/)
  await page.locator('.grip-rule').last().press('Home')
  assert.equal(await page.getByLabel('Действие 1').inputValue(),'atomic')
  await grade.click()
  await page.getByText('Миссия пройдена',{exact:true}).waitFor()
  assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth))
  assert.deepEqual(errors,[])
  console.log('PASS',width,'pass → move first to last → 195 lost → keyboard Home → pass')
  await page.close()
}
} finally{await browser.close()}
