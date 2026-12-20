import { Link, useSearchParams } from 'react-router-dom'
import { ArrowRight, Braces, BookOpen, FlaskConical, ListOrdered, Network, Search, SearchX, X } from 'lucide-react'
import { Input } from '../components/ui/input'
import { Button } from '../components/ui/button'
import { Badge } from '../components/ui/badge'
import { Card } from '../components/ui/card'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '../components/ui/select'
import { useLocale, t } from '../i18n'
import { SubjectMark, courseStyle, CourseIllustration } from '../learning/CourseArt'
import { practiceForConcept } from '../learning/practiceBridge'
import labels from '../learning/readingLabels.json'
import chapters from '../learning/chapterPractice.json'
import type { HistoryRow, ScenarioCard } from './scenarios'
import './practice-catalog.css'

const byScenario = new Map(chapters.map(row => [practiceForConcept(row.practiceConcept)?.key, row]))
const label = (key: string) => Object.hasOwn(labels, key) ? labels[key as keyof typeof labels] : undefined
const normalize = (text: string) => text.toLowerCase().replace(/ё/g, 'е').trim()
type FilterOption = { value: string; label: string }
function Filter({ title, options, value, change }: {
  title: string; options: FilterOption[]; value: string; change: (key:string)=>void
}) {
  const items = [{ value:'', label:title }, ...options]
  return <Select items={items} value={value} onValueChange={key => change(key ?? '')}>
    <SelectTrigger aria-label={title}><SelectValue>{items.find(i=>i.value === value)?.label ?? title}</SelectValue></SelectTrigger>
    <SelectContent alignItemWithTrigger={false}>
      {items.map(i => <SelectItem key={i.value} value={i.value}>{i.label}</SelectItem>)}
    </SelectContent>
  </Select>
}

export function PracticeCatalog({cards, href, history}: {
  cards: ScenarioCard[]; href:(key:string)=>string; history: HistoryRow[]
}) {
  const locale = useLocale(), ru = locale === 'ru'
  const [params, setParams] = useSearchParams()
  const query = params.get('q') ?? '', course = params.get('course') ?? ''
  const chapter = params.get('chapter') ?? '', format = params.get('format') ?? ''
  const status = params.get('status') ?? ''
  const statuses = { active:ru?'Не завершено':'Unfinished', complete:ru?'Завершено':'Completed', failed:ru?'Не пройдено':'Unsuccessful', fresh:ru?'Не начато':'Not started' }
  const levels = {intro:ru?'Начальный':'Introductory',intermediate:ru?'Средний':'Intermediate',advanced:ru?'Повышенный':'Advanced'}
  const change = (patch: Record<string,string>) => {
    const next = new URLSearchParams(params)
    next.delete('fromExercise')
    for (const [key, value] of Object.entries(patch)) {
      if (value) next.set(key, value)
      else next.delete(key)
    }
    setParams(next, {replace:true, preventScrollReset:true})
  }
  const formats = {
    code: { icon:Braces, name:ru ? 'Код C#' : 'C# code' },
    circuit: { icon:Network, name:ru ? 'Симулятор' : 'Simulation' },
    procedure: { icon:ListOrdered, name:ru ? 'Порядок действий' : 'Sequence' },
    lesson: { icon:BookOpen, name:t('Mini-lesson') },
    lab: { icon:FlaskConical, name:t('Laboratory') },
  }
  const entries = cards.map(card => {
    const row = byScenario.get(card.key)
    const subject = card.courseKey ?? row?.courseKey ?? 'other'
    const topic = card.chapterKey ?? row?.chapterKey ?? ''
    const kind: keyof typeof formats = card.format ?? (card.requiresCompiler ? 'code' : card.key === 'message-ack' ? 'circuit'
      : card.key.startsWith('procedure-') ? 'procedure' : card.layout === 'lesson' ? 'lesson' : 'lab')
    const title = label(subject)?.[locale].name ?? (ru ? 'Другие задания' : 'Other exercises')
    const subtitle = label(topic)?.[locale].name ?? row?.title ?? topic
    const names = [subject, topic, card.conceptKey ?? row?.practiceConcept ?? ''].flatMap(key => [key, label(key)?.ru.name, label(key)?.en.name])
    const visits = history.filter(r=>r.scenarioKey===card.key)
    const result = visits.find(r=>r.completedAt)
    const active = visits.some(r=>!r.completedAt)
    const progress:keyof typeof statuses = active ? 'active' : result?.correct === false ? 'failed' : result ? 'complete' : 'fresh'
    return { card, subject, topic, kind, title, subtitle, progress, result, active,
      search:normalize([card.title, card.description, title, subtitle, formats[kind].name, ...names].join(' ')) }
  })
  const options = (pairs: [string,string][]) => Array.from(new Map(pairs), ([value,label])=>({value,label}))
    .sort((a,b)=>a.label.localeCompare(b.label, locale))
  const courses = options(entries.map(e=>[e.subject,e.title]))
  const topics = options(entries.filter(e=>e.topic && (!course || course===e.subject)).map(e=>[e.topic,e.subtitle!]))
  const kinds = options(entries.map(e=>[e.kind,formats[e.kind].name]))
  const tokens = normalize(query).split(/\s+/)
  const results = entries.filter(e=>(!course || course === e.subject) && (!chapter || chapter === e.topic)
    && (!status || (status==='complete' ? !!e.result : status==='failed' ? e.result?.correct === false : status===e.progress))
    && (!format || format === e.kind) && tokens.every(term=>e.search.includes(term)))
  const searchLabel = ru ? 'Поиск по заданиям и темам' : 'Search exercises and topics'
  return <div className="practice-browser">
    <div className="pb-filters">
      <div className="pb-search"><Search aria-hidden size={16}/>
        <Input type="search" aria-label={searchLabel} placeholder={searchLabel} value={query} onChange={event=>change({q:event.target.value})}/>
      </div>
      <Filter title={ru?'Все курсы':'All courses'} value={course} options={courses} change={course=>change({course,chapter:''})}/>
      <Filter title={ru?'Все темы':'All topics'} value={chapter} options={topics} change={chapter=>change({chapter})}/>
      <Filter title={ru?'Все форматы':'All formats'} value={format} options={kinds} change={format=>change({format})}/>
    </div>
    <div className="pb-summary">
      <Filter title={ru?'Все состояния':'All progress'} value={status} options={Object.entries(statuses).map(([value,label])=>({value,label}))} change={status=>change({status})}/>
      <span role="status">{ru?'Найдено':'Showing'} {results.length} {ru?'из':'of'} {cards.length}</span>
      {(query || course || chapter || format || status) && <Button variant="ghost" size="sm" onClick={()=>change({q:'',course:'',chapter:'',format:'',status:''})}>
        <X aria-hidden/>{ru?'Сбросить':'Clear filters'}</Button>}
    </div>
    {!results.length && <Card className="items-center gap-3 p-8 text-center"><SearchX aria-hidden/>
      {ru?'Нет заданий по этим условиям':'No exercises match these filters'}</Card>}
    <div className="scenario-catalogue">{results.map(({card, subject, title, subtitle, kind, progress})=>{
      const {icon:Icon, name} = formats[kind]
      return <Link key={card.key} id={"exercise-"+card.key} className="scenario-card" to={href(card.key)} data-hue={courseStyle(subject).hue}>
        <Card className="pb-content">
          <div className="pb-subject">
            <SubjectMark subject={subject}/>
            <div><strong>{title}</strong>{subtitle && subtitle!==title && <span>{subtitle}</span>}</div>
            <CourseIllustration subject={subject}/>
          </div>
          <h2>{card.title}</h2>
          <div className="exercise-state" data-state={progress}>{statuses[progress]}
            {card.difficulty && <span> · {levels[card.difficulty]}</span>}
            {card.steps && <span> · {ru?'Шагов':'Steps'} {card.steps}</span>}</div><p>{card.description}</p>
          <div className="pb-footer">
            <Badge variant="secondary"><Icon aria-hidden/>{name}</Badge>
            {kind==='code' && !card.codeAvailable ? <span className="practice-unavailable">{t('The C# test runner is unavailable.')}</span>
              : <span className="scenario-card-action">{t(card.layout === 'lesson' ? 'Read and practise' : 'Open exercise')}<ArrowRight size={15} aria-hidden/></span>}
          </div>
        </Card>
      </Link>
    })}</div>
  </div>
}

