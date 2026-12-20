import { useState, type ReactNode } from 'react'
import { ArrowLeftRight, CheckCircle2, Circle, FlaskConical, Play, Settings2, XCircle } from 'lucide-react'
import { t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { Card } from '../components/ui/card'
import { Badge } from '../components/ui/badge'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '../components/ui/select'
import { traceText, type ScenarioAnswer, type ScenarioRun } from './scenarios'
import { checkFlow, type incidentBrief, type Outcome } from './flowPreview'
import './workbench.css'

const nodes = [{ id: 'broker', title: 'Broker' }, { id: 'consumer', title: 'Consumer' }, { id: 'database', title: 'Database' }]
const signals = { deliver: 'Delivery', write: 'Database write', ack: 'Acknowledgement' }
type Props = {
  current: ScenarioRun['current']; answer: ScenarioAnswer; onChange: (answer: ScenarioAnswer) => void
  disabled: boolean; dirty: boolean; online: boolean; experiment: (failure: string, prediction: string) => void
  incident?: ReturnType<typeof incidentBrief>; action: ReactNode; review: ReactNode
}

function OutcomeRow({ title, result, count }: { count?: boolean; title: string; result?: Outcome }) {
  const ru = useLocale() === 'ru'
  const Icon = !result ? Circle : result === 'safe' ? CheckCircle2 : XCircle
  const messages = {
    safe: ru ? 'Одна запись после восстановления' : 'One effect after recovery',
    loss: ru ? 'Запись потеряна: брокер уже получил ack' : 'Write lost: the broker already received ack',
    duplicate: ru ? 'После повтора в базе две записи' : 'Redelivery applied the effect twice',
    invalid: ru ? 'Маршруты сигналов не образуют рабочую схему' : 'The signal routes do not form a working flow',
  }
  return <div className="flow-outcome" data-result={result}>
    <Icon size={17} aria-hidden /><div><strong>{title}</strong>
      <p>{result && count ? (ru ? 'Начислений: ' : 'Credits: ') + ({ safe: 1, duplicate: 2, loss: 0, invalid: '?' })[result] + (ru ? ' · ожидалось 1' : ' · expected 1') : result ? messages[result] : ru ? 'Не проверено' : 'Not tested'}</p></div>
  </div>
}

export function ScenarioGraph({ incident, current, answer, onChange, disabled, dirty, online, experiment, action, review }: Props) {
  const ru = useLocale() === 'ru'
  const training = current.phase === 'learning'
  const [failure, setFailure] = useState('before-write')
  const [prediction, setPrediction] = useState('')
  const [tested, setTested] = useState<string | null>(null)
  const edges = answer.edges ?? []
  const routes = nodes.flatMap(a => nodes.filter(b => a.id !== b.id).map(b => ({
    value: a.id + ':' + b.id, label: t(a.title) + ' → ' + t(b.title),
  })))
  const key = JSON.stringify([edges, !!answer.ackAfterWrite, !!answer.deduplicate])
  const preview = !training && tested === key ? checkFlow(answer) : null
  const mask = dirty ? 0 : current.state.experimentMask ?? 0
  const complete = Object.keys(signals).every(signal => edges.filter(edge => edge.endsWith(':' + signal)).length === 1)
  const trace = !dirty && training ? current.state.trace : null
  function edit(next: ScenarioAnswer) {
    setTested(null)
    setPrediction('')
    onChange(next)
  }
  return <div className="flow-bench">
    <Card className="flow-panel">
      {current.options.length > 0 && <fieldset disabled={disabled} className="flow-diagnosis">
        <legend>{ru ? 'Причина сбоя' : 'Root cause'}</legend>
        {current.options.map(option => <label key={option.id}>
          <input type="radio" name="diagnosis" checked={answer.choice === option.id}
            onChange={() => onChange({ ...answer, choice: option.id })} />
          <span>{option.text}</span>
        </label>)}
      </fieldset>}
      {incident ? <fieldset disabled={disabled} className="flow-diagnosis">
        <legend>{incident.question}</legend>
        {incident.options.map((text, i) => <label key={i}>
          <input type="radio" name="strategy" checked={!!answer[incident.rule] === (i === 1)}
            onChange={() => edit({ ...answer, [incident.rule]: i === 1 })} />
          <span>{text}</span>
        </label>)}
      </fieldset> : <>
      <section aria-label={t('Message processing model')}>
        <h3><ArrowLeftRight size={16} />{ru ? 'Маршруты сигналов' : 'Signal routes'}</h3>
        {Object.entries(signals).map(([signal, title]) => {
          const matches = edges.filter(edge => edge.endsWith(':' + signal))
          const route = matches.length === 1 ? matches[0].split(':').slice(0, 2).join(':') : null
          return <div className="flow-route" key={signal}>
            <span>{t(title)}</span>
            <Select items={routes} disabled={disabled} value={route} onValueChange={value => {
              if (!value) return
              edit({ ...answer, edges: [...edges.filter(edge => !edge.endsWith(':' + signal)), value + ':' + signal] })
            }}>
              <SelectTrigger aria-label={t(title)} data-signal={signal}>
                <SelectValue placeholder={matches.length > 1 ? (ru ? 'Оставьте один маршрут' : 'Choose one route') : (ru ? 'Выберите маршрут' : 'Choose a route')} />
              </SelectTrigger>
              <SelectContent>{routes.map(row => <SelectItem key={row.value} value={row.value}>{row.label}</SelectItem>)}</SelectContent>
            </Select>
          </div>
        })}
      </section>
      <section>
        <h3><Settings2 size={16} />{t('Processing rules')}</h3>
        <label><input type="checkbox" checked={!!answer.ackAfterWrite} disabled={disabled}
          onChange={event => edit({ ...answer, ackAfterWrite: event.target.checked })} />{t('Acknowledge after database commit')}</label>
        <label><input type="checkbox" checked={!!answer.deduplicate} disabled={disabled}
          onChange={event => edit({ ...answer, deduplicate: event.target.checked })} />{t('Store message ID and effect atomically')}</label>
      </section></>}
    </Card>
    <Card className="flow-panel flow-inspector">
      {review || <section>
        <h3><FlaskConical size={17} />{incident ? (ru ? 'Проверка' : 'Regression tests') : ru ? 'Проверка схемы' : 'Flow tests'}
          <Badge variant="outline">{ru ? 'Без оценки' : 'Ungraded'}</Badge>
        </h3>
        {training ? <>
          <label>{t('Stop the consumer')}<select disabled={disabled} value={failure} onChange={event => { setFailure(event.target.value); setPrediction('') }}>
            <option value="before-write">{mask & 1 ? '✓ ' : ''}{t('Before the database write')}</option>
            <option value="after-write">{mask & 2 ? '✓ ' : ''}{t('After the write, before ack')}</option>
          </select></label>
          <label>{t('Predicted outcome')}<select disabled={disabled} value={prediction} onChange={event => setPrediction(event.target.value)}>
            <option value="">{t('Select an outcome')}</option>
            <option value="safe">{t('One effect after recovery')}</option>
            <option value="loss">{t('The effect is lost')}</option>
            <option value="duplicate">{t('The effect is applied twice')}</option>
          </select></label>
        </> : <p>{incident ? incident.fixed : ru ? 'Ожидается одна запись после любого сбоя. Причина проверяется только при сдаче.' : 'Expect one effect after either failure. Only submission checks the diagnosis.'}</p>}
        {!current.state.submitted && <Button className="flow-test" variant={preview?.every(x => x === 'safe') ? 'outline' : 'default'}
          disabled={disabled || !complete || (training && (!prediction || !online))}
          onClick={() => training ? experiment(failure, prediction) : setTested(key)}>
          <Play size={16} />{ru ? 'Проверить решение' : 'Test solution'}
        </Button>}
        {!complete && <p>{ru ? 'Выберите маршрут каждого сигнала.' : 'Choose a route for each signal.'}</p>}
      </section>}
      {!training && !current.state.submitted && <section aria-live="polite">
        <OutcomeRow count={!!incident} title={ru ? 'Сбой до записи' : 'Stop before write'} result={preview?.[0]} />
        <OutcomeRow count={!!incident} title={ru ? 'Сбой после записи' : 'Stop after write'} result={preview?.[1]} />
      </section>}
      {training && !review && <section aria-live="polite">
        <h3>{ru ? 'Проверено сбоев' : 'Failure windows tested'} · {Number(!!(mask & 1)) + Number(!!(mask & 2))}/2</h3>
        {trace && <ol className="scenario-trace">{trace.map((event, index) => <li key={index}>{t(traceText[event] ?? event)}</li>)}</ol>}
        {!dirty && current.state.feedback?.startsWith('prediction_') && <p>{t(current.state.feedback === 'prediction_matched' ? 'The prediction matches the experiment.' : 'The experiment differs from the prediction. Compare the event trace.')}</p>}
      </section>}
      <section className="flow-submit">
        {!current.state.submitted && (training
          ? mask !== 3 && <p>{mask === 0 ? (ru ? 'Проверьте оба момента сбоя.' : 'Test both failure windows.') : mask === 1 ? (ru ? 'Остался сбой после записи.' : 'Test a stop after the write.') : (ru ? 'Остался сбой до записи.' : 'Test a stop before the write.')}</p>
          : current.options.length > 0 && !answer.choice && <p>{ru ? 'Для сдачи выберите причину сбоя.' : 'Choose a cause before submitting.'}</p>)}
        {action}
      </section>
    </Card>
  </div>
}
