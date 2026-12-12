// Source-owned Card composition for the shadcn/ui base-nova component set (MIT).
import type { ComponentProps } from 'react'
import { cn } from 'cn'
export function Card({className,...props}:ComponentProps<'div'>){return <div data-slot="card" className={cn('bg-card text-card-foreground flex flex-col rounded-xl border border-border',className)} {...props}/>}
export function CardHeader(props:ComponentProps<'header'>){return <header data-slot="card-header" {...props}/>}
export function CardContent(props:ComponentProps<'div'>){return <div data-slot="card-content" {...props}/>}
export function CardFooter(props:ComponentProps<'footer'>){return <footer data-slot="card-footer" {...props}/>}
