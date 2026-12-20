import { useState } from 'react'
import { Button } from '../components/ui/button'
import { scenarioRequest, starterVolume } from './scenarios'
import './retry-policy.css'

type Trial = {case:string;trace:string[];passed:boolean}
export function VolumePolicy({source,ru,disabled,edit}:{source?:string|null;ru:boolean;disabled:boolean;edit:(source:string)=>void}){
  const [results,setResults]=useState<Trial[]>()
  const [testing,setTesting]=useState(false)
  const [error,setError]=useState(false)
  const policy=(source||starterVolume).split('|')
  const labels=ru?['Хранилище','Точка монтирования','Настройки']:['Storage','Mount target','Configuration']
  const actions:Record<string,string>[]=[
    {layer:ru?'Слой контейнера':'Container layer',named:'volume: orders',host:'bind: /srv/orders',new:ru?'Новый том при замене':'New volume per rollout'},
    {app:'/app',data:'/app/data',tmp:'/app/tmp'},
    {file:'/app/config',env:'ENV'}
  ]
  const cases:Record<string,string>=ru?{recreate:'Замена контейнера',upgrade:'Два обновления образа',config:'Новая настройка, старый образ'}:{recreate:'Recreate container',upgrade:'Two image updates',config:'New setting, same image'}
  async function test(){
    setTesting(true);setError(false)
    try{
      setResults(await scenarioRequest<Trial[]>('/volume-policy/try',{method:'POST',body:JSON.stringify({source:policy.join('|')})}))
    }catch{setError(true)}finally{setTesting(false)}
  }
  return <section className="retry-policy">
    <div>
      <h3>{ru?'Параметры контейнера':'Container settings'}</h3>
      <p>{ru?'orders и /srv/orders используются повторно. Монтирование скрывает содержимое каталога образа. Пустой том при первом подключении копирует это содержимое, bind — нет.':'The orders volume and /srv/orders directory are reused. Mounts hide the original directory. An empty volume copies its contents on first use; a bind mount does not.'}</p>
      {labels.map((label,i)=>i===1&&policy[0]==='layer'?null:<label key={i}>{label}
        <select value={policy[i]} disabled={disabled||testing} onChange={event=>{
          const next=[...policy];next[i]=event.target.value;edit(next.join('|'));setResults(undefined);setError(false)
        }}>{Object.entries(actions[i]).map(([id,title])=><option key={id} value={id}>{title}</option>)}</select>
      </label>)}
      <Button variant="outline" disabled={disabled||testing} onClick={test}>{ru?'Проверить без оценки':'Test without grading'}</Button>
      {error&&<p role="alert">{ru?'Не удалось проверить. Повторите попытку.':'Test failed to load. Please retry.'}</p>}
    </div>
    <div aria-live="polite" aria-busy={testing}>
      <h3>{ru?'Проверки при запуске':'Startup checks'} {results&&results.filter(t=>t.passed).length+' / '+results.length}</h3>
      <p>{ru?'orders и config: факт / ожидание. tmp: число оставшихся временных файлов.':'orders and config: actual / expected. tmp: remaining scratch files.'}</p>
      {results?.map(t=><details open={!t.passed} key={t.case} className="retry-trace">
        <summary>{t.passed?'✓':'×'} {cases[t.case]}</summary>
        {t.trace.map((line,i)=><code key={i}>{line}</code>)}
      </details>)}
    </div>
  </section>
}
