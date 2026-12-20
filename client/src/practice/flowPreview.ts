import type { ScenarioAnswer, ScenarioRun } from './scenarios'

export type Outcome = 'invalid' | 'safe' | 'loss' | 'duplicate'

// Only collapse the known incident shape. A restored custom graph must stay editable.
export function incidentBrief(run: ScenarioRun, answer: ScenarioAnswer) {
  const { current, locale } = run
  if (run.scenarioKey !== 'message-ack' || run.schemaVersion !== 2 || current.id !== 'incident' ||
      current.phase !== 'transfer' || checkFlow(answer)[0] === 'invalid') return
  const ru = locale === 'ru'
  if (/^(Возврат|Refund) 92:/.test(current.prompt) && answer.ackAfterWrite) return {
    rule: 'deduplicate' as const,
    title: ru ? 'Возврат №92 зачислен дважды' : 'Refund #92 was credited twice',
    trace: ru ? 'База подтвердила запись → соединение оборвалось до ACK → брокер повторно доставил сообщение.' : 'Write committed → connection dropped before ACK → broker redelivered the message.',
    fixed: ru ? 'ACK отправляется после фиксации записи.' : 'ACK is sent after commit.',
    question: ru ? 'Как записывать возврат?' : 'How should the refund be recorded?',
    options: ru ? ['Создавать операцию с новым ID при каждой доставке', 'Записывать ID сообщения и возврат одной транзакцией, пропускать уже обработанный ID'] :
      ['Create a new transaction ID for each delivery', 'Commit the message ID and refund together, skipping IDs already processed'],
  }
  if (/^(Начисление|Credit) 71:/.test(current.prompt) && answer.deduplicate) return {
    rule: 'ackAfterWrite' as const,
    title: ru ? 'Начисление №71 потеряно' : 'Credit #71 was lost',
    trace: ru ? 'Брокер получил ACK → обработчик остановился → в базе нет записи, повторной доставки нет.' : 'Broker received ACK → consumer stopped → no record and no redelivery.',
    fixed: ru ? 'Повторный ID не создаёт новое начисление.' : 'Duplicate IDs cannot create a second credit.',
    question: ru ? 'Когда отправлять ACK?' : 'When should the consumer acknowledge delivery?',
    options: ru ? ['После проверки сообщения, до записи', 'После фиксации транзакции в базе'] :
      ['After validation, before writing', 'After the database transaction commits'],
  }
}

// Observable effects only. Never evaluate the selected diagnosis or generate practice evidence.
// Mirrors PracticePolicy.Simulate for schema-2 message-ack; C# remains authoritative at submission.
export function checkFlow(answer: ScenarioAnswer): [Outcome, Outcome] {
  const connections = answer.edges ?? []
  if (connections.length !== 3 || !['broker:consumer:deliver', 'consumer:database:write', 'consumer:broker:ack'].every(edge => connections.includes(edge))) {
    return ['invalid', 'invalid']
  }
  if (!answer.ackAfterWrite) return ['loss', 'safe']
  return ['safe', answer.deduplicate ? 'safe' : 'duplicate']
}
