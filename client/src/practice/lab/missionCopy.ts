import type { Mission, Trace } from './model'

// Only the two bundled RabbitMQ missions use this vocabulary. Keep all wire IDs intact.
const labels: Record<string,string> = {
  'Поставщик (Producer)':'Producer','Обработчик':'Handler','Баланс':'Balance','Почта':'Email',
  'Запрос':'Request','Доставка':'Delivery','Возврат':'Refund','Письмо':'Email','Уведомление':'Notification',
  'Всегда':'Always','Добавить сумму':'Credit the amount','Отправить письмо':'Send email',
  'Подтвердить (ACK)':'Acknowledge (ACK)','Записать ID и сумму атомарно':'Save ID and amount atomically',
  'Зачислить по уникальному ID':'Credit by unique ID','Обменник':'Exchange','Пересылка':'Forward',
}
function named<T extends {title:string}>(item:T) {
  return {...item,title:labels[item.title] ?? item.title}
}
export function localMission(mission:Mission,ru:boolean):Mission {
  const assembly=mission.id==='assembly'
  if (ru || (!assembly && mission.id!=='refund')) return mission
  return {
    ...mission,title:assembly?'Build a reliable delivery system':'One refund, two credits',
    brief:assembly?'Deliver all 20 operations. Record each refund once and send each notification by email. The consumer may restart. The exchange is optional.':
      'After a crash, the handler received a message twice. Process each of the 20 operations exactly once. Credit refunds to the balance and send notifications by email.',
    category:assembly?'RabbitMQ · Builder':mission.category,
    nodes:mission.nodes.map(named),ports:mission.ports.map(named),types:mission.types.map(named),
    actions:mission.actions.map(named),conditions:mission.conditions.map(named),
  }
}

const messages: Record<string,string> = {
  'Операция передана обменнику.':'The exchange received the operation.',
  'Нет выхода из обменника.':'The exchange has no output.',
  'Операция применена не по назначению.':'The wrong destination processed the operation.',
  'Бизнес-эффект повторился.':'The operation took effect twice.',
  'Бизнес-эффект сохранён.':'The operation took effect.',
  'Операция опубликована.':'Operation published.',
  'Брокер доставил сообщение.':'The broker delivered the message.',
  'Брокер принял ACK.':'The broker received the ACK.',
  'Потребитель остановился до записи.':'The consumer stopped before writing.',
  'Обработчик уже сохранил операцию с этим ID.':'The handler already recorded this operation ID.',
  'Запрос направлен получателю.':'Request sent to the destination.',
  'Получатель уже применил операцию с этим ID.':'The destination already processed this operation ID.',
  'Потребитель остановился после действия; дальнейшие правила не выполнены.':'The consumer stopped after the action. The remaining rules did not run.',
  'Подтверждения нет: брокер запланировал повторную доставку.':'No ACK arrived. The broker scheduled redelivery.',
}
export function eventDetail(event:Trace,ru:boolean) {
  if (ru) return event.detail
  if (event.detail.startsWith('Сработало правило ')) return 'Rule '+(event.rule+1)+' ran.'
  if (event.detail.startsWith('Выход ')) return 'Output '+event.port+
    (event.detail.endsWith('не подключён.')?' is disconnected.':' leads to the wrong node.')
  return messages[event.detail] ?? event.detail
}
