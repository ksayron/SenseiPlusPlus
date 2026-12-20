import { useLayoutEffect, useMemo, useRef } from 'react'
import type { Layout, Id, Result, Rule, Trace } from './model'

export type Playback = {
  result:Result; layout:Layout; rules:Rule[]; speed:number; playing:boolean; cursor:{index:number}
  seek:(i:number)=>void; play:(p:boolean)=>void
}
type Positions = Record<Id,number[]>

// The simulator clock is authoritative. These durations are strictly for replay.
// An effect event commits the preceding request; it is not a second trip to the receiver.
function project(result:Result,rules:Rule[],layout:Layout){
  let queued=0
  return result.events.map((e,i)=>{
    const action=layout.mission.actions.find(a=>a.id===rules[e.rule]?.action)
    const {port}=e
    const ack=action?.kind==='ack'
    const flight=e.from!==e.to && !!e.to && ['publish','delivery','rule','ack','disconnect'].includes(e.kind)
    const commit=['effect','duplicate'].includes(e.kind)|| (e.kind==='ignored'&&layout.nodes[e.to]?.role==='receiver')
    const sandbox=layout.mission.id==='sandbox'
    const waiting= sandbox ? flight && layout.nodes[e.from]?.role==='handler' : (flight&&e.from===layout.handler&&!ack)||commit
    const lost=e.kind==='crash'&&result.lost.includes(e.id)
    const duration=commit?2150:e.kind==='publish'?480:flight?(ack?1480:970)
      :e.kind==='rule'?(ack?480:1800):e.kind==='crash'?2200:1200
    if(!sandbox&&e.kind==='delivery')queued--
    const count=Math.max(0,queued)
    if(!sandbox&&(e.kind==='publish'||e.kind==='retry'))queued++
    return {e,i,flight,port,waiting,duration,count,lost}
  })
}

function label(e:Trace){return e.id.match(/(\d+)$/)?.[1].replace(/^0+(?=\d)/,'')??e.id}

export function Packets({state,pos}:{state:Playback;pos:Positions}){
  const {result,rules,layout,playing,cursor,speed,seek,play}=state
  const frames=useMemo(()=>project(result,rules,layout),[result,rules,layout])
  const layer=useRef<SVGSVGElement>(null)
  const clock=useRef({cursor,i:cursor.index,elapsed:0})
  useLayoutEffect(()=>{
    const svg=layer.current!
    const disc=svg.querySelector<SVGGElement>('.packet')!
    const held=svg.querySelector<SVGGElement>('.pending')!
    const queue=svg.querySelector<SVGGElement>('.queue')!
    const reduced=matchMedia('(prefers-reduced-motion: reduce)').matches
    if(clock.current.cursor!==cursor)clock.current={cursor,i:cursor.index,elapsed:0}
    const time=clock.current
    const place=(g:SVGGElement,x:number,y:number)=>g.setAttribute('transform',`translate(${x},${y})`)
    const center=(g:SVGGElement,id:Id)=>{if(pos[id])place(g,pos[id][0]+67.5,pos[id][1]+35)}
    let path:SVGPathElement|null=null
    let length=0, previous=-1, request=0, last=performance.now()
    function draw(){
      const {e,i,port,flight,waiting,duration,count,lost}=frames[time.i]
      if(i!==previous){
        previous=i
        path=flight?svg.parentElement!.querySelector<SVGPathElement>(`[data-wire="${e.from}.${port}"]`):null
        length=path?.getTotalLength()??0
        svg.dataset.type=e.operationType||'unknown'
        const descriptor=layout.mission.types.find(t=>t.id===e.operationType)
        svg.dataset.shape=descriptor?.shape??'circle'
        svg.style.setProperty('--tone',descriptor?.color??'#d1d6dc')
        const type=descriptor?.title??'Операция'
        svg.setAttribute('aria-label',type+' '+e.id+' · '+e.detail)
        svg.dataset.kind=e.kind
        svg.dataset.operation=e.id
        svg.dataset.delivery=e.delivery
        disc.querySelector('text')!.textContent=label(e)
        held.querySelector('text')!.textContent=label(e)
        disc.dataset.status=lost||['duplicate','disconnect'].includes(e.kind)?'error':e.kind==='crash'?'crash':e.kind==='ignored'?'ignored':''
        disc.dataset.location=path?'wire':e.kind==='retry'?layout.broker:e.to||e.from
        held.style.display=waiting?'':'none'
        center(held,layout.mission.id==='sandbox'?e.from:layout.handler)
        queue.style.display=count?'':'none'
        queue.querySelector('text')!.textContent=String(count)
        if(pos[layout.broker])place(queue,pos[layout.broker][0]+116,pos[layout.broker][1]+12)
      }
      if(path&&!reduced){
        const at=path.getPointAtLength(length*Math.min(1,time.elapsed/duration))
        place(disc,at.x,at.y)
      }else center(disc,e.kind==='retry'?layout.broker:e.to||e.from)
    }
    function tick(now:number){
      time.elapsed+=Math.max(0,now-last)*speed
      last=now
      const old=time.i
      while(time.elapsed>=frames[time.i].duration){
        if(time.i===frames.length-1){
          time.elapsed=frames[time.i].duration
          seek(time.i);draw();play(false);return
        }
        time.elapsed-=frames[time.i++].duration
      }
      if(old!==time.i)seek(time.i)
      if(old!==time.i||frames[time.i].flight)draw()
      request=requestAnimationFrame(tick)
    }
    draw()
    if(playing)request=requestAnimationFrame(tick)
    return ()=>cancelAnimationFrame(request)
  },[cursor,frames,layout,play,playing,pos,seek,speed])
  return <svg className="traffic" viewBox="0 0 840 420" ref={layer} role="img">
    <g className="queue"><rect x="-14" y="-9" width="28" height="18" rx="7"/><text y="1"/></g>
    <g className="pending"><circle className="rim" r="21"/><circle className="coin" r="16"/><polygon points="0,-20 20,0 0,20 -20,0"/><text y="1"/></g>
    <g className="packet"><circle className="rim" r="21"/><circle className="coin" r="16"/><polygon points="0,-20 20,0 0,20 -20,0"/><text y="1"/></g>
  </svg>
}
