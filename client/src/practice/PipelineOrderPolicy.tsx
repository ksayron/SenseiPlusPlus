import { useState } from 'react'
import { Button } from '../components/ui/button'
import { scenarioRequest, starterPipelineOrder } from './scenarios'
import './retry-policy.css'

type Trial = {case:string;trace:string[];passed:boolean}
export function PipelineOrderPolicy({source,ru,disabled,edit}:{source?:string|null;ru:boolean;disabled:boolean;edit:(source:string)=>void}){
  const [results,setResults]=useState<Trial[]>()
  const [testing,setTesting]=useState(false)
  const [error,setError]=useState(false)
  const policy=(source||starterPipelineOrder).split('|')
  const cases:Record<string,string>={orders:'GET /orders',error:ru?'Сбой endpoint':'Endpoint failure',route:ru?'Сбой маршрутизации':'Routing failure'}
  const labels:Record<string,string>={log:'Log after next()',catch:'UseExceptionHandler',route:'UseRouting',execute:'UseEndpoints',id:'Request-ID'}
  function move(i:number,j:number){
    const next=[...policy];next.splice(j,0,...next.splice(i,1));edit(next.join('|'));setResults(undefined);setError(false)
  }
  async function test(){
    setTesting(true);setError(false)
    try{
      setResults(await scenarioRequest<Trial[]>('/asp-policy/try',{method:'POST',body:JSON.stringify({source:policy.join('|')})}))
    }catch{setError(true)}finally{setTesting(false)}
  }
  return <section className="retry-policy">
    <div>
      <h3>Program.cs</h3>
      <p>{ru?'Endpoint завершает найденный маршрут. Если никто не ответил, вернётся 404. Перед выполнением endpoint назначьте Request-ID.':'Matched endpoints stop the chain. No response means 404. Assign Request-ID before executing an endpoint.'}</p>
      {policy.map((item,i)=><div key={item} className="my-2 flex flex-wrap items-center gap-1">
        <span className="mr-auto text-sm">{i+1}. {labels[item]}</span>
        {[-1,1].map(d=><Button key={d} variant="outline" aria-label={labels[item]+(d<0?(ru?' вверх':' up'):(ru?' вниз':' down'))} disabled={disabled||testing||!policy[i+d]} onClick={()=>move(i,i+d)}>{d<0?'↑':'↓'}</Button>)}
      </div>)}
      <Button variant="outline" disabled={disabled||testing} onClick={test}>{ru?'Проверить без оценки':'Test without grading'}</Button>
      {error&&<p role="alert">{ru?'Не удалось проверить. Повторите попытку.':'Test failed to load. Please retry.'}</p>}
    </div>
    <div aria-live="polite" aria-busy={testing}>
      <h3>{ru?'Запросы':'Requests'} {results&&results.filter(t=>t.passed).length+' / '+results.length}</h3>
      <p>{ru?'HTTP и LOG: факт / цель. 0 — нет результата.':'HTTP and LOG: actual / target. 0 means no result.'}</p>
      {results?.map(t=><details open={!t.passed} key={t.case} className="retry-trace">
        <summary>{t.passed?'✓':'×'} {cases[t.case]}</summary>
        {t.trace.map((line,i)=><code key={i}>{line}</code>)}
      </details>)}
    </div>
  </section>
}
