import { useEffect, useEffectEvent, useRef, useState, type PointerEvent } from 'react'
import { GripVertical } from 'lucide-react'

type Drag = { from:number; to:number; y:number; id:number; origin:number; offset:number; row:HTMLElement; rows:HTMLElement[] }

function paint(d:Drag){
  const {rows,row,from}=d
  const dy=d.y-d.origin+window.scrollY-d.offset
  // offsetTop is unaffected by transforms. Keep the placeholder in normal flow.
  const middle=row.offsetTop+row.offsetHeight/2+dy
  const to=rows.reduce((best,current,i)=>Math.abs(middle-current.offsetTop-current.offsetHeight/2) <
    Math.abs(middle-rows[best].offsetTop-rows[best].offsetHeight/2)?i:best,from)
  const distance=rows.length<2?0:rows[1].offsetTop-rows[0].offsetTop
  rows.forEach((other,index)=>{
    const shift=index===from?dy:index>from&&index<=to?-distance:index<from&&index>=to?distance:0
    other.style.transform='translateY('+shift+'px)'
  })
  d.to=to
}

export function RuleHandle({index,length,move,label}:{index:number;length:number;move:(from:number,to:number)=>void;label?:string}){
  const drag=useRef<Drag|null>(null)
  const [active,setActive]=useState(false)
  function finish(commit:boolean){
    const d=drag.current
    if(!d)return
    drag.current=null
    d.rows.forEach(r=>{r.style.transform=''})
    d.row.classList.remove('dragging')
    setActive(false)
    if(commit&&d.from!==d.to)move(d.from,d.to)
  }
  const cancelDrag=useEffectEvent(()=>finish(false))
  useEffect(()=>{
    if(!active)return
    let raf=0
    const frame=()=>{
      const d=drag.current
      if(!d)return
      const speed=d.y<45?-9:d.y>innerHeight-45?9:0
      if(speed){window.scrollBy(0,speed);paint(d)}
      raf=requestAnimationFrame(frame)
    }
    const cancel=()=>cancelDrag()
    const escape=(e:KeyboardEvent)=>{if(e.key==='Escape')cancel()}
    frame()
    window.addEventListener('blur',cancel)
    window.addEventListener('keydown',escape)
    return ()=>{
      cancelAnimationFrame(raf)
      window.removeEventListener('blur',cancel)
      window.removeEventListener('keydown',escape)
    }
  },[active])
  function begin(e:PointerEvent<HTMLButtonElement>){
    if(!e.isPrimary||e.button!==0||length<2)return
    const row=e.currentTarget.closest<HTMLElement>('.rule')!
    const rows=Array.from(row.parentElement!.querySelectorAll<HTMLElement>('.rule'))
    e.currentTarget.setPointerCapture(e.pointerId)
    row.classList.add('dragging')
    drag.current={from:index,to:index,id:e.pointerId,y:e.clientY,origin:e.clientY,offset:window.scrollY,row,rows}
    setActive(true)
  }
  return <button type="button" className="grip-rule" title={label ?? 'Переместить правило '+(index+1)} aria-label={label ?? 'Переместить правило '+(index+1)} aria-keyshortcuts="ArrowUp ArrowDown Home End"
    disabled={length<2}
    onPointerDown={begin}
    onPointerMove={e=>{const d=drag.current;if(d?.id===e.pointerId){d.y=e.clientY;paint(d)}}}
    onPointerUp={e=>{if(drag.current?.id===e.pointerId){drag.current.y=e.clientY;paint(drag.current);finish(true)}}}
    onPointerCancel={()=>finish(false)} onLostPointerCapture={()=>finish(false)}
    onKeyDown={e=>{
      if(active)return
      const dest={ArrowUp:index-1,ArrowDown:index+1,Home:0,End:length-1}[e.key]
      if(dest===undefined)return
      e.preventDefault()
      if(dest>=0&&dest<length&&dest!==index)move(index,dest)
    }}><GripVertical/></button>
}
