import { useState } from 'react'
import { Button } from '../components/ui/button'
import { scenarioRequest, starterPolicy } from './scenarios'
import './retry-policy.css'

type Trial = {seconds:number;initial:string;trace:string[];bookings:number;passed:boolean}
export function RetryPolicy({source,ru,disabled,edit}:{source?:string|null;ru:boolean;disabled:boolean;edit:(source:string)=>void}){
  const [results,setResults]=useState<Trial[]>()
  const [testing,setTesting]=useState(false)
  const [error,setError]=useState(false)
  const policy=(source||starterPolicy).split('|')
  const labels=ru?['Тайм-аут · до 10 минут','Тайм-аут · 10 минут и позже','Статус: pending','Статус: confirmed','Статус: absent']:['Timeout · under 10 minutes','Timeout · 10 minutes or later','Status: pending','Status: confirmed','Status: absent']
  const actions={same:'POST · K1',new:'POST · K2',get:'GET · /status/42',return:ru?'Вернуть бронь':'Return booking',stop:ru?'Остановиться':'Stop'}
  async function test(){
    setTesting(true);setError(false)
    try{
      setResults(await scenarioRequest<Trial[]>('/http-policy/try',{method:'POST',body:JSON.stringify({source:policy.join('|')})}))
    }catch{setError(true)}finally{setTesting(false)}
  }
  return <section className="retry-policy">
    <div>
      <h3>{ru?'Обработчик тайм-аута':'Timeout handler'}</h3>
      <p>{ru?'K1 — исходный ключ, K2 — новый. 200/201 возвращают бронь, 202 означает pending.':'K1 is the original key, K2 is new. 200/201 return a booking; 202 means pending.'}</p>
      {labels.map((label,i)=><label key={i}>{label}
        <select value={policy[i]} disabled={disabled||testing} onChange={event=>{
          const next=[...policy];next[i]=event.target.value;edit(next.join('|'));setResults(undefined);setError(false)
        }}>{Object.entries(actions).map(([id,title])=><option key={id} value={id}>{title}</option>)}</select>
      </label>)}
      <Button variant="outline" disabled={disabled||testing} onClick={test}>{ru?'Проверить без оценки':'Test without grading'}</Button>
      {error&&<p role="alert">{ru?'Не удалось проверить. Повторите попытку.':'Test failed to load. Please retry.'}</p>}
    </div>
    <div aria-live="polite" aria-busy={testing}>
      <h3>{ru?'Журнал запросов':'Request log'} {results&&results.filter(t=>t.passed).length+' / '+results.length}</h3>
      {!results&&<p>{ru?'Запустите текущий обработчик. Сравните потерю ответа с потерей самого запроса.':'Run the handler and compare losing the response with losing the request.'}</p>}
      {results?.map(t=><div key={t.seconds+t.initial} className="retry-trace">
        <strong>{t.passed?'✓':'×'} {t.seconds/60} min · {t.initial} · {ru?'Броней':'Bookings'}: {t.bookings}</strong>
        <code>{t.trace.join(' · ')}</code>
      </div>)}
    </div>
  </section>
}
