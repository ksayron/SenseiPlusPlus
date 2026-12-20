import { useState } from 'react'
import { ArrowDown, ArrowUp, GripVertical } from 'lucide-react'
import { Button } from '../components/ui/button'
import './procedure.css'

type Option = { id: string; text: string }
type Props = { options: Option[]; source?: string | null; disabled: boolean; edit: (order:string) => void; ru: boolean }

// Shared by learner and staff preview. The input contains no dependencies or grading rules.
export function ProcedureBoard({options, source, disabled, edit, ru}: Props) {
  const [drag, setDrag] = useState<number | null>(null)
  const ids = source?.split(',') ?? options.map(x=>x.id)
  function move(from: number, to: number) {
    if (disabled || to < 0 || to >= ids.length || from === to) return
    const order = [...ids]
    order.splice(to, 0, ...order.splice(from,1))
    edit(order.join(','))
  }
  return <ol className="procedure-board" aria-label={ru ? 'Порядок действий' : 'Action order'}>
    {ids.map((id,i)=>{
      const text = options.find(x => x.id === id)?.text
      return <li key={id} draggable={!disabled}
        onDragStart={event=>{ event.dataTransfer.setData('text/plain',id); setDrag(i) }}
        onDragOver={event=>{if (drag !== null) event.preventDefault()}}
        onDragEnd={()=>setDrag(null)}
        onDrop={event=>{event.preventDefault(); if(drag !== null) move(drag,i); setDrag(null)}}>
        <GripVertical size={16} aria-hidden/><span>{i+1}</span><strong>{text}</strong>
        <Button type="button" size="icon" variant="outline" aria-label={(ru?'Выше: ':'Move up: ')+text} disabled={disabled || !i} onClick={()=>move(i,i-1)}><ArrowUp/></Button>
        <Button type="button" size="icon" variant="outline" aria-label={(ru?'Ниже: ':'Move down: ')+text} disabled={disabled || i===ids.length-1} onClick={()=>move(i,i+1)}><ArrowDown/></Button>
      </li>
    })}
  </ol>
}
