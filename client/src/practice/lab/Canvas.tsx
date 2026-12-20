import { useMemo, useState, type CSSProperties, type PointerEvent } from 'react'
import { Inbox, Database, Workflow, Mail, Boxes, LocateFixed } from 'lucide-react'
import { Packets, type Playback } from './Packets'
import { type Layout, type Edge, type Id, type Trace } from './model'

const icons = {source:Boxes,broker:Inbox,handler:Workflow,ledger:Database,mail:Mail}
type Props = { layout:Layout; playback?:Playback; edges: Edge[]; event?:Trace; sandboxLocale?:'ru'|'en'; setEdges:(edges:Edge[])=>void }
export function Canvas({layout,edges,event,setEdges,playback,sandboxLocale}:Props) {
  const {mission,positions,nodes,names}=layout
  const assembly=mission.id==='assembly'
  const sandbox=mission.id==='sandbox'
  const ru=sandboxLocale!=='en'
  const [present,setPresent]=useState<string[]>([])
  const ids=assembly?present:Object.keys(nodes)
  const ports=mission.ports
  const output=(i:number)=>edges.find(e=>e.from===ports[i].from&&e.port===ports[i].port)
  const titles=mission.ports.map(p=>p.title)
  const vertical=mission.ports.map(p=>p.y)
  const [moved,move] = useState<Record<Id,number[]>>({})
  const pos=useMemo(()=>({...positions,...moved}),[positions,moved])
  const [drag,start] = useState<{id:Id;x:number;y:number}>()
  const [selection,setSelection] = useState<string>()
  const port=ports.findIndex(p=>p.from+'.'+p.port===selection)
  const select=(index?:number)=>setSelection(index==null?undefined:ports[index].from+'.'+ports[index].port)
  function point(e:PointerEvent<HTMLElement>) {
    const r = e.currentTarget.closest('.board')!.getBoundingClientRect()
    return [(e.clientX-r.left)*840/r.width,(e.clientY-r.top)*420/r.height]
  }
  function shifted(id:Id,x:number,y:number) {
    move({...moved,[id]:[Math.min(695,Math.max(12,x)),Math.min(315,Math.max(8,y))]})
  }
  function connect(i:number,to:Id) {
    const rest=edges.filter(e=>e!==output(i))
    setEdges(to?[...rest,{from:ports[i].from,port:ports[i].port,to}]:rest)
    select(undefined)
  }
  return <>
    {assembly&&<div className="palette" role="group" aria-label={ru?'Компоненты':'Components'}>
      {mission.nodes.map(n=><button type="button" key={n.id} data-node-id={n.id} aria-pressed={ids.includes(n.id)} onClick={()=>{
        select(undefined)
        const remove=ids.includes(n.id)
        setPresent(remove?ids.filter(id=>id!==n.id):[...ids,n.id])
        setEdges(remove?edges.filter(e=>e.from!==n.id&&e.to!==n.id):edges)
      }}>{ids.includes(n.id)?'−':'+'} {n.title}</button>)}
    </div>}
    <div className="boardTop"><span>{sandbox ? (port<0?(ru?"Поток пакетов":"Packet flow"):titles[port]+" → "+(ru?"выберите вход":"choose an input")) : port<0?(ru?'Маршрут операций':'Operation flow'):titles[port]+(ru?' → выберите вход слева на узле':' → choose a node input on the left')}</span>
      <div className="types" role="group" aria-label={ru?'Типы операций':'Packet types'}>
        {mission.types.map(t=><span key={t.id} data-shape={t.shape} style={{'--tone':t.color} as CSSProperties}
          title={t.title}>{t.title}</span>)}
      </div>
      {port>=0 && <button onClick={()=>select(undefined)}>{ru?'Отмена':'Cancel'}</button>}
      <button aria-label={ru?"Расположение узлов":"Reset node positions"} title={ru?"Расположение узлов":"Reset node positions"} onClick={()=>move({})}><LocateFixed size={16}/></button>
    </div>
    <div className="scroll"><div className="board" onPointerMove={e=>{
      if(!drag)return
      const [x,y]=point(e)
      shifted(drag.id,x-drag.x,y-drag.y)
    }} onLostPointerCapture={()=>start(undefined)}>
      <svg viewBox="0 0 840 420" aria-hidden>
        {edges.map(({from,to,port:p})=>{
          const i=ports.findIndex(q=>q.from===from&&q.port===p)
          if(i<0||!pos[from]||!pos[to])return null
          const x=pos[from][0]+135, y=pos[from][1]+vertical[i], a=pos[to][0], b=pos[to][1]+50
          const back=a<x
          const bend=Math.min(401,Math.max(y,b)+117)
          const d=back?`M${x} ${y} C${x+59} ${y} ${x+44} ${bend} ${x-10} ${bend} L${a+10} ${bend} C${a-40} ${bend} ${a-53} ${b} ${a} ${b}`:`M${x} ${y} C${x+(a-x)*.52} ${y} ${a-(a-x)*.52} ${b} ${a} ${b}`
          const active=event?.from===from&&event.to===to&&event.port===p
          return <g key={i} className={active||port===i?'lit':mission.ports[i].kind==='ack'?'ack':''}>
            <path data-wire={from+"."+p} d={d}/><text x={(x+a)/2} y={back?bend-10:(y+b)/2-11}>{titles[i]}</text>
          </g>
        })}
      </svg>
      {sandbox&&ids.length===0&&<div className="sandbox-empty-board">{ru?'Добавьте первый блок из панели компонентов.':'Add your first block from the components panel.'}</div>}
      {ids.map(id=>{
        const {icon,role,color,title}=nodes[id]
        const Icon=icons[icon as keyof typeof icons]??Boxes, [x,y]=pos[id]
        const subtitle=title.match(/^(.+) (\(.+\))$/)
        return <div key={id} className={'node '+role+(event?.to===id?' on':'')} style={{left:x/8.4+'%',top:y/4.2+'%','--color':color} as CSSProperties}>
          <button className="grip" aria-label={(ru?'Переместить: ':'Move: ')+names[id]} onKeyDown={e=>{
            const d={ArrowLeft:[-10,0],ArrowRight:[10,0],ArrowUp:[0,-10],ArrowDown:[0,10]}[e.key]
            if(d){e.preventDefault();shifted(id,x+d[0],y+d[1])}
          }} onPointerDown={e=>{
            const [a,b]=point(e)
            e.currentTarget.setPointerCapture(e.pointerId);start({id,x:a-x,y:b-y})
          }}>
            <Icon size={23}/>{subtitle?<span>{subtitle[1]} <small>{subtitle[2]}</small></span>:title}
          </button>
          {nodes[id].input&&<button className="port input" disabled={port<0||ports[port].from===id} aria-label={(ru?'Вход: ':'Input: ')+names[id]} onClick={()=>port>=0&&connect(port,id)}/>}
          {mission.ports.map((edge,i)=>edge.from===id?<button key={i} className="port" aria-label={(ru?'Выход: ':'Output: ')+titles[i]} aria-pressed={port===i} style={{top:vertical[i]+'%'}} onClick={()=>select(port===i?undefined:i)}/>:null)}
        </div>
      })}
      {playback&&<Packets state={playback} pos={pos}/>}
    </div></div>
    <details open={assembly||sandbox}><summary>{!ru?'Connections':'Соединения'} · {edges.length}</summary><div className="wires">
      {ports.map((edge,i)=>ids.includes(edge.from)&&<label key={i}>{names[edge.from]} · {titles[i]} → <select aria-label={sandbox?names[edge.from]+' · '+titles[i]:titles[i]} value={output(i)?.to??''} onChange={e=>connect(i,e.target.value as Id)}>
        {(assembly||sandbox)&&<option value="">{ru?'Не подключено':'Not connected'}</option>}
        {ids.filter(id=>nodes[id].input&&id!==edge.from).map(id=><option key={id} value={id}>{names[id]}</option>)}
      </select></label>)}
    </div></details>
  </>
}
