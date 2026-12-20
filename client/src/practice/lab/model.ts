import { localMission } from './missionCopy'
import { labFetch } from './transport'
// Public simulation contract. Answers contain identifiers, never executable rules.
export type Id = string
type Named = {id:Id;title:string}
export type Rule = {condition:Id;action:Id}
export type Edge = {from:Id;port:Id;to:Id}
export type Mission = {
  id:Id;revision:number;title:string;brief:string;category:string;caseCount:number;seed:number;total:number
  nodes:(Named & {icon:string;role:string;x:number;y:number;color:string;input:boolean})[]
  ports:(Edge & {title:string;kind:string;y:number})[]
  types:(Named & {shape:'circle'|'diamond';color:string})[]
  conditions:Named[]; actions:(Named & {kind:string})[]; rules:Rule[]
}
export type Trace = {operationType:Id;port:string;tick:number;id:string;delivery:string;from:Id;to:Id;kind:string;rule:number;detail:string}
export type Result = {passed:boolean;seed:number;correct:number;duplicates:string[];lost:string[];wrong:string[];events:Trace[];cases:{seed:number;passed:boolean;correct:number}[]}
export type Solution = {edges:Edge[];rules:Rule[]}

const titles=(items:Named[])=>Object.fromEntries(items.map(item=>[item.id,item.title]))
export function describe(mission:Mission){
  const byRole=(role:string)=>{
    const node=mission.nodes.find(n=>n.role===role)
    if(!node&&mission.id==='sandbox')return ''
    if(!node)throw Error('Unknown topology')
    return node.id
  }
  return {
    mission, broker:byRole('broker'), handler:byRole('handler'),
    names:titles(mission.nodes),conditions:titles(mission.conditions),actions:titles(mission.actions),
    nodes:Object.fromEntries(mission.nodes.map(n=>[n.id,n])),
    positions:Object.fromEntries(mission.nodes.map(n=>[n.id,[n.x,n.y]])),
    starter:{
      edges:mission.ports.filter(p=>p.to).map(({from,port,to})=>({from,port,to})),
      rules:mission.rules.map((rule,id)=>({...rule,id})),
    },
  }
}
export type Layout=ReturnType<typeof describe>

export async function loadMission(standalone:boolean,assembly=false,ru=true){
  const id=standalone ? new URLSearchParams(location.search).get('mission') : null
  const response=await labFetch(standalone,assembly?'/assembly/mission':id?'/mission?id='+encodeURIComponent(id):'/mission',{cache:'no-store'})
  if(!response.ok)throw Error('Mission unavailable')
  return describe(localMission(await response.json(),ru))
}

