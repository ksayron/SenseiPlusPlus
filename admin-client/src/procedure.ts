export type Target = {courseKey:string;chapterKey:string;conceptKey:string}
export type Copy = {ru:string;en:string}
export type Action = { label:Copy; requires:number|null; consequence:Copy }
export type Procedure = {target:Target; title:Copy; situation:Copy; task:Copy; explanation:Copy; actions:Action[]}
export type Entry = {id:string;input:Procedure;published?:Procedure|null;revision:number;hasDraft:boolean;versionToken:string}

export function duplicateTitle(input:Procedure,entries:Entry[],currentId?:string) {
  return entries.some(row => row.id !== currentId && [row.input,row.published].some(other =>
    other?.target.chapterKey === input.target.chapterKey &&
    (['ru','en'] as const).some(lang=>other.title[lang].trim().toLowerCase()===input.title[lang].trim().toLowerCase())))
}

export function copyExercise(input:Procedure,entries:Entry[]) {
  for(let n=1; ;n++) {
    const suffix=n===1?'':' '+n
    const copy={...input,title:{
      ru:'Копия'+suffix+' — '+input.title.ru.slice(0,100),
      en:'Copy'+suffix+' — '+input.title.en.slice(0,100)
    }}
    if(!duplicateTitle(copy,entries)) return copy
  }
}

export function delivery(target:Target):Procedure {
  return {
    target, title:{ru:'Сбой при доставке заказа',en:'Order delivery failure'},
    situation:{ru:'Воркер может остановиться между операциями. Подтверждённое сообщение брокер не доставит повторно.', en:'The worker may stop between actions. The broker will not redeliver an acknowledged message.'},
    task:{ru:'Измените порядок обработки так, чтобы заказ не потерялся, а повторная доставка не создала копию.',en:'Reorder the actions so a crash cannot lose the order and redelivery cannot create a duplicate.'},
    actions:[
      {label:{ru:'Отправить ACK брокеру',en:'Acknowledge delivery'},requires:2,consequence:{ru:'После сбоя брокер не повторит доставку, а заказ ещё не записан.',en:'After a crash the broker will not retry, but the order is not yet stored.'}},
      {label:{ru:'Получить событие заказа',en:'Receive order event'},requires:null,consequence:{ru:'',en:''}},
      {label:{ru:'Записать заказ по уникальному ID события',en:'Store order by unique event ID'},requires:1,consequence:{ru:'Нельзя определить ID до получения события.',en:'The event ID is unavailable until the event arrives.'}}
    ],
    explanation:{ru:'Сначала получите событие и зафиксируйте заказ с уникальным ID. После записи отправьте ACK. При повторной доставке тот же ID не создаст новый заказ.',en:'Receive the event, persist the order under its unique ID, then acknowledge it. The same ID prevents a second order on redelivery.'}
  }
}

export function empty(target:Target):Procedure {
  const blank = ()=>({ru:'',en:''})
  return {target,title:blank(),situation:blank(),task:blank(),explanation:blank(),
    actions:Array.from({length:3},()=>({label:blank(),requires:null,consequence:blank()}))}
}

export function removeAction(actions:Action[],index:number) {
  return actions.filter((_,i)=>i!==index).map(a=>a.requires===null || a.requires<index?a:
    a.requires===index?{...a,requires:null,consequence:{ru:'',en:''}}:{...a,requires:a.requires-1})
}

export function validate(data:Procedure,locale:keyof Copy) {
  const ru=locale==='ru'
  const fields = [data.title,data.situation,data.task,data.explanation,...data.actions.flatMap(a=>a.requires===null?[a.label]:[a.label,a.consequence])]
  for(const lang of ['ru','en'] as const) {
    if(fields.some(x=>!x[lang].trim())) return ru?'Заполните все поля на обоих языках.':'Complete all fields in both languages.'
    if(fields.some(x=>Array.from(x[lang]).some(c=>c.charCodeAt(0)<32))) return ru?'Уберите переносы строк из полей.':'Remove line breaks from the fields.'
    if(new Set(data.actions.map(x=>x.label[lang].trim().toLowerCase())).size!==data.actions.length)
      return ru?'Названия действий должны различаться.':'Give each action a distinct name.'
  }
  for(const i of data.actions.keys()) {
    const seen = new Set<number>()
    for(let n:number|null=i;n!==null;n=data.actions[n].requires) {
      if(seen.has(n)) return ru?'Уберите цикл зависимостей.':'Remove the dependency cycle.'
      seen.add(n)
    }
  }
  return data.actions.some((a,i)=>a.requires!==null && a.requires>i)?'':ru?'В исходном порядке нарушьте хотя бы одну зависимость.':'Start with at least one dependency out of order.'
}

export function testOrder(data:Procedure,locale:keyof Copy,source:string) {
  const order=source?source.split(',').map(s=>Number(s.slice(1))):data.actions.map((_,i)=>i)
  const seen=new Set<number>()
  for(const i of order) {
    const action=data.actions[i]
    if(action.requires!==null && !seen.has(action.requires))
      return action.label[locale]+': '+action.consequence[locale]+'\n'+data.explanation[locale]
    seen.add(i)
  }
  return data.explanation[locale]
}
