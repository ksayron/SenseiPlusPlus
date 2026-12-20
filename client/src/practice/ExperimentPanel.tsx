import { useState } from 'react'
import { Input } from '../components/ui/input'
import { Button } from '../components/ui/button'
import { scenarioRequest } from './scenarios'
import './retry-policy.css'

type Field = [[string,string], [string,string,string?][]]
type Panel = { starter:string; fields:Field[] }
type Trial = {case:string; trace:string[]; passed:boolean}
export const panels:Record<string,Panel> = {
  "drain-channel-policy": { starter: "3|DropOldest|skip|stop", fields: [
    [["Ёмкость","Capacity"],[["1","1"],["2","2"],["3","3"]]],
    [["FullMode","FullMode"],[["Wait","Wait"],["DropWrite","DropWrite"],["DropOldest","DropOldest"]]],
    [["TryWrite = false","TryWrite = false"],[["skip","Пропустить","Skip"],["retry","Прочитать и повторить","Read one and retry"]]],
    [["Остановка","Shutdown"],[["stop","Complete → stop"],["drain","Complete → drain"],["open","Drain without Complete"]]],
  ] },
  "money-round-policy": { starter: "double|each|even|local", fields: [
    [["Сумматор","Accumulator"],[["double","double"],["decimal","decimal"],["mills","long × 0.001"]]],
    [["Когда округлять","Round"],[["each","Каждая строка","Each line"],["total","Итого","Total"]]],
    [["MidpointRounding","MidpointRounding"],[["even","ToEven"],["away","AwayFromZero"]]],
    [["Формат","Format"],[["local","ru-RU · F2"],["fixed","Invariant · F2"]]],
  ] },
  "ef-preview-policy": { starter: "tracked|disabled|save", fields: [
    [["Каталог","Catalogue"],[["tracked","AsTracking()"],["detached","AsNoTracking()"],["dto","Select(Id, Price)"]]],
    [["Товар для правки","Item to edit"],[["enabled","AsTracking()"],["disabled","AsNoTracking()"]]],
    [["Запись","Persistence"],[["save","SaveChanges()"],["skip","Dispose only"]]],
  ] },
  "ef-import-policy": { starter: "shared|row|success", fields: [
    [["DbContext","DbContext"],[["shared","Singleton"],["factory","CreateDbContext per batch"],["scope","New scope per batch"],["row","New context per row"]]],
    [["SaveChanges","SaveChanges"],[["row","После каждой строки","After each row"],["valid","После проверки","After validation"],["skip","—"]]],
    [["Dispose","Dispose"],[["using","await using"],["success","Только при успехе","Success only"]]],
  ] },
  "ado-transfer-policy": { starter: "tx|auto|first|open", fields: [
    [["A − 4","A − 4"],[["tx","Connection A + tx"],["auto","Autocommit"]]],
    [["B + 4","B + 4"],[["tx","Connection A + tx"],["auto","Autocommit"]]],
    [["Commit","Commit"],[["first","После A","After A"],["last","После обеих","After both"]]],
    [["Ошибка","Error"],[["rollback","Rollback + Dispose"],["dispose","Dispose → implicit rollback"],["open","Return only"]]],
  ] },
  "revenue-pipe-policy": { starter: "pre|doc|price|store", fields: [
    [["$match paid"," $match paid"],[["pre","До $unwind","Before $unwind"],["post","После $unwind","After $unwind"],["off","—"]]],
    [["Невозвращённые позиции","Non-returned items"],[["doc","$match items.returned:false → $unwind"],["line","$unwind → $match items.returned:false"],["all","$unwind"]]],
    [["$sum"," $sum"],[["price","price"],["product","price × qty"],["qty","qty"]]],
    [["$group _id"," $group _id"],[["store","store"],["all","null"]]],
  ] },
  "sqlite-links-policy": { starter: "first|inside|ignore", fields: [
    [["Выполнять PRAGMA foreign_keys=ON","Execute PRAGMA foreign_keys=ON"],[["first","При старте на A","At startup on A"],["open","Каждое открытие","Every physical open"],["lease","Каждая выдача из пула","Every checkout"]]],
    [["Момент","Timing"],[["inside","После BEGIN","After BEGIN"],["before","До BEGIN","Before BEGIN"]]],
    [["Ошибка FK","FK failure"],[["rollback","ROLLBACK + error"],["ignore","COMMIT + OK"]]],
  ] },
  "row-revision-policy": { starter: "fresh|retry|plus", fields: [
    [["WHERE id=@id AND …","WHERE id=@id AND …"],[["opened","rv = @opened"],["fresh","rv = @reloaded"],["id","1=1"]]],
    [["@@ROWCOUNT = 0","@@ROWCOUNT = 0"],[["success","200 OK"],["retry","Повторить с текущей версией","Retry with latest version"],["conflict","409 Conflict"]]],
    [["Новая версия","New revision"],[["plus","@opened + 1"],["output","OUTPUT INSERTED.rv"],["locked","SELECT rv до COMMIT под блокировкой","SELECT rv before COMMIT while locked"]]],
  ] },
  "amount-rule-policy": { starter: "null|positive|positive", fields: [
    [["amount INT","amount INT"],[["null","NULL"],["required","NOT NULL"]]],
    [["CHECK","CHECK"],[["any","TRUE"],["positive","amount > 0"],["nonnegative","amount >= 0"]]],
    [["CHECK (draft OR …)","CHECK (draft OR …)"],[["positive","amount > 0"],["required","amount IS NOT NULL"],["fallback","COALESCE(amount, 0) > 0"]]],
  ] },
  "order-keys-policy": { starter: "id|sku|nullable", fields: [
    [["PRIMARY KEY","PRIMARY KEY"],[["id","id"],["short","orderNo, lineNo"],["full","branch, orderNo, lineNo"]]],
    [["UNIQUE","UNIQUE"],[["none","—"],["sku","branch, orderNo, sku"],["short","orderNo, lineNo"],["full","branch, orderNo, lineNo"]]],
    [["lineNo","lineNo"],[["required","NOT NULL"],["nullable","NULL allowed unless PK"]]],
  ] },
  "invoice-totals-policy": { starter: "raw|raw|inner|all", fields: [
    [["Lines","Lines"],[["raw","JOIN rows"],["group","JOIN (SUM GROUP BY orderId)"],["scalar","(SELECT SUM WHERE orderId = o.id)"]]],
    [["Payments","Payments"],[["raw","JOIN rows"],["group","JOIN (SUM GROUP BY orderId)"],["scalar","(SELECT SUM WHERE orderId = o.id)"]]],
    [["Пустые заказы","Empty orders"],[["inner","Require both sides"],["left","Keep all orders"]]],
    [["Агрегация строк","Row aggregation"],[["all","SUM(amount)"],["distinct","SUM(DISTINCT amount)"]]],
  ] },
  "tail-budget-policy": { starter: "mean|200|1|or", fields: [
    [["Метрика","Metric"],[["mean","Mean"],["p95","p95"],["ratio","≥95% within budget"],["max","Max"]]],
    [["Время, мс","Latency, ms"],[]],
    [["Ошибки, %","Errors, %"],[]],
    [["Связь проверок","Combine checks"],[["or","OR"],["and","AND"]]],
  ] },
  "cursor-feed-policy": { starter: "offset|last|strict", fields: [
    [["WHERE","WHERE"],[["offset","OFFSET 2"],["time","time < t"],["tuple","(time,id) < (t,i)"],["expanded","time < t OR (time = t AND id < i)"]]],
    [["Опорная запись","Boundary row"],[["last","Последняя","Last"],["first","Первая","First"]]],
    [["Точное совпадение","Exact match"],[["strict","Пропустить","Skip"],["inclusive","Вернуть","Include"]]],
  ] },
  "stampede-policy": { starter: "none|caller|keep", fields: [
    [["Объединять","Coalesce"],[["none","Не объединять","None"],["key","По ключу","By key"],["global","Один lock на всё","Global lock"]]],
    [["Владелец чтения","Read lifetime"],[["caller","Первый клиент","First client"],["service","Сервис","Service"],["waiters","До ухода последнего","Until last leaves"]]],
    [["После ошибки","On error"],[["remove","Освободить","Remove"],["keep","Сохранить задачу","Keep task"]]],
  ] },
  "offset-cursor-policy": { starter: "45|92|10|append", fields: [
    [["P0 · 40–44 · ✓ ✓ × ✓ ✓","P0 · 40–44 · ✓ ✓ × ✓ ✓"],[]],
    [["P1 · 90–92 · ✓ ✓ ✓","P1 · 90–92 · ✓ ✓ ✓"],[]],
    [["P2 · 7–9 · × ✓ ×","P2 · 7–9 · × ✓ ×"],[]],
    [["Запись эффекта","Effect write"],[["append","Append"],["upsert","Upsert(partition, offset)"],["unique","InsertOnce(partition, offset)"]]],
  ] },
  "topic-routing-policy": { starter: "eu.order.*|eu.order.paid", fields: [
    [["Очередь A","Queue A"],[]],
    [["Очередь B","Queue B"],[]],
  ] },
  "service-match-policy": { starter: "app=shop|version=v1|-", fields: [
    [["Метка 1","Label 1"],[]],
    [["Метка 2","Label 2"],[]],
    [["Метка 3","Label 3"],[]],
  ] },
  "safe-log-policy": { starter: "person|summary|detail", fields: [
    [["Метка","Correlation"],[["person","Сотрудник","Employee"],["request","Request ID"],["series","Номер запроса","Request sequence"],["event","Номер события","Event sequence"]]],
    [["Обычное событие","Normal event"],[["summary","operation + outcome"],["detail","operation + outcome + body"],["profile","operation + name + contact"],["none","—"]]],
    [["Ошибка","Failure"],[["summary","operation + outcome"],["detail","operation + outcome + body"],["profile","operation + name + contact"],["none","—"]]],
  ] },
  "order-transitions-policy": { starter: "any|paid|cancel|cancel", fields: [
    [["pay → Paid","pay → Paid"],[["any","*"],["new","New"],["open","New ∨ Paid"]]],
    [["ship → Shipped","ship → Shipped"],[["open","New ∨ Paid"],["paid","Paid"],["any","*"]]],
    [["New + cancel","New + cancel"],[["refund","refund → Cancelled"],["cancel","cancel → Cancelled"],["auto","if paid: refund; else cancel"]]],
    [["Paid + cancel","Paid + cancel"],[["refund","refund → Cancelled"],["cancel","cancel → Cancelled"],["auto","if paid: refund; else cancel"]]],
  ] },
  "roster-access-policy": { starter: "active|same|role|any", fields: [
    [["Занятость","Employment"],[["active","Только действующие","Active only"],["known","Статус известен","Status known"],["unless","Кроме уволенных","Unless inactive"]]],
    [["Филиал","Branch"],[["known","Любой известный","Any known"],["same","Совпадает","Match"],["maybe","Совпадает или не указан","Match or unknown"]]],
    [["Основание","Grant"],[["role","Координатор","Coordinator"],["or","Координатор ИЛИ замена","Coordinator OR cover"],["both","Координатор И замена","Coordinator AND cover"],["fallback","Если нет роли координатора, проверить замену","If not coordinator, check cover"]]],
    [["Назначение","Cover"],[["any","Любая дата","Any date"],["today","На дату запроса","Requested date"]]],
  ] },
  "bulkhead-pool-policy": { starter: "6|6|wait", fields: [
    [["Максимум писем одновременно","Concurrent mail limit"],[["1","1"],["2","2"],["3","3"],["4","4"],["5","5"],["6","6"]]],
    [["Максимум заказов одновременно","Concurrent order limit"],[["1","1"],["2","2"],["3","3"],["4","4"],["5","5"],["6","6"]]],
    [["При занятости","When busy"],[["wait","В очередь","Queue"],["drop","Сбросить","Drop"]]],
  ] },
  "paging-contract-policy": { starter: "0,2:AB|1,2:BC|2,2:CD|snapshot", fields: [
    [["Запрос 1 · offset 0–9, limit 1–5","Request 1 · offset 0–9, limit 1–5"],[]],
    [["Запрос 2 · offset 0–9, limit 1–5","Request 2 · offset 0–9, limit 1–5"],[]],
    [["Запрос 3 · offset 0–9, limit 1–5","Request 3 · offset 0–9, limit 1–5"],[]],
    [["Сравнить","Compare"],[["snapshot","Весь JSON","Full JSON"],["ids","Упорядоченные ID","Ordered IDs"]]],
  ] },
  "fee-tests-policy": { starter: "0:7|25:7|75:3|150:0", fields: [
    [["Тест 1 · сумма:тариф","Case 1 · total:fee"],[]],
    [["Тест 2 · сумма:тариф","Case 2 · total:fee"],[]],
    [["Тест 3 · сумма:тариф","Case 3 · total:fee"],[]],
    [["Тест 4 · сумма:тариф","Case 4 · total:fee"],[]],
  ] },
  "stream-frames-policy": { starter: "drop|once|ignore", fields: [
    [["Входной буфер","Input buffer"],[["drop","Заменить на Read","Replace with Read"],["keep","Дополнить целым Read","Append a full read"],["byte","Подавать по байту","Feed byte by byte"]]],
    [["После каждого пополнения","After each append"],[["once","if (complete) emit()"],["loop","while (complete) emit()"]]],
    [["Остаток на EOF","Remaining bytes at EOF"],[["ignore","Закрыть","Close"],["emit","Отдать хвост","Emit tail"],["error","Ошибка кадра","Frame error"]]],
  ] },
  "docker-layers-policy": { starter: "all|all|sdk", fields: [
    [["COPY → restore","COPY → restore"],[["all","COPY . ."],["project","COPY App.csproj ."],["pair","COPY App.csproj packages.lock.json ./"],["split","COPY *.csproj ./ ; COPY *.lock.json ./"]]],
    [["COPY → publish --no-restore","COPY → publish --no-restore"],[["all","COPY . ."],["src","COPY src/ src/"],["skip","—"]]],
    [["Финальный слой","Final layer"],[["sdk","SDK + workdir"],["runtime","Runtime + /publish"],["files","Runtime + workdir"]]],
  ] },
  "git-index-policy": { starter: "keep|all|add|keep", fields: [
    [["Индекс","Index"],[["keep","—"],["reset","git restore --staged ."]]],
    [["Checkout.cs","Checkout.cs"],[["all","git add Checkout.cs"],["patch","git add -p · A"],["split","git restore --staged -p · B; git add -p · A"],["discard","git restore -p · B; git add -p · A"]]],
    [["Tests.cs","Tests.cs"],[["add","git add Tests.cs"],["keep","—"]]],
    [["Notes.md","Notes.md"],[["keep","—"],["unstage","git restore --staged Notes.md"],["add","git add Notes.md"]]],
  ] },
  "restore-orders-policy": { starter: "16|local|15|include", fields: [
    [["Снимок","Snapshot"],[["10","10"],["12","12"],["16","16"]]],
    [["Источник WAL","WAL source"],[["local","Локальный","Local"],["archive","Архив","Archive"],["both","Локальный → архив","Local → archive"]]],
    [["Целевая запись","Target record"],[["13","13"],["14","14"],["15","15"]]],
    [["Граница","Boundary"],[["include","Включая цель","Inclusive"],["exclude","Перед целью","Exclusive"]]],
  ] },
  "book-endpoint-policy": { starter: "200|always|200|404", fields: [
    [["Нет книги","Missing book"],[["200","Ok()"],["404","NotFound()"],["204","NoContent()"]]],
    [["Журнал возвратов","Returns log"],[["always","Append()"],["unique","AppendOnce(loanId)"],["change","if (onLoan) Append()"],["skip","Skip"]]],
    [["Первый возврат","First return"],[["200","Ok(book)"],["204","NoContent()"],["404","NotFound()"]]],
    [["Уже возвращена","Already returned"],[["404","NotFound()"],["200","Ok(book)"],["204","NoContent()"]]],
  ] },
}

type Props = { kind:string; source?:string|null; ru:boolean; disabled:boolean; edit:(source:string)=>void }

export function ExperimentPanel({kind,source,ru,disabled,edit}:Props) {
  const panel = panels[kind]
  const [results,setResults] = useState<Trial[]>()
  const [testing,setTesting] = useState(false)
  const [error,setError] = useState(false)
  const plan = (source || panel.starter).split('|')
  function update(i:number, value:string) {
    const next = [...plan]
    next[i] = value.replaceAll('|','')
    edit(next.join('|'))
    setResults(undefined)
    setError(false)
  }
  async function test() {
    setTesting(true)
    setError(false)
    try {
      setResults(await scenarioRequest<Trial[]>('/'+kind+'/try',{method:'POST',body:JSON.stringify({source:plan.join('|')})}))
    } catch { setError(true) } finally { setTesting(false) }
  }
  return <section className="retry-policy">
    <div>
      {panel.fields.map(([label,choices],i)=><label key={label[1]} className="mb-3 grid gap-1 text-sm">
        {label[ru?0:1]}
        {choices.length ? <select className="min-w-0 w-full rounded-md border bg-background p-2 text-foreground" value={plan[i]} disabled={disabled||testing}
          onChange={event=>update(i,event.target.value)}>
          {choices.map(([value,local,en])=><option key={value} value={value}>{ru?local:en??local}</option>)}
        </select> : <Input value={plan[i]??''} maxLength={20} autoComplete="off" disabled={disabled||testing}
          onChange={event=>update(i,event.target.value)} />}
      </label>)}
      <Button variant="outline" disabled={disabled||testing} onClick={test}>{ru?'Проверить без оценки':'Test without grading'}</Button>
      {error&&<p role="alert">{ru?'Не удалось проверить. Повтори запрос.':'Test failed to load. Please retry.'}</p>}
    </div>
    <div aria-live="polite" aria-busy={testing}>
      <h3>{ru?'Проверки':'Checks'} {results&&results.filter(t=>t.passed).length+' / '+results.length}</h3>
      <p>{ru?'Факт / цель':'Actual / target'}</p>
      {results?.map(t=><details open={!t.passed} key={t.case} className="retry-trace">
        <summary>{t.passed?'✓':'×'} {t.case}</summary>
        {t.trace.map((line,i)=><code key={i}>{line}</code>)}
      </details>)}
    </div>
  </section>
}
