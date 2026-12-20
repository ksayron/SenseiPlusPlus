import { chromium } from 'playwright'
import assert from 'node:assert/strict'
const browser=await chromium.launch({channel:'msedge'})
try {
for (const width of [1440,320]) {
const page=await browser.newPage({viewport:{width,height:900}})
page.setDefaultTimeout(15000)
const locale='ru'
const id='72c396e4-d695-4ab8-b57f-c38e9e82047c'
const state={answer:{},help:0,submitted:false,correct:null,feedback:null,trace:null,experiments:0}
const run={id,scenarioKey:'message-ack',schemaVersion:2,definitionHash:'fixture',title:'RabbitMQ',locale,layout:'lesson',step:3,stepCount:4,version:1,completed:false,current:{id:'refund-v1',kind:'lab',phase:'transfer',title:'RabbitMQ',prompt:'',options:[],state}}
let submits=0
page.on('pageerror',e=>console.error(e))
await page.route('**/api/v1/**',async route=>{
const path=new URL(route.request().url()).pathname
      if (path === '/api/v1/auth/me') return route.fulfill({ json: { id: 'practice-owner', displayName: 'Developer', email: 'practice@example.test', uiLocale: locale, accountType: 'Personal' } })
      if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'csrf-test' } })
      if (path === '/api/v1/profile') return route.fulfill({ json: { account: { id: 'practice-owner', displayName: 'Developer', email: 'practice@example.test', createdAt: '2026-12-01T10:00:00Z' }, focus: { specialization: '', stack: '' }, topics: [], recentChanges: [], statistics: { assessedTopics: 0, totalTopics: 0, codeChecks: 0 }, updatedAt: '2026-12-06T00:00:00Z' } })
if(path.endsWith('/scenarios/message-ack'))return route.fulfill({json:{key:'message-ack',title:'RabbitMQ',description:'test',article:[],sources:[]}})
if(path.endsWith('/runs'))return route.fulfill({json:[{id,scenarioKey:'message-ack',locale,createdAt:new Date().toISOString()}]})
if(path.endsWith('/scenarios'))return route.fulfill({json:[{key:'message-ack',title:'RabbitMQ',description:'test',layout:'lesson'}]})
if(path.endsWith(id))return route.fulfill({json:run})
if(path.endsWith('/commands')){
 const {action,answer}=route.request().postDataJSON()
 if(action==='save')state.answer=answer
 if(action==='submit'){
   submits++
   const solution=JSON.parse(state.answer.source)
   const response=await fetch('http://127.0.0.1:52791/simulate',{method:'POST',body:JSON.stringify({missionId:'refund',revision:1,solution,grade:true,seed:92}),headers:{'content-type':'application/json'}})
   state.submitted=true;state.correct=(await response.json()).passed
 }
 if(action==='next'){run.completed=true;run.summary={estimate:state.correct?1:0,evidenceCount:1}}
 run.version++
 return route.fulfill({json:run})
}
if(path.startsWith('/api/v1/practice/lab/')){
 const req=route.request()
 if(req.method()==='POST')assert.equal(req.headers()['x-csrf-token'],'csrf-test')
 const response=await fetch('http://127.0.0.1:52791/assembly/'+path.split('/').pop(),{method:req.method(),body:req.postData(),headers:{'content-type':'application/json'}})
 return route.fulfill({status:response.status,json:await response.json()})
}
return route.fulfill({json:[]})
})

await page.goto('http://localhost:52792/practice/scenarios/message-ack')
await page.locator('.assembly-link').click()
await page.locator('.palette').waitFor()
assert.equal(await page.locator('[data-wire]').count(),0)
const submit=()=>page.getByRole('button',{name:/Сдать/}).click()
await submit()
await page.locator('.assembly-summary h1').filter({hasText:'не выдержала'}).waitFor()
await page.getByText('Вернуться к схеме').click()
const nodes=['source','broker','handler','ledger','mail']
if(width===320)nodes.push('relay')
for(const n of nodes)await page.locator('[data-node-id="'+n+'"]').click()
const targets=[width===320?'relay':'broker','handler','ledger','mail','broker','broker']
await page.locator('.port:not(.input)').first().click()
await page.locator('.port.input').nth(width===320?4:0).click()
assert.equal(await page.locator('.wires select').first().inputValue(),targets[0])
for(let i=1;i< nodes.length;i++)await page.locator('.wires select').nth(i).selectOption(targets[i])
for(const [i,[condition,action]] of [['refund',width===320?'upsert':'atomic'],['notice','send'],['always','ack']].entries()){
await page.getByText(/Добавить правило/).click()
await page.getByLabel('Условие '+(i+1)).selectOption(condition)
await page.getByLabel('Действие '+(i+1)).selectOption(action)
}
assert.equal(await page.locator('[data-wire]').count(),nodes.length)
await submit()
await page.locator('.assembly-summary h1').filter({hasText:'Миссия пройдена'}).waitFor()
await page.getByText('Вернуться к схеме').click()
assert.equal(await page.locator('[data-node-id][aria-pressed=true]').count(),nodes.length)
await page.locator('[data-node-id="ledger"]').click()
assert.equal(await page.locator('[data-wire]').count(),nodes.length-1)
await submit()
await page.locator('.assembly-summary h1').filter({hasText:'не выдержала'}).waitFor()
assert.equal(submits,0)
console.log('PASS',width)
await page.close()
}
}finally{await browser.close()}
