import {useEffect, useId, useRef, useState} from 'react'
import type {ReactNode} from 'react'
export function ContextHelp({label, children}:{label:string; children:ReactNode}){
  const id=useId(), [open,setOpen]=useState(false), wrapper=useRef<HTMLSpanElement>(null), trigger=useRef<HTMLButtonElement>(null)
  useEffect(()=>{if(!open)return
    const outside=(e:PointerEvent)=>{if(!wrapper.current?.contains(e.target as Node)) setOpen(false)}
    const escape=(e:KeyboardEvent)=>{if(e.key==='Escape' && wrapper.current?.contains(document.activeElement)){e.stopPropagation();setOpen(false);trigger.current?.focus()}}
    document.addEventListener('pointerdown',outside);document.addEventListener('keydown',escape,true)
    return ()=>{document.removeEventListener('pointerdown',outside);document.removeEventListener('keydown',escape,true)}
  },[open])
  return <span className="context-help" ref={wrapper} onBlur={e=>{if(!e.currentTarget.contains(e.relatedTarget))setOpen(false)}}><button ref={trigger} type="button" aria-label={label} aria-expanded={open} aria-controls={id} onClick={()=>setOpen(v=>!v)}><span aria-hidden="true">?</span></button><span id={id} hidden={!open} className="context-help-note">{children}</span></span>
}
