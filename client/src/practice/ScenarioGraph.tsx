import { useState } from 'react'
import { Database, Server, Cpu, Trash2, Plus, Play } from 'lucide-react'
import { t } from '../i18n'
import { Button } from '../components/ui/button'
import type { ScenarioAnswer } from './scenarios'

const nodes = [{ id: 'broker', title: 'Broker', icon: Server }, { id: 'consumer', title: 'Consumer', icon: Cpu }, { id: 'database', title: 'Database', icon: Database }]
const signals = ['deliver', 'write', 'ack'] as const
const signalText = { deliver: 'Delivery', write: 'Database write', ack: 'Acknowledgement' }


export function ScenarioGraph({ answer, onChange, disabled, training, experiment }: { answer: ScenarioAnswer; onChange: (a: ScenarioAnswer) => void; disabled: boolean; training: boolean; experiment: (failure: string, prediction: string) => void }) {
  const [from, setFrom] = useState('broker'), [to, setTo] = useState('consumer'), [signal, setSignal] = useState('deliver')
  const [failure, setFailure] = useState('before-write'), [prediction, setPrediction] = useState('')
  const [sourceNode, setSourceNode] = useState<string | null>(null)
  const edges = answer.edges ?? []
  const add = () => { const edge = `${from}:${to}:${signal}`; if (from !== to && !edges.includes(edge)) onChange({ ...answer, edges: [...edges, edge] }) }
  function connectNode(id: string) {
    if (sourceNode === null) { setSourceNode(id); return }
    if (sourceNode === id) { setSourceNode(null); return }
    const edge = `${sourceNode}:${id}:${signal}`
    if (edges.length < 6 && !edges.includes(edge)) onChange({ ...answer, edges: [...edges, edge] })
    setSourceNode(null)
  }
  return <div className="scenario-model">
    <div className="scenario-signals" role="group" aria-label={t('Signal')}>{signals.map(s => <Button key={s} variant={signal === s ? 'default' : 'secondary'} aria-pressed={signal === s} disabled={disabled} onClick={() => setSignal(s)}>{t(signalText[s])}</Button>)}</div>
    <p className="scenario-connection-help" role="status">{t(sourceNode ? 'Select the destination component.' : 'Choose a signal, then select the source and destination components.')}</p>
    <div className="scenario-graph" aria-label={t('Message processing model')}>
      {nodes.map((node, i) => <button type="button" className="scenario-node" key={node.id} disabled={disabled} aria-pressed={sourceNode === node.id} onClick={() => connectNode(node.id)}><node.icon size={32} /><span className="scenario-node-number">{i + 1}</span><strong>{t(node.title)}</strong><span>{t(node.id === 'broker' ? 'Stores deliveries' : node.id === 'consumer' ? 'Processes events' : 'Stores effects and message IDs')}</span></button>)}
      <svg className="scenario-connections" viewBox="0 0 900 95" aria-hidden="true"><defs><marker id="connection-head" markerWidth="8" markerHeight="8" refX="7" refY="4" orient="auto"><path d="M0,0 L8,4 L0,8" fill="currentColor" /></marker></defs>{edges.map((edge, i) => { const [a, b, kind] = edge.split(':'); const x1 = nodes.findIndex(n => n.id === a) * 300 + 150, x2 = nodes.findIndex(n => n.id === b) * 300 + 150; const y = 20 + i * 15; return <g key={edge}><path d={`M${x1} 0 V${y} H${x2} V2`} fill="none" stroke="currentColor" strokeWidth="2" markerEnd="url(#connection-head)" /><text x={(x1 + x2) / 2} y={y - 3} textAnchor="middle">{t(signalText[kind as keyof typeof signalText])}</text></g> })}</svg>
    </div>
    <fieldset disabled={disabled}><legend>{t('Connections')}</legend>
      <details className="scenario-connection-lists"><summary>{t('Add a connection using lists')}</summary><div className="scenario-connect-controls"><label>{t('From')}<select value={from} onChange={e => setFrom(e.target.value)}>{nodes.map(n => <option key={n.id} value={n.id}>{t(n.title)}</option>)}</select></label><label>{t('To')}<select value={to} onChange={e => setTo(e.target.value)}>{nodes.map(n => <option key={n.id} value={n.id}>{t(n.title)}</option>)}</select></label><label>{t('Signal')}<select value={signal} onChange={e => setSignal(e.target.value)}>{signals.map(s => <option key={s} value={s}>{t(signalText[s])}</option>)}</select></label><Button variant="secondary" onClick={add} disabled={from === to || edges.length >= 6}><Plus size={18} />{t('Connect')}</Button></div></details>
      <ul className="scenario-edge-list">{edges.map(edge => { const [a, b, kind] = edge.split(':'); return <li key={edge}><span>{t(nodes.find(n => n.id === a)!.title)} → {t(nodes.find(n => n.id === b)!.title)} <strong>{t(signalText[kind as keyof typeof signalText])}</strong></span><Button variant="ghost" onClick={() => onChange({ ...answer, edges: edges.filter(x => x !== edge) })} aria-label={t('Remove connection: {connection}', { connection: edge })}><Trash2 size={18} /></Button></li> })}</ul>
      {!edges.length && <p className="scenario-empty">{t('Add delivery, database write and acknowledgement connections.')}</p>}
    </fieldset>
    <fieldset disabled={disabled}><legend>{t('Processing rules')}</legend><div className="scenario-rule-options"><label><input type="checkbox" checked={!!answer.ackAfterWrite} onChange={e => onChange({ ...answer, ackAfterWrite: e.target.checked })} /><span><strong>{t('Acknowledge after database commit')}</strong><small>{t('Unchecked: acknowledge before the write.')}</small></span></label><label><input type="checkbox" checked={!!answer.deduplicate} onChange={e => onChange({ ...answer, deduplicate: e.target.checked })} /><span><strong>{t('Store message ID and effect atomically')}</strong><small>{t('Ignore an ID already stored by the transaction.')}</small></span></label></div></fieldset>
    {training && <fieldset disabled={disabled} className="scenario-experiment"><legend>{t('Failure experiment')}</legend><label>{t('Stop the consumer')}<select value={failure} onChange={e => { setFailure(e.target.value); setPrediction('') }}><option value="before-write">{t('Before the database write')}</option><option value="after-write">{t('After the write, before ack')}</option></select></label><label>{t('Predicted outcome')}<select value={prediction} onChange={e => setPrediction(e.target.value)}><option value="">{t('Select an outcome')}</option><option value="safe">{t('One effect after recovery')}</option><option value="loss">{t('The effect is lost')}</option><option value="duplicate">{t('The effect is applied twice')}</option></select></label><Button disabled={!prediction} onClick={() => experiment(failure, prediction)}><Play size={18} />{t('Run experiment')}</Button></fieldset>}
  </div>
}
