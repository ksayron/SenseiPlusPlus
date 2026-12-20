import { useState } from 'react'
import { Button } from '../components/ui/button'
import { scenarioRequest, starterPrice } from './scenarios'
import './retry-policy.css'

type Trial = {case:string;reads:number;stale:number;trace:string[];passed:boolean}
export function PricePolicy({source,ru,disabled,edit}:{source?:string|null;ru:boolean;disabled:boolean;edit:(source:string)=>void}){
  const [results,setResults]=useState<Trial[]>()
  const [testing,setTesting]=useState(false)
  const [error,setError]=useState(false)
  const policy=(source||starterPrice).split('|')
  const labels=ru?['TTL цены','При событии','Контроль версии']:['Price TTL','On event','Version check']
  const actions:Record<string,string>[]=[
    {'1':'1 s','5':'5 s','60':'60 s'},
    {none:ru?'Игнорировать':'Ignore',delete:'DEL',refresh:ru?'SET из события':'SET event value'},
    {blind:ru?'Без проверки':'Unchecked',current:ru?'По версии в ключе':'Cached version',fence:ru?'По отдельной версии':'Separate watermark'}
  ]
  const cases:Record<string,string>=ru?{hot:'Чтение каждую секунду',fill:'Запоздалый SET',lost:'Потерянное событие'}:{hot:'One read per second',fill:'Late cache fill',lost:'Lost event'}
  async function test(){
    setTesting(true);setError(false)
    try{
      setResults(await scenarioRequest<Trial[]>('/price-policy/try',{method:'POST',body:JSON.stringify({source:policy.join('|')})}))
    }catch{setError(true)}finally{setTesting(false)}
  }
  return <section className="retry-policy">
    <div>
      <h3>{ru?'Политика кэша':'Cache policy'}</h3>
      <p>{ru?'Проверка атомарна для событий и записей после чтения БД. Версия в ключе исчезает при DEL и истечении TTL. Отдельная версия сохраняет максимум даже без цены.':'Checks are atomic for events and DB fills. DEL and expiry clear the cached version. A separate watermark retains the highest version even without a price.'}</p>
      {labels.map((label,i)=><label key={i}>{label}
        <select value={policy[i]} disabled={disabled||testing} onChange={event=>{
          const next=[...policy];next[i]=event.target.value;edit(next.join('|'));setResults(undefined);setError(false)
        }}>{Object.entries(actions[i]).map(([id,title])=><option key={id} value={id}>{title}</option>)}</select>
      </label>)}
      <Button variant="outline" disabled={disabled||testing} onClick={test}>{ru?'Проверить без оценки':'Test without grading'}</Button>
      {error&&<p role="alert">{ru?'Не удалось проверить. Повторите попытку.':'Test failed to load. Please retry.'}</p>}
    </div>
    <div aria-live="polite" aria-busy={testing}>
      <h3>{ru?'Цена во времени':'Price timeline'} {results&&results.filter(t=>t.passed).length+' / '+results.length}</h3>
      {!results&&<p>{ru?'Проверьте, когда покупатель увидит новую цену и сколько раз потребуется БД.':'Test how quickly the new price appears and count DB reads.'}</p>}
      {results?.map(t=><div key={t.case} className="retry-trace">
        <strong>{t.passed?'✓':'×'} {cases[t.case]}</strong>
        <p>{ru?'Чтения БД':'DB reads'}: {t.reads}/2 · {ru?'Нарушения свежести':'Freshness violations'}: {t.stale}</p>
        <code>{t.trace.join(' · ')}</code>
      </div>)}
    </div>
  </section>
}
