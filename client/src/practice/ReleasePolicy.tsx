import { useState } from 'react'
import { Button } from '../components/ui/button'
import { scenarioRequest, starterRelease } from './scenarios'
import './retry-policy.css'

type Trial = {case:string;trace:string[];passed:boolean}
export function ReleasePolicy({source,ru,disabled,edit}:{source?:string|null;ru:boolean;disabled:boolean;edit:(source:string)=>void}){
  const [results,setResults]=useState<Trial[]>()
  const [testing,setTesting]=useState(false)
  const [error,setError]=useState(false)
  const policy=(source||starterRelease).split('|')
  const labels=ru?['Артефакт','Условие','Порядок релизов','При сбое smoke']:['Artifact','Gate','Release order','Failed smoke']
  const actions:Record<string,string>[]=[
    {latest:'latest',digest:ru?'Хеш из сборки':'Build digest',run:ru?'Артефакт по ID запуска':'Artifact by run ID'},
    {finished:ru?'Тесты завершены':'Tests finished',green:ru?'Тесты прошли':'Tests passed'},
    {any:ru?'По готовности':'As ready',newer:ru?'Только новее максимума':'Above high-water mark'},
    {always:ru?'Откатывать всегда':'Always revert',owner:ru?'Откатить свой релиз':'Revert if still current',none:ru?'Не откатывать':'Ignore'}
  ]
  const cases:Record<string,string>=ru?{tag:'Смена метки',order:'Запоздавший релиз',late:'Поздняя проверка',current:'Сбой текущего релиза'}:{tag:'Tag changed',order:'Out-of-order deploy',late:'Delayed smoke',current:'Current smoke failed'}
  async function test(){
    setTesting(true);setError(false)
    try{
      setResults(await scenarioRequest<Trial[]>('/release-policy/try',{method:'POST',body:JSON.stringify({source:policy.join('|')})}))
    }catch{setError(true)}finally{setTesting(false)}
  }
  return <section className="retry-policy">
    <div>
      <h3>{ru?'Пайплайн':'Pipeline'}</h3>
      <p>{ru?'ID запуска растёт. Хеш и артефакт запуска неизменны. Максимум — наибольший когда-либо развёрнутый ID, включая откатившиеся релизы. Smoke подтверждает стабильность после публикации.':'Run IDs increase. Build digests and run artifacts are immutable. The high-water mark includes rolled-back releases. Smoke confirms stability after deployment.'}</p>
      {labels.map((label,i)=><label key={i}>{label}
        <select value={policy[i]} disabled={disabled||testing} onChange={event=>{
          const next=[...policy];next[i]=event.target.value;edit(next.join('|'));setResults(undefined);setError(false)
        }}>{Object.entries(actions[i]).map(([id,title])=><option key={id} value={id}>{title}</option>)}</select>
      </label>)}
      <Button variant="outline" disabled={disabled||testing} onClick={test}>{ru?'Проверить без оценки':'Test without grading'}</Button>
      {error&&<p role="alert">{ru?'Не удалось проверить. Повторите попытку.':'Test failed to load. Please retry.'}</p>}
    </div>
    <div aria-live="polite" aria-busy={testing}>
      <h3>{ru?'Журнал релизов':'Release log'} {results&&results.filter(t=>t.passed).length+' / '+results.length}</h3>
      {!results&&<p>{ru?'Запустите тест и сопоставьте TEST и DEPLOY одного запуска с LIVE после каждого события.':'Run the tests and compare TEST and DEPLOY within a run against LIVE after each event.'}</p>}
      {results?.map(t=><details open={!t.passed} key={t.case} className="retry-trace">
        <summary>{t.passed?'✓':'×'} {cases[t.case]}</summary>
        {t.trace.map((line,i)=><code key={i}>{line}</code>)}
      </details>)}
    </div>
  </section>
}
