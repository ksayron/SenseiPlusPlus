import { describe, expect, it } from 'vitest'
import type { Edge } from './model'
import { sandboxLayout, simulateSandbox, type Block, type Packet } from './sandboxEngine'

const nodes: Block[] = [
  { id: 'source-1', role:'source', x:0, y:0, rules:[] },
  { id: 'broker-2', role:'broker', x:0, y:0, rules:[] },
  { id: 'handler-3', role:'handler', x:0, y:0, rules:[{condition:'notice',action:'alternate'},{condition:'always',action:'forward'}] },
  { id: 'mail-4', role:'mail', x:0, y:0, rules:[] },
  { id: 'ledger-5', role:'ledger', x:0, y:0, rules:[] },
]
const wiring: Edge[] = [
  { from:'source-1', port:'publish', to:'broker-2' },
  { from:'broker-2', port:'delivery', to:'handler-3' },
  { from:'handler-3', port:'forward', to:'ledger-5' },
  { from:'handler-3', port:'alternate', to:'mail-4' },
]
const packets: Packet[] = [{ id:'#1',type:'credit' },{ id:'#2',type:'notice' }]
describe('local sandbox',()=>{
  it('starts entirely blank and does not require broker or handler',()=>{
    expect(sandboxLayout([],false).mission.nodes).toEqual([])
    const result=simulateSandbox([nodes[0],nodes[4]],[{from:'source-1',port:'publish',to:'ledger-5'}],'source-1',[packets[0]],false)
    expect(result.correct).toBe(1)
    expect(result.events.map(event=>event.kind)).toEqual(['publish','effect'])
    expect(result.cases).toEqual([])
  })
  it('routes two packet types to distinct sinks based on the first matching rule',()=>{
    const result=simulateSandbox(nodes,wiring,'source-1',packets,false)
    expect(result.correct).toBe(2)
    expect(result.events.filter(event=>event.kind==='effect').map(event=>[event.id,event.to])).toEqual([['#1','ledger-5'],['#2','mail-4']])
    expect(result.events.filter(event=>event.kind==='rule').map(event=>event.rule)).toEqual([1,0])
  })
  it('stops loops and disconnected paths with localized traces',()=>{
    const loop=[...wiring.slice(0,2),{from:'handler-3',port:'forward',to:'broker-2'}]
    const result=simulateSandbox(nodes,loop,'source-1',packets,true)
    expect(result.lost).toEqual(['#1','#2'])
    const reasons=result.events.filter(event=>event.kind==='disconnect')
    expect(reasons[0].detail).toContain('цикл')
    expect(reasons[1].detail).toContain('не подключён')
  })
  it('does not apply later rules after a matching drop',()=>{
    const dropping=nodes.map(node=>node.role==='handler'?{...node,rules:[{condition:'always',action:'drop'},...node.rules]}:node)
    const result=simulateSandbox(dropping,wiring,'source-1',packets,false)
    expect(result.events.filter(event=>event.kind==='ignored')).toHaveLength(2)
    expect(result.correct).toBe(0)
  })
})
