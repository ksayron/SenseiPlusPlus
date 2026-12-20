import {chromium} from 'playwright'
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
const root='http://127.0.0.1:52790'
const browser=await chromium.launch({channel:'msedge'})
try {
const page=await browser.newPage({viewport:{width:1440,height:960},reducedMotion:'reduce'})
page.setDefaultTimeout(15000)
const errors=[]
page.on('pageerror',e=>errors.push(e.message))
for (const id of ['refund','ticket']){
  const pub=await (await fetch(root+'/mission?id='+id)).json()
  assert.equal(pub.id,id)
  for(const privateKey of ['failure','roles','assertions','operations','gradeSeedOffsets'])assert(!(privateKey in pub))
  const solution={edges:pub.ports.map(({from,port,to})=>({from,port,to})),rules:pub.rules}
  const run=(revision,rules=solution.rules)=>fetch(root+'/simulate',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({missionId:id,revision,solution:{...solution,rules},seed:pub.seed,grade:true})})
  assert.equal((await run(pub.revision+1)).status,409)
  const starter=await (await run(pub.revision)).json()
  assert.equal(starter.passed,false)
  assert.equal(starter.correct,pub.total-1)
  assert.equal(starter.duplicates.length,1)
  if(process.env.TRACE_BASELINE&&id==='refund'){
    const prior=JSON.parse(readFileSync(process.env.TRACE_BASELINE,'utf8').replace(/^\uFEFF/,''))
    assert.deepEqual({...starter,events:starter.events.map(e=>{const copy={...e};delete copy.port;return copy})},prior)
    console.log('Trace match',prior.events.length)
  }
  for(const action of ['atomic','upsert']){
    const repaired=await (await run(pub.revision,[{...pub.rules[0],action},...pub.rules.slice(1)])).json()
    assert.equal(repaired.passed,true)
    assert.equal(repaired.cases.length,pub.caseCount)
    assert(repaired.cases.every(c=>c.correct===pub.total))
  }
  const req=page.waitForResponse(r=>r.url().endsWith('/simulate'))
  await page.goto(root+'/practice-lab.html?mission='+id)
  const events=(await (await req).json()).events
  await page.getByRole('heading',{name:pub.title}).waitFor()
  const i=events.findIndex(e=>e.port&&e.from===pub.nodes.find(n=>n.role==='handler').id)
  assert(i>=0)
  await page.getByLabel('Шаг',{exact:true}).fill(String(i))
  await page.locator('[data-wire="'+events[i].from+'.'+events[i].port+'"]').waitFor()
  await page.getByLabel('Действие 1').selectOption('atomic')
  await page.getByText(/Сдать ·/).click()
  await page.getByText('Миссия пройдена',{exact:true}).waitFor()
  console.log('PASS',id,pub.total)
}
assert.equal((await fetch(root+'/mission?id=unknown')).status,404)
assert.deepEqual(errors,[])
}finally{await browser.close()}

