import { useState } from 'react'
import { useBlocker } from 'react-router-dom'
import { Plus } from 'lucide-react'
import { ProcedureBoard } from '../../client/src/practice/ProcedureBoard'
import { useLocale } from '../../client/src/i18n'
import { admin } from './api'
import { Button, ErrorNotice, Field, Loading, PageHeading } from './common'
import { useResource } from './resource'
import type { Target, Copy, Action, Procedure, Entry } from './procedure'
import { duplicateTitle, copyExercise, delivery, validate, empty, removeAction, testOrder } from './procedure'
import './practice-editor.css'

function Pair({ value, label, max, change }: { value:Copy; label:string; max:number; change:(next:Copy)=>void }) {
  return <div className="procedure-pair">{(['ru','en'] as const).map(lang=>
    <Field key={lang} label={label+' · '+lang.toUpperCase()}>
      {max > 160 ? <textarea required rows={2} maxLength={max} value={value[lang]} onChange={e=>change({...value,[lang]: e.target.value})}/>
        : <input required maxLength={max} value={value[lang]} onChange={e=>change({...value,[lang]:e.target.value})}/>}
    </Field>)}</div>
}

export default function PracticeEditor() {
  const locale = useLocale() === 'ru' ? 'ru' : 'en'
  const l = (ru:string,en:string) => locale === 'ru' ? ru : en
  const data = useResource(async () => {
    const [catalogue,topics] = await Promise.all([admin.procedures(),admin.topics()])
    return {...catalogue, names:new Map(topics.map(t=>[t.key,t.name]))}
  })
  const [query,setQuery] = useState('')
  const [showPublished,setShowPublished] = useState(false)
  const [entry,setEntry] = useState<Entry>()
  const [draft,setDraft] = useState<Procedure>()
  const [busy,setBusy] = useState(false)
  const [notice,setNotice] = useState('')
  const [error,setError] = useState('')
  const [preview,setPreview] = useState<'ru'|'en'>(locale)
  const [order,setOrder] = useState('')
  const [result,setResult] = useState('')
  const dirty = draft != null && draft !== entry?.input
  const guard = useBlocker(dirty)
  const catalogue = data.data
  if (!catalogue) return data.error ? <ErrorNotice message={data.error} retry={data.reload}/> : <Loading/>
  const name = (k:string)=>catalogue.names.get(k) ?? k
  const targets = catalogue.targets
  const demo = targets.find(t=>t.conceptKey==='messaging-mechanisms-acknowledgements')
  const search = query.trim().toLowerCase()
  const matches = catalogue.entries.filter(row=>[row.input,row.published].some(item=> item &&
    [item.title.en,item.title.ru,...Object.values(item.target).flatMap(k=>[k,name(k)])]
      .some(text=>text.toLowerCase().includes(search))))
  const choices = entry && !matches.some(row=>row.id===entry.id) ? [entry,...matches] : matches
  function select(e?:Entry,initial=e?.input) {
    if (dirty && !window.confirm(l('Отменить несохранённые изменения?', 'Discard unsaved changes?'))) return
    setShowPublished(false); setEntry(e); setDraft(initial); setError(''); setNotice(''); setOrder(''); setResult('')
  }
  function change(patch:Partial<Procedure>) {
    if (!draft) return
    setShowPublished(false); setDraft({...draft,...patch}); setOrder(''); setResult(''); setNotice(''); setError('')
  }
  function act(i:number, patch:Partial<Action>) {
    change({actions:draft!.actions.map((x,j)=>j===i?{...x,...patch}:x)})
  }
  async function save(publish:boolean) {
    if (!draft || busy) return
    setBusy(true);setError('');setNotice('')
    try {
      const row = publish ? await admin.publishProcedure(entry!) : await admin.saveProcedure(draft,entry)
      setShowPublished(false);setEntry(row);setDraft(row.input);data.reload()
      setNotice(publish ? l('Задание опубликовано в Практике.','Exercise published in Practice.') : l('Черновик сохранён.','Draft saved.'))
    } catch (e) {setError(e instanceof Error ? e.message : l('Не удалось сохранить задание.','Could not save exercise.'))}
    finally {setBusy(false)}
  }
  const published = entry?.published ?? (entry && !entry.hasDraft ? entry.input : undefined)
  const viewed = showPublished && published ? published : draft
  const problem = draft ? validate(draft,locale) || (duplicateTitle(draft,catalogue.entries,entry?.id)
    ? l('В этой главе уже есть задание с таким названием. Измените название.', 'An exercise in this chapter already has this title. Change the title.') : '') : ''
  const target = draft?.target
  function options(field:keyof Target, rows:Target[]) {
    return [...new Set(rows.map(t=>t[field]))].map(k=><option key={k} value={k}>{name(k)}</option>)
  }
  return <div className="procedure-editor">
    <PageHeading title={l('Конструктор практики','Practice builder')} action={<Button disabled={busy || !targets.length} onClick={()=>select(undefined,empty(targets[0]))}><Plus/>{l('Создать задание','Create exercise')}</Button>}/>
    <ErrorNotice message={data.error} retry={data.reload}/>
    {guard.state==='blocked' && <div role="alert" className="admin-notice">{l('Уйти без сохранения?', 'Leave without saving?')}
      <Button variant="outline" onClick={()=>guard.reset()}>{l('Остаться','Stay')}</Button>
      <Button variant="destructive" onClick={()=>guard.proceed()}>{l('Уйти','Leave')}</Button></div>}
    {!draft && demo && <div className="admin-actions"><Button variant="outline" onClick={()=>{setDraft(delivery(demo));setOrder('');setResult('')}}>
      {l('Открыть пример RabbitMQ','Open RabbitMQ example')}</Button></div>}
    {!targets.length && <p>{l('Нет активных глав. Опубликуйте каталог.','No active chapters. Publish the catalogue.')}</p>}
    {!!catalogue.entries.length && <div className="procedure-search">
      <Field label={l('Поиск по названию, курсу, главе или навыку','Search by title, course, chapter or concept')}>
        <input type="search" value={query} onChange={e=>setQuery(e.target.value)}/>
      </Field>
      <Field label={l('Открыть задание','Open exercise')}>
      <select value={entry?.id ?? ''} disabled={busy} onChange={e=>select(catalogue.entries.find(x=>x.id===e.target.value))}>
        <option value="">{l('Выберите задание','Select an exercise')}</option>
        {choices.map(x=><option key={x.id} value={x.id}>{x.input.title[locale]} · {name(x.input.target.chapterKey)} · {x.hasDraft ? l('Черновик','Draft') : 'v'+x.revision}</option>)}
      </select>
      </Field>
      {!matches.length && <p role="status">{l('Нет совпадений.','No matches.')}</p>}
      {entry && <div className="admin-actions">
        <span>{entry.revision ? l('Опубликовано','Published')+' v'+entry.revision : l('Не опубликовано','Unpublished')}
          {entry.hasDraft && ' · '+l('Есть черновик','Draft saved')}</span>
        <Button variant="outline" disabled={busy || dirty} onClick={()=>select(undefined,copyExercise(entry.input,catalogue.entries))}>
          {l('Создать копию','Duplicate exercise')}</Button>
      </div>}
    </div>}
    {draft && viewed && target && <div className="procedure-grid">
      <fieldset disabled={busy} className="procedure-fields">
        <h2>{l('Порядок действий','Action sequence')}</h2>
        <Field label={l('Курс','Course')}><select value={target.courseKey} onChange={e=>change({target:targets.find(t=>t.courseKey===e.target.value)!})}>{options('courseKey',targets)}</select></Field>
        <Field label={l('Глава','Chapter')}><select value={target.chapterKey} onChange={e=>change({target:targets.find(t=>t.courseKey===target.courseKey && t.chapterKey===e.target.value)!})}>{options('chapterKey',targets.filter(t=>t.courseKey===target.courseKey))}</select></Field>
        <Field label={l('Навык для оценки','Assessed concept')}><select value={target.conceptKey} onChange={e=>change({target:targets.find(t=>t.conceptKey===e.target.value)!})}>{options('conceptKey',targets.filter(t=>t.chapterKey===target.chapterKey))}</select></Field>
        <Pair label={l('Название','Title')} max={120} value={draft.title} change={title=>change({title})}/>
        <Pair label={l('Ситуация','Situation')} max={600} value={draft.situation} change={situation=>change({situation})}/>
        <Pair label={l('Задача','Task')} max={500} value={draft.task} change={task=>change({task})}/>
        <h3>{l('Исходный порядок','Initial order')}</h3>
        {draft.actions.map((a,i)=><section className="procedure-action" key={i}>
          <div className="admin-actions"><strong>{l('Действие','Action')} {i+1}</strong>
            <Button disabled={draft.actions.length<=3} variant="destructive" size="sm" onClick={()=>{
              if(window.confirm(l('Удалить действие и его связи?','Delete action and its dependencies?'))) change({actions:removeAction(draft.actions,i)})
            }}>{l('Удалить','Delete')}</Button></div>
          <Pair label={l('Действие','Action')} max={150} value={a.label} change={label=>act(i,{label})}/>
          <Field label={l('Выполнить после','Run after')}><select value={a.requires ?? ''} onChange={e=>act(i,e.target.value===''?{requires:null,consequence:{ru:'',en:''}}:{requires:Number(e.target.value)})}>
            <option value="">{l('Нет зависимости','No dependency')}</option>
            {draft.actions.map((x,j)=>i!==j && <option value={j} key={j}>{j+1}. {x.label[locale]}</option>)}
          </select></Field>
          {a.requires!==null && <Pair label={l('Последствие нарушения','Failure consequence')} max={300} value={a.consequence} change={consequence=>act(i,{consequence})}/>}
        </section>)}
        <Button variant="outline" disabled={draft.actions.length>=8} onClick={()=>change({actions:[...draft.actions,empty(target).actions[0]]})}><Plus/>{l('Добавить действие','Add action')}</Button>
        <Pair label={l('Разбор после сдачи','Feedback after submission')} max={800} value={draft.explanation} change={explanation=>change({explanation})}/>
      </fieldset>
      <section className="procedure-preview">
        <div className="admin-actions"><h2>{l('Как у ученика','Learner preview')}</h2>
          {(['ru','en'] as const).map(lang=><Button size="sm" key={lang} variant={lang===preview?'default':'outline'} aria-pressed={lang===preview} onClick={()=>{setPreview(lang);setResult('')}}>{lang.toUpperCase()}</Button>)}
        </div>
        {published && (dirty || entry?.hasDraft) && <div className="admin-actions">
          {[false,true].map(live=><Button key={String(live)} size="sm" variant={live===showPublished?'default':'outline'} aria-pressed={live===showPublished}
            onClick={()=>{setShowPublished(live);setOrder('');setResult('')}}>
            {live ? l('Опубликовано','Published')+' v'+entry?.revision : l('Черновик','Draft')}</Button>)}
        </div>}
        <p className="procedure-placement">{name(viewed.target.courseKey)} › {name(viewed.target.chapterKey)} › {name(viewed.target.conceptKey)}</p>
        <h3>{viewed.title[preview]}</h3><p>{viewed.situation[preview]}</p><p>{viewed.task[preview]}</p>
        <ProcedureBoard options={viewed.actions.map((a,i)=>({id:'a'+i,text:a.label[preview]}))} source={order||null} disabled={false} ru={preview==='ru'} edit={value=>{setOrder(value);setResult('')}}/>
        <div className="admin-actions">
          <Button variant="outline" disabled={!showPublished && !!problem} onClick={()=>setResult(testOrder(viewed,preview,order))}>{l('Проверить без оценки','Test without grading')}</Button>
          <Button variant="ghost" onClick={()=>{setOrder('');setResult('')}}>{l('Сбросить','Reset')}</Button>
        </div>
        {result && <p role="status">{result}</p>}
        {problem && <p role="status">{problem}</p>}
        {notice && <p role="status">{notice}</p>}
        <ErrorNotice message={error}/>
        <div className="admin-actions">
          <Button disabled={busy || !!problem || !dirty || showPublished} onClick={()=>void save(false)}>{l('Сохранить черновик','Save draft')}</Button>
          {!showPublished && !dirty && entry?.hasDraft && <Button disabled={busy||!!problem} onClick={()=>void save(true)}>{l('Опубликовать','Publish')} v{entry.revision+1}</Button>}
        </div>
      </section>
    </div>}
  </div>
}
