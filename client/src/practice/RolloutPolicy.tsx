import { useState } from 'react'
import { Button } from '../components/ui/button'
import { scenarioRequest, starterRollout } from './scenarios'
import './retry-policy.css'

type Trial = {case:string;trace:string[];passed:boolean}
export function RolloutPolicy({source,ru,disabled,edit}:{source?:string|null;ru:boolean;disabled:boolean;edit:(source:string)=>void}){
  const [results,setResults]=useState<Trial[]>()
  const [testing,setTesting]=useState(false)
  const [error,setError]=useState(false)
  const policy=(source||starterRollout).split('|')
  const labels=ru?['Готовность для Service','maxSurge','maxUnavailable']:['Service readiness','maxSurge','maxUnavailable']
  const actions:Record<string,string>[]=[
    {live:'/live · 1 s',ready:'/ready · '+(ru?'каталог':'catalog'),delay:ru?'Таймер · 3 с':'Timer · 3 s'},
    {'0':'0','1':'1','2':'2'},
    {'0':'0','1':'1','2':'2'}
  ]
  const cases:Record<string,string>=ru?{warm:'Быстрый старт · 1/1/1 с',cold:'Холодный старт · 5/5/5 с',mixed:'Разный прогрев · 4/1/3 с'}:{warm:'Warm · 1/1/1 s',cold:'Cold · 5/5/5 s',mixed:'Mixed · 4/1/3 s'}
  async function test(){
    setTesting(true);setError(false)
    try{
      setResults(await scenarioRequest<Trial[]>('/rollout-policy/try',{method:'POST',body:JSON.stringify({source:policy.join('|')})}))
    }catch{setError(true)}finally{setTesting(false)}
  }
  return <section className="retry-policy">
    <div>
      <h3>RollingUpdate</h3>
      <p>{ru?'maxSurge разрешает дополнительные поды, maxUnavailable — временный дефицит готовых. В модели контроллер раз в секунду заполняет свободные места и сразу удаляет старые поды по сигналу готовности.':'maxSurge allows extra pods; maxUnavailable allows a temporary readiness deficit. Each second the model fills available slots and retires old pods immediately based on readiness.'}</p>
      {labels.map((label,i)=><label key={i}>{label}
        <select value={policy[i]} disabled={disabled||testing} onChange={event=>{
          const next=[...policy];next[i]=event.target.value;edit(next.join('|'));setResults(undefined);setError(false)
        }}>{Object.entries(actions[i]).map(([id,title])=><option key={id} value={id}>{title}</option>)}</select>
      </label>)}
      <Button variant="outline" disabled={disabled||testing} onClick={test}>{ru?'Проверить без оценки':'Test without grading'}</Button>
      {error&&<p role="alert">{ru?'Не удалось проверить. Повторите попытку.':'Test failed to load. Please retry.'}</p>}
    </div>
    <div aria-live="polite" aria-busy={testing}>
      <h3>{ru?'Смена реплик':'Replica transitions'} {results&&results.filter(t=>t.passed).length+' / '+results.length}</h3>
      <p>{ru?'v2: прогрето / запущено. OK и 503: успешные и неуспешные запросы за секунду.':'v2: warm / started. OK and 503: successful and failed requests in that second.'}</p>
      {results?.map(t=><details open={!t.passed} key={t.case} className="retry-trace">
        <summary>{t.passed?'✓':'×'} {cases[t.case]}</summary>
        {t.trace.map((line,i)=><code key={i}>{line}</code>)}
      </details>)}
    </div>
  </section>
}
