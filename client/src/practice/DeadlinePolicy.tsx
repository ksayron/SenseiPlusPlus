import { useState } from 'react'
import { Button } from '../components/ui/button'
import { scenarioRequest, starterDeadline } from './scenarios'
import './retry-policy.css'

type Trial = {case:string;trace:string[];passed:boolean}
export function DeadlinePolicy({source,ru,disabled,edit}:{source?:string|null;ru:boolean;disabled:boolean;edit:(source:string)=>void}){
  const [results,setResults]=useState<Trial[]>()
  const [testing,setTesting]=useState(false)
  const [error,setError]=useState(false)
  const policy=(source||starterDeadline).split('|')
  const labels=ru?['Передача бюджета','Резерв ответа','Отмена клиента']:['Budget propagation','Return reserve','Caller cancellation']
  const actions:Record<string,string>[]=[
    {reset:ru?'Полный на каждом узле':'Reset per hop',freeze:ru?'Остаток до очереди':'Remaining before queue',absolute:ru?'Общий срок':'Shared deadline',relative:ru?'Остаток после каждого этапа':'Remaining after each step'},
    {'0':'0 ms','20':'20 ms','40':'40 ms'},
    {local:ru?'Только шлюз':'Gateway only',chain:ru?'Вся цепочка':'Entire chain'}
  ]
  const cases:Record<string,string>=ru?{tight:'На границе',busy:'Очередь в час пик',cancel:'Клиент ушёл на 70 мс'}:{tight:'Exact boundary',busy:'Peak queue',cancel:'Caller left at 70 ms'}
  async function test(){
    setTesting(true);setError(false)
    try{
      setResults(await scenarioRequest<Trial[]>('/deadline-policy/try',{method:'POST',body:JSON.stringify({source:policy.join('|')})}))
    }catch{setError(true)}finally{setTesting(false)}
  }
  return <section className="retry-policy">
    <div>
      <h3>{ru?'Шлюз → Поиск → Расчёт':'Gateway → Search → Solver'}</h3>
      <p>{ru?'Часы синхронны. Если расчёт не успел к своему лимиту, вместо него возвращается маршрут из кэша.':'Clocks are synchronized. If the solver hits its limit, it returns a cached route instead.'}</p>
      {labels.map((label,i)=><label key={i}>{label}
        <select value={policy[i]} disabled={disabled||testing} onChange={event=>{
          const next=[...policy];next[i]=event.target.value;edit(next.join('|'));setResults(undefined);setError(false)
        }}>{Object.entries(actions[i]).map(([id,title])=><option key={id} value={id}>{title}</option>)}</select>
      </label>)}
      <Button variant="outline" disabled={disabled||testing} onClick={test}>{ru?'Проверить без оценки':'Test without grading'}</Button>
      {error&&<p role="alert">{ru?'Не удалось проверить. Повторите попытку.':'Test failed to load. Please retry.'}</p>}
    </div>
    <div aria-live="polite" aria-busy={testing}>
      <h3>{ru?'Трасса':'Timeline'} {results&&results.filter(t=>t.passed).length+' / '+results.length}</h3>
      <p>{ru?'D — срок ответа. Waste — работа после отмены или последнего момента отправки. Нужно 0 мс.':'D is the reply deadline. Waste is work past cancellation or the last dispatch time. Target: 0 ms.'}</p>
      {results?.map(t=><details open={!t.passed} key={t.case} className="retry-trace">
        <summary>{t.passed?'✓':'×'} {cases[t.case]}</summary>
        {t.trace.map((line,i)=><code key={i}>{line}</code>)}
      </details>)}
    </div>
  </section>
}
