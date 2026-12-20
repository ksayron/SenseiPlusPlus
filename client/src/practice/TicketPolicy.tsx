import { useState } from 'react'
import { Button } from '../components/ui/button'
import { scenarioRequest, starterTicket } from './scenarios'
import './retry-policy.css'

type Trial = {case:string;stock:number;left:number;sales:string[];trace:string[];passed:boolean}
export function TicketPolicy({source,ru,disabled,edit}:{source?:string|null;ru:boolean;disabled:boolean;edit:(source:string)=>void}){
  const [results,setResults]=useState<Trial[]>()
  const [testing,setTesting]=useState(false)
  const [error,setError]=useState(false)
  const policy=(source||starterTicket).split('|')
  const labels=ru?['Чтение остатка','Списание','Фиксация','Повтор request_id']:['Read stock','Decrement stock','Commit','Repeated request_id']
  const actions:Record<string,string>[]=[
    {read:'SELECT seats',lock:'SELECT seats FOR UPDATE'},
    {snapshot:'SET seats = :read − 1',blind:'SET seats = seats − 1',guard:'WHERE seats > 0 · RETURNING'},
    {split:'UPDATE; COMMIT; INSERT',tx:'BEGIN; UPDATE; INSERT; COMMIT'},
    {repeat:ru?'Продать снова':'Sell again',lookup:ru?'Сначала найти бронь':'Look up booking first'}
  ]
  const cases:Record<string,string>=ru?{race:'Два покупателя',rollback:'Сбой до записи брони',timeout:'Потеря ответа'}:{race:'Concurrent buyers',rollback:'Failure before insert',timeout:'Lost response'}
  async function test(){
    setTesting(true);setError(false)
    try{
      setResults(await scenarioRequest<Trial[]>('/ticket-policy/try',{method:'POST',body:JSON.stringify({source:policy.join('|')})}))
    }catch{setError(true)}finally{setTesting(false)}
  }
  return <section className="retry-policy">
    <div>
      <h3>{ru?'Транзакция продажи':'Sale transaction'}</h3>
      <p>{ru?'Остаток проверяется перед списанием. FOR UPDATE держит блокировку до COMMIT. Условное списание уменьшает остаток на 1 и прекращает продажу, если не обновлена ни одна строка.':'Check stock before decrementing. FOR UPDATE holds a lock until commit. A guarded decrement subtracts one and stops the sale when no row changes.'}</p>
      {labels.map((label,i)=><label key={i}>{label}
        <select value={policy[i]} disabled={disabled||testing} onChange={event=>{
          const next=[...policy];next[i]=event.target.value;edit(next.join('|'));setResults(undefined);setError(false)
        }}>{Object.entries(actions[i]).map(([id,title])=><option key={id} value={id}>{title}</option>)}</select>
      </label>)}
      <Button variant="outline" disabled={disabled||testing} onClick={test}>{ru?'Проверить без оценки':'Test without grading'}</Button>
      {error&&<p role="alert">{ru?'Не удалось проверить. Повторите попытку.':'Test failed to load. Please retry.'}</p>}
    </div>
    <div aria-live="polite" aria-busy={testing}>
      <h3>{ru?'Журнал транзакций':'Transaction log'} {results&&results.filter(t=>t.passed).length+' / '+results.length}</h3>
      {!results&&<p>{ru?'Запустите проверку, чтобы увидеть шаги покупателей A и B.':'Test to see how buyers A and B interleave.'}</p>}
      {results?.map(t=><div key={t.case} className="retry-trace">
        <strong>{t.passed?'✓':'×'} {cases[t.case]}</strong>
        <p>{ru?'Места':'Seats'}: {t.stock} → {t.left} · {ru?'Брони':'Bookings'}: {t.sales.join(', ')||'—'}</p>
        <code>{t.trace.join(' · ')}</code>
      </div>)}
    </div>
  </section>
}
