import { useState } from 'react'
import { Button } from '../components/ui/button'
import { scenarioRequest, starterTrace } from './scenarios'
import './retry-policy.css'

type Span = {name:string;start:number;duration:number}
type Trial = {items:number;total:number;returned:number;peak:number;spans:Span[];passed:boolean}
const baseline:Span[]=[{name:'cart',start:0,duration:524},{name:'stock',start:12,duration:65},{name:'price',start:12,duration:504}]
export function TracePolicy({source,ru,disabled,edit}:{source?:string|null;ru:boolean;disabled:boolean;edit:(source:string)=>void}){
  const [results,setResults]=useState<Trial[]>()
  const [testing,setTesting]=useState(false)
  const [error,setError]=useState(false)
  const policy=(source||starterTrace).split('|')
  function configure(i:number,value:string){
    const next=[...policy];next[i]=value;edit(next.join('|'));setResults(undefined);setError(false)
  }
  async function test(){
    setTesting(true);setError(false)
    try{
      setResults(await scenarioRequest<Trial[]>('/trace-policy/try',{method:'POST',body:JSON.stringify({source:policy.join('|')})}))
    }catch{setError(true)}finally{setTesting(false)}
  }
  function bar(s:Span,total:number){
    return <span aria-hidden="true" style={{display:'block',height:6,background:'var(--muted)',borderRadius:3}}>
      <span style={{display:'block',background:'var(--primary)',height:'100%',borderRadius:3,marginLeft:s.start/total*100+'%',width:s.duration/total*100+'%'}}/>
    </span>
  }
  return <section className="retry-policy">
    <div>
      <h3>{ru?'До изменений · 12 товаров':'Original · 12 items'}</h3>
      <p>{ru?'Выберите вызов для настройки. Настройки действуют только на него.':'Select a span. Only its settings change.'}</p>
      {baseline.map(s=><Button key={s.name} variant={policy[0]===s.name?'secondary':'outline'} aria-pressed={policy[0]===s.name} disabled={disabled||testing} className="my-1 block h-auto w-full text-left" onClick={()=>configure(0,s.name)}>
        {s.name} · {s.start}–{s.start+s.duration} ms {bar(s,524)}
      </Button>)}
      <p>{ru?'cart: 12 мс подготовки + ожидание обеих ветвей + 8 мс сборки. stock: 1 запрос. price: 12 × SELECT по 42 мс.':'cart: 12 ms prep + wait for both branches + 8 ms assembly. stock: one call. price: 12 × 42 ms SELECT.'}</p>
      {policy[0]==='price'&&<p>{ru?'SELECT: 38–46 мс + 2 мс на товар. Каждая пачка занимает одно соединение.':'SELECT: 38–46 ms + 2 ms per item. Each batch holds one connection.'}</p>}
      {[[1,4,8,16],[1,2,4],[50,90,200]].map((values,i)=>i<2&&policy[0]!=='price'?null:<label key={i}>
        {(ru?['Размер пачки','Параллелизм','Таймаут вызова, мс']:['Batch size','Parallelism','Per-call timeout, ms'])[i]}
        <select value={policy[i+1]} disabled={disabled||testing} onChange={event=>configure(i+1,event.target.value)}>
          {values.map(n=><option key={n}>{n}</option>)}
        </select>
      </label>)}
      <Button variant="outline" disabled={disabled||testing} onClick={test}>{ru?'Проверить без оценки':'Test without grading'}</Button>
      {error&&<p role="alert">{ru?'Не удалось проверить. Повторите попытку.':'Test failed to load. Please retry.'}</p>}
    </div>
    <div aria-live="polite" aria-busy={testing}>
      <h3>{ru?'После изменений':'After changes'} {results&&results.filter(t=>t.passed).length+' / '+results.length}</h3>
      {!results&&<p>{ru?'Проверьте решение на корзинах из 12, 32 и 1 товара.':'Test with 12, 32 and 1 item.'}</p>}
      {results?.map(t=><div key={t.items} className="retry-trace">
        <strong>{t.passed?'✓':'×'} {t.total}/180 ms · {ru?'Позиций':'Items'} {t.returned}/{t.items} · DB {t.peak}/2</strong>
        {t.spans.slice(0,3).map(s=><div key={s.name}>{s.name} · {s.duration} ms {bar(s,t.total)}</div>)}
        <details><summary>DB · {t.spans.length-3} × SELECT</summary>
          {t.spans.slice(3).map((s,i)=><div key={i}>{s.name} · {s.start}–{s.start+s.duration} ms {bar(s,t.total)}</div>)}
        </details>
      </div>)}
    </div>
  </section>
}