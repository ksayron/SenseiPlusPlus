import { useEffect, useRef, useState } from 'react'
import { useLocale } from '../../i18n'
import { eventDetail } from './missionCopy'
import { Link } from 'react-router-dom'
import { labFetch } from './transport'
import { ArrowDown, ArrowUp, Check, ChevronLeft, ChevronRight, Pause, Play, Plus, RotateCcw, Trash2, Workflow } from 'lucide-react'
import { Button } from '../../components/ui/button'
import { Card } from '../../components/ui/card'
import { Badge } from '../../components/ui/badge'
import { RuleHandle } from './RuleHandle'
import { Canvas } from './Canvas'
import { loadMission, type Layout, type Solution, type Result, type Rule } from './model'
import './lab.css'

type Attempt={source?:string|null;disabled:boolean;change:(value:string)=>void;submit:()=>void}
function Lab({layout,standalone,attempt}:{layout:Layout;standalone:boolean;attempt?:Attempt}){
  const locale=useLocale()
  const ru=standalone || locale==='ru'
  const {mission,starter,names,conditions,actions}=layout
  const [initial]=useState(()=>{
    if(!attempt?.source)return starter
    try {
      const saved=JSON.parse(attempt.source) as Solution
      if(!Array.isArray(saved.edges)||!Array.isArray(saved.rules))return starter
      return {edges:saved.edges,rules:saved.rules.map(({condition,action},id)=>({condition,action,id}))}
    }catch{return starter}
  })
  const nextId=useRef(Math.max(initial.rules.length,starter.rules.length))
  const encode=(s:Solution)=>JSON.stringify({edges:s.edges,rules:s.rules.map(({condition,action})=>({condition,action}))})
  const [announcement,announce]=useState('')
  const [plan,setPlan]=useState(initial)
  const [result,show]=useState<Result>()
  const assembly=mission.id==='assembly'
  const [reset,clear]=useState(0)
  const [finished,finish]=useState(false)
  const [busy,wait]=useState(false)
  const [error,warn]=useState('')
  const [playing,play]=useState(false)
  const [speed,rate]=useState(1)
  const [cursor,jump]=useState({index:0})
  const [index,seek]=useState(0)
  const [filter,focus]=useState('')
  const currentRequest=useRef(0)
  const events=result?.events??[]
  const event=events[index]
  const rules=plan.rules
  const selected=filter||event?.id
  const incident=events.findIndex(e=>e.kind==='crash')
  const step=(next:number)=>{play(false);jump({index:next});seek(next);focus('')}
  function edit(next:typeof starter) {
    currentRequest.current++
    attempt?.change(encode(next))
    wait(false);setPlan(next);show(undefined);step(0);warn('')
  }
  function move(i:number,j:number){
    const next=rules.slice()
    const [item]=next.splice(i,1)
    next.splice(j,0,item)
    announce(ru?'Правило '+(i+1)+' теперь на позиции '+(j+1):'Moved rule '+(i+1)+' to position '+(j+1))
    edit({...plan,rules:next})
  }
  async function run(grade:boolean,seed=mission.seed,solution:Solution=plan){
    const req=++currentRequest.current
    play(false);wait(true);warn('')
    try {
      const response=await labFetch(standalone,assembly?'/assembly/simulate':'/simulate',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({missionId:mission.id,revision:mission.revision,solution:{edges:solution.edges,rules:solution.rules.map(({condition,action})=>({condition,action}))},seed,grade}),signal:AbortSignal.timeout(7000)})
      if(response.status===409){
        if(currentRequest.current===req)warn(ru?'Задание обновилось. Перезагрузите страницу перед новой попыткой.':'This exercise changed. Reload the page before trying again.')
        return
      }
      if(!response.ok)throw Error()
      const data:Result=await response.json()
      if(currentRequest.current!==req)return
      show(data)
      finish(assembly&&grade);if(assembly&&grade)document.querySelector(".practice-lab-full")?.scrollTo(0,0)
      const bad=data.duplicates[0]||data.lost[0]||data.wrong[0]
      const issue=data.events.findIndex(e=>e.id===bad&&['duplicate','crash','disconnect'].includes(e.kind))
      const autoplay=!grade&&!matchMedia('(prefers-reduced-motion: reduce)').matches
      step(autoplay?0:Math.max(0,issue))
      if(autoplay)play(true)
      focus(bad||'')
    }catch{if(currentRequest.current===req)warn(ru?'Не удалось запустить симуляцию. Повторите попытку.':'Simulation failed. Try again.')}
    finally{if(currentRequest.current===req)wait(false)}
  }
  // The initial simulation is isolated, has no grade and uses no user data.
  useEffect(()=>{if(!assembly)void run(false,mission.seed,initial)},[])
  const graded=(result?.cases.length??0)>1
  return <>{finished&&result&&<main className="assembly-summary">
    <Card>
      <Badge variant="outline">{ru?'Конструктор · без оценки':'Builder · ungraded'}</Badge>
      <h1>{result.passed?(ru?'Проверка пройдена':'Checks passed'):(ru?'Проверка не пройдена':'Checks failed')}</h1>
      <p>{ru?'Пройдено проверок':'Checks passed'} · {result.cases.filter(c=>c.passed).length} / {result.cases.length}</p>
      {result.cases.map((c,i)=><p key={i}>{ru?'Проверка':'Check'} {i+1} · {c.correct} / {mission.total} · {c.passed?(ru?'пройдено':'passed'):(ru?'ошибка':'failed')}</p>)}
      <Button onClick={()=>finish(false)}>{ru?'Вернуться к схеме':'Back to diagram'}</Button>
      <Link to="/practice/scenarios/message-ack">{ru?'Назад в Sensei':'Back to Sensei'}</Link>
    </Card>
  </main>}
  <main hidden={finished}>
    <header>{!standalone && <Link to="/practice">← {ru?'Назад в Sensei':'Back to Sensei'}</Link>}<img width="32" height="32" src="/sensei-icon.svg" alt="Sensei++"/><strong>{attempt?(ru?'4/4 · На оценку':'4/4 · Graded assessment'):(ru?'Практикум':'Practice Lab')}</strong><Badge variant="outline">{mission.category}</Badge>
      <Button variant="outline" disabled={busy} onClick={()=>{edit(starter);if(assembly)clear(reset+1);else void run(false,mission.seed,starter)}}><RotateCcw/> {ru?'Сбросить':'Reset'}</Button>
    </header>
    <section className="brief">
      <div><h1>{mission.title}</h1>
      <p>{mission.brief}</p></div>
      <div className="actions"><Button className="primary" disabled={busy} onClick={()=>void run(false)}><Play/>{busy?(ru?'Запуск…':'Running…'):(ru?'Проверить':'Test solution')}</Button>
      {attempt?<Button disabled={busy||attempt.disabled} onClick={()=>{attempt.change(encode(plan));attempt.submit()}}><Check/> {ru?'Сдать на оценку':'Submit for grading'}</Button>:<Button variant="outline" disabled={busy} onClick={()=>void run(true)}><Check/> {ru?'Проверить все случаи':'Test all cases'} · {mission.caseCount}</Button>}</div>
    </section>
    {error&&<p role="alert">{error}</p>}
    <section className="dashboard">
      <Card className="visual panel">
        <div className="stats" aria-live="polite">
          <strong className={result?.passed?'ok':''}>{result?result.correct:'–'}<span> / {mission.total}</span></strong>
          <span>{result?(result.passed?(ru?'Проверка пройдена':'Checks passed'):(ru?'Есть ошибки':'Errors found')):(ru?'Схема изменена':'Diagram changed')}</span>
          {result&&[[ru?'Дубли':'Duplicates',result.duplicates],[ru?'Потери':'Lost',result.lost],[ru?'Не по адресу':'Misdirected',result.wrong]].map(([label,values])=>{
            const ids=values as string[]
            return <Button variant="outline" key={String(label)} className={ids.length?'bad':''} disabled={!ids.length} onClick={()=>{play(false);focus(ids[(ids.indexOf(filter)+1)%ids.length])}}>{label} <b>{ids.length}</b></Button>
          })}
        </div>
        {graded&&!assembly&&<div className="cases">{result?.cases.map(c=><Button variant="outline" key={c.seed} className={c.passed?'ok':'bad'} onClick={()=>void run(false,c.seed)}>№{c.seed} · {c.correct}/20 {c.passed?'✓':'×'}</Button>)}</div>}
        {event&&<section className="player">
          <div className="controls">
            <Button variant="outline" aria-label={ru?'Назад':'Previous'} disabled={!index} onClick={()=>step(index-1)}><ChevronLeft/></Button>
            <Button variant="outline" className="transport" aria-label={playing?(ru?'Пауза':'Pause'):(ru?'Воспроизвести':'Play')} onClick={()=>{focus('');if(!playing&&index===events.length-1)step(0);play(!playing)}}>{playing?<Pause/>:<Play/>}{playing?(ru?'Пауза':'Pause'):(ru?'Старт':'Play')}</Button>
            <Button variant="outline" aria-label={ru?'Вперёд':'Next'} disabled={index===events.length-1} onClick={()=>step(index+1)}><ChevronRight/></Button>
            <select aria-label={ru?'Скорость':'Speed'} value={speed} onChange={e=>rate(Number(e.target.value))}>
              {[0.5,1,2,4,8,16].map(s=><option key={s} value={s}>{s}×</option>)}
            </select>
            <input type="range" aria-label={ru?'Шаг':'Step'} min="0" max={events.length-1} value={index} onChange={e=>step(+e.target.value)}/>
            <code>{index+1}/{events.length}</code>
            {incident>=0&&<Button variant="outline" onClick={()=>step(incident)}>{ru?'К сбою':'Jump to crash'}</Button>}
          </div>
          <p><code>{event.delivery||event.id}</code> {eventDetail(event,ru)}</p>
        </section>}
        <Canvas key={reset} sandboxLocale={ru?'ru':'en'} layout={layout} edges={plan.edges} setEdges={edges=>edit({...plan,edges})} event={event} playback={result&&event?{result,layout,rules:plan.rules,speed,playing,cursor,seek,play}:undefined}/>
      </Card>
      <aside className="panel">
        <h2><Workflow/> {names[layout.handler]}</h2>
        <p>{ru?'При каждой доставке выполняются все подходящие правила сверху вниз.':'Each delivery runs all matching rules from top to bottom.'}</p>
        <span role="status" className="move-status">{announcement}</span>
        {rules.map((rule,i)=><div className={'rule '+(event?.rule===i?'active':'')} key={rule.id}>
          <RuleHandle label={(ru?'Переместить правило ':'Move rule ')+(i+1)} index={i} length={rules.length} move={move}/>
          <div><span>{ru?'Если':'If'}</span><select value={rule.condition} aria-label={(ru?'Условие ':'Condition ')+(i+1)} onChange={e=>edit({...plan,rules:rules.map((r,j)=>j===i?{...r,condition:e.target.value as Rule['condition']}:r)})}>
            {Object.entries(conditions).map(([key,label])=><option key={key} value={key}>{label}</option>)}</select>
            <Button variant="outline" aria-label={(ru?'Выше ':'Move up ')+(i+1)} disabled={i===0} onClick={()=>move(i,i-1)}><ArrowUp/></Button>
            <Button variant="outline" aria-label={(ru?'Ниже ':'Move down ')+(i+1)} disabled={i===rules.length-1} onClick={()=>move(i,i+1)}><ArrowDown/></Button>
            <Button variant="outline" aria-label={(ru?'Удалить ':'Delete ')+(i+1)} onClick={()=>edit({...plan,rules:rules.filter((_,j)=>i!==j)})}><Trash2/></Button>
          </div>
          <select aria-label={(ru?'Действие ':'Action ')+(i+1)} value={rule.action} onChange={e=>edit({...plan,rules:rules.map((r,j)=>j===i?{...r,action:e.target.value as Rule['action']}:r)})}>
            {Object.entries(actions).map(([key,label])=><option key={key} value={key}>{label}</option>)}
          </select>
        </div>)}
        <Button variant="outline" disabled={rules.length>=12} onClick={()=>edit({...plan,rules:[...rules,{id:nextId.current++,...(mission.rules[mission.rules.length-1]??{condition:'always',action:'ack'})}]})}><Plus/> {ru?'Добавить правило':'Add rule'}</Button>
      </aside>
      {event&&<section className="panel trace">
        <h2>{ru?'Ход операции':'Operation history'} <select aria-label={ru?'Операция':'Operation'} value={selected} onChange={e=>{play(false);focus(e.target.value)}}>
          {[...new Set(events.map(e=>e.id))].map(id=><option key={id}>{id}</option>)}
        </select><small>{ru?'Тест №':'Test #'}{result?.seed}</small></h2>
        {events.map((e,i)=>e.id===selected&&<Button variant="outline" key={i} aria-current={index===i} onClick={()=>step(i)}>
          <code>{e.tick}</code><span>{names[e.from]}{e.to!==e.from?' → '+(names[e.to]||'∅'):''}</span><code>{e.delivery}</code>
          <span className={['duplicate','crash','disconnect'].includes(e.kind)?'bad':''}>{eventDetail(e,ru)}</span>
        </Button>)}
      </section>}
    </section>
  </main></>
}

export default function PracticeLab({standalone=false,attempt,assembly=false}:{standalone?:boolean;attempt?:Attempt;assembly?:boolean}){
  const locale=useLocale()
  const ru=standalone || locale==='ru'
  const [layout,setLayout]=useState<Layout|null>(null)
  const [failed,setFailed]=useState(false)
  useEffect(()=>{
    let active=true
    loadMission(standalone,assembly,ru).then(value=>{if(active)setLayout(value)}).catch(()=>{if(active)setFailed(true)})
    return ()=>{active=false}
  },[standalone,assembly,ru])
  return <div className="sensei-lab">{layout ? <Lab layout={layout} standalone={standalone} attempt={attempt}/> :
    <main>{!standalone && <Link to="/practice">← {ru?'Назад в Sensei':'Back to Sensei'}</Link>}
      {failed ? <><p role="alert">{ru?'Не удалось загрузить задание.':'Could not load the exercise.'}</p><Button onClick={()=>location.reload()}>{ru?'Повторить':'Try again'}</Button></> : <p role="status">{ru?'Загрузка…':'Loading…'}</p>}
    </main>}</div>
}
