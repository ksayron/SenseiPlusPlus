import { useState, type CSSProperties } from 'react'
import {
  Handle,
  Position,
  type Node,
  type NodeProps,
  BaseEdge,
  getBezierPath,
  type EdgeProps,
  type Edge,
} from '@xyflow/react'
import {
  ArrowDown,
  ArrowUp,
  Boxes,
  Braces,
  Cable,
  Cloud,
  Copy,
  Database,
  DatabaseBackup,
  FolderOpen,
  Globe,
  HardDrive,
  Inbox,
  Layers,
  ListOrdered,
  Mail,
  Monitor,
  Network,
  Plus,
  Radio,
  Route,
  Search,
  Server,
  ShieldCheck,
  Smartphone,
  Split,
  StickyNote,
  Trash2,
  Workflow,
  X,
  Zap,
  type LucideIcon,
} from 'lucide-react'
import {
  accepts,
  canConnect,
  catalog,
  config,
  groups,
  isCache,
  isQueue,
  outputs,
  packets,
  ports,
  roles,
  strategies,
  title,
  wireId,
  type Block,
  type BlockRole,
  type Board,
  type Wire,
} from './sandboxModel'
import type { Stats } from './sandboxEngine'
import { RuleHandle } from './RuleHandle'

const icons: Record<BlockRole, LucideIcon> = {
  client: Monitor,
  mobile: Smartphone,
  source: Boxes,
  balancer: Network,
  gateway: Globe,
  limiter: ShieldCheck,
  cdn: Cloud,
  router: Split,
  service: Server,
  worker: Zap,
  handler: Workflow,
  function: Braces,
  custom: Layers,
  broker: Inbox,
  queue: ListOrdered,
  topic: Radio,
  cache: Layers,
  sql: Database,
  replica: DatabaseBackup,
  kv: HardDrive,
  storage: FolderOpen,
  search: Search,
  ledger: Database,
  mail: Mail,
  api: Cable,
  note: StickyNote,
}
function tint(role: BlockRole) {
  return { '--tint': groups[catalog[role].group][2] } as CSSProperties
}
export type PartNode = Node<{ block: Block; ru: boolean; vertical?: boolean; stats?: Stats; active?: string }, 'part'>
export function Part({ data, selected }: NodeProps<PartNode>) {
  const { block, ru, stats, active } = data,
    b = config(block)
  const Icon = icons[b.role],
    out = outputs(b),
    name = title(b, ru)
  if (b.role === 'note')
    return (
      <div className="sd-note" title={b.text}>
        <strong>{name}</strong>
        {b.text}
      </div>
    )
  return (
    <div
      style={tint(b.role)}
      className={
        'sd-part' + (selected ? ' chosen' : '') + (active ? ' live' : '') + (b.down || stats?.failed ? ' fault' : '')
      }
      title={name}
    >
      {accepts(b) && <Handle type="target" position={data.vertical ? Position.Top : Position.Left} id="in" />}
      <div>
        <Icon size={22} />
        <strong>{name}</strong>
      </div>
      <small>
        {b.down ? (
          ru ? (
            'Отключён'
          ) : (
            'Offline'
          )
        ) : stats ? (
          <>
            {stats.received} {ru ? 'вход.' : 'in'} · {stats.failed} {ru ? 'ошиб.' : 'failed'}
          </>
        ) : (
          <>
            {b.replicas} × {b.capacity}/{ru ? 'с' : 's'} · {b.latency} {ru ? 'мс' : 'ms'}
          </>
        )}
      </small>
      {out.map((port, i) => (
        <Handle
          key={port}
          type="source"
          position={data.vertical ? Position.Bottom : Position.Right}
          id={port}
          title={ports[port][+ru]}
          style={{ [data.vertical ? 'left' : 'top']: out.length === 1 ? '50%' : i ? '75%' : '25%' }}
        >
          {out.length > 1 && <span>{i ? 'B' : 'A'}</span>}
        </Handle>
      ))}
    </div>
  )
}
export type FlowWire = Edge<{ active?: string; playing: boolean; speed: number }, 'route'>
export function RouteEdge(props: EdgeProps<FlowWire>) {
  const [path, x, y] = getBezierPath(props)
  const { id, markerEnd, label, data, style } = props
  return (
    <g data-wire={id}>
      <BaseEdge id={id} path={path} markerEnd={markerEnd} style={style} interactionWidth={24} />
      {label && (
        <text className="sd-edge-label" x={x} y={y - 7} textAnchor="middle">
          {label}
        </text>
      )}
      {data?.active && (
        <circle
          className="traffic"
          data-type={data.active}
          r={6}
          fill="#b9edff"
          stroke="#159cdb"
          strokeWidth="2"
          cx={data.playing ? 0 : x}
          cy={data.playing ? 0 : y}
        >
          {data.playing && <animateMotion path={path} dur={700 / data.speed + 'ms'} fill="freeze" />}
        </circle>
      )}
    </g>
  )
}
export function Library({
  ru,
  add,
  close,
  origin,
}: {
  ru: boolean
  origin?: string
  add: (role: BlockRole) => void
  close: () => void
}) {
  const [query, search] = useState('')
  const found = roles.filter(
    (role) =>
      (!origin || !['entry', 'docs'].includes(catalog[role].group)) &&
      [role, catalog[role].en, catalog[role].ru].join(' ').toLowerCase().includes(query.trim().toLowerCase()),
  )
  return (
    <aside className="sd-library">
      <h2>
        {ru ? 'Компоненты' : 'Components'}
        <button onClick={close} title={ru ? 'Скрыть компоненты' : 'Hide components'}>
          <X />
        </button>
      </h2>
      {origin && (
        <p className="sd-origin">
          {ru ? 'Подключить к узлу ' : 'Connect to '}
          {origin}
        </p>
      )}
      <label className="sd-find">
        <Search />
        <input
          type="search"
          value={query}
          onChange={(e) => search(e.target.value)}
          placeholder={ru ? 'Поиск компонентов' : 'Find a component'}
          aria-label={ru ? 'Поиск компонентов' : 'Find a component'}
        />
      </label>
      <div className="sd-shelf">
        {!found.length && <p>{ru ? 'Компоненты не найдены.' : 'No components found.'}</p>}
        {Object.entries(groups).map(([group, text]) => {
          const list = found.filter((role) => catalog[role].group === group)
          return (
            !!list.length && (
              <section key={group}>
                <h3>{text[+ru]}</h3>
                {list.map((role) => {
                  const Icon = icons[role]
                  return (
                    <button
                      key={role}
                      style={tint(role)}
                      draggable
                      onDragStart={(e) => {
                        e.dataTransfer.setData('application/sensei-component', role)
                        e.dataTransfer.effectAllowed = 'copy'
                      }}
                      onClick={() => add(role)}
                    >
                      <Icon />
                      {catalog[role][ru ? 'ru' : 'en']}
                      <Plus />
                    </button>
                  )
                })}
              </section>
            )
          )
        })}
      </div>
    </aside>
  )
}

export function NumberField({
  label,
  value,
  update,
  min = 0,
  max = 100,
}: {
  label: string
  value: number
  update: (n: number) => void
  min?: number
  max?: number
}) {
  const [draft, setDraft] = useState<string>()
  return (
    <label>
      {label}
      <input
        type="number"
        min={min}
        max={max}
        value={draft ?? value}
        onChange={(e) => {
          const v = e.target.valueAsNumber
          setDraft(e.target.value)
          if (Number.isInteger(v) && v >= min && v <= max) update(v)
        }}
        onBlur={() => setDraft(undefined)}
        onKeyDown={(e) => {
          if (e.key === 'Enter') e.currentTarget.blur()
        }}
      />
    </label>
  )
}

type InspectorProps = {
  board: Board
  ru: boolean
  block?: Block
  edge?: Wire
  count: number
  stats?: Stats
  close: () => void
  change: (b: Board) => void
  remove: () => void
  duplicate: () => void
  selectWire: (id: string) => void
  savePart: () => void
}
export function Inspector({
  board,
  ru,
  block,
  edge,
  count,
  stats,
  close,
  change,
  remove,
  duplicate,
  selectWire,
  savePart,
}: InspectorProps) {
  const copyText = (en: string, local: string) => (ru ? local : en)
  const b = block && config(block)
  const label = (id: string) => title(board.blocks.find((n) => n.id === id)!, ru)
  const patch = (delta: Partial<Block>) =>
    change({ ...board, blocks: board.blocks.map((n) => (n === block ? { ...n, ...delta } : n)) })
  const update = (delta: Partial<Wire>) =>
    change({ ...board, edges: board.edges.map((e) => (e === edge ? { ...e, ...delta } : e)) })
  const edit = b ? patch : update
  const item = b ?? edge
  const rules = b?.rules ?? []
  function move(i: number, j: number) {
    const next = [...rules]
    next.splice(j, 0, ...next.splice(i, 1))
    patch({ rules: next })
  }
  return (
    <aside className="sd-inspector">
      <h2>
        {b
          ? catalog[b.role][ru ? 'ru' : 'en']
          : edge
            ? copyText('Connection', 'Соединение')
            : copyText('Selected', 'Выбрано') + ' · ' + count}
        <button onClick={close} title={copyText('Close properties', 'Закрыть свойства')}>
          <X />
        </button>
      </h2>
      <div className="sd-fields">
        {edge && (
          <>
            <strong>
              {label(edge.from)} → {label(edge.to)}
            </strong>
            <label>
              {copyText('Protocol or label', 'Протокол или подпись')}
              <input
                maxLength={32}
                placeholder="HTTP, gRPC, AMQP"
                value={edge.label ?? ''}
                onChange={(e) => update({ label: e.target.value })}
              />
            </label>
          </>
        )}
        {edge && (
          <>
            <label>
              {copyText('Accept packets', 'Принимать пакеты')}
              <select
                value={edge.filter ?? ''}
                onChange={(e) => update({ filter: (e.target.value || undefined) as Wire['filter'] })}
              >
                <option value="">{copyText('Any type', 'Любой тип')}</option>
                {Object.entries(packets).map(([id, text]) => (
                  <option key={id} value={id}>
                    {text[+ru]}
                  </option>
                ))}
              </select>
            </label>
            <NumberField
              label={copyText('Retries on link failure', 'Повторы при сбое соединения')}
              max={5}
              value={edge.retries ?? 0}
              update={(retries) => update({ retries })}
            />
            {!!edge.retries && (
              <NumberField
                label={copyText('Retry delay, ms', 'Задержка повтора, мс')}
                max={60000}
                value={edge.backoff ?? 100}
                update={(backoff) => update({ backoff })}
              />
            )}
          </>
        )}
        {b && (
          <label>
            {copyText('Name', 'Название')}
            <input
              maxLength={64}
              value={b.name ?? ''}
              placeholder={title({ ...b, name: '' }, ru)}
              onChange={(e) => patch({ name: e.target.value })}
            />
          </label>
        )}
        {item && b?.role !== 'note' && (
          <>
            <label className="sd-check">
              <input type="checkbox" checked={!!item.down} onChange={(e) => edit({ down: e.target.checked })} />
              {copyText('Simulate outage', 'Имитировать отказ')}
            </label>
            <div className="sd-pair">
              <NumberField
                label={copyText('Latency, ms', 'Задержка, мс')}
                value={item.latency ?? 0}
                max={60000}
                update={(latency) => edit({ latency })}
              />
              <NumberField
                label={copyText('Errors, %', 'Ошибки, %')}
                value={item.failure ?? 0}
                update={(failure) => edit({ failure })}
              />
            </div>
            {b && (
              <>
                <div className="sd-pair">
                  <NumberField
                    label={copyText('Req/s per replica', 'Запр./с на реплику')}
                    min={1}
                    max={100000}
                    value={b.capacity}
                    update={(capacity) => patch({ capacity })}
                  />
                  <NumberField
                    label={copyText('Replicas', 'Реплики')}
                    min={1}
                    value={b.replicas}
                    update={(replicas) => patch({ replicas })}
                  />
                </div>
                {isCache(b) && (
                  <NumberField
                    label={copyText('Cache hits, %', 'Попадания в кеш, %')}
                    value={b.hit}
                    update={(hit) => patch({ hit })}
                  />
                )}
                {isQueue(b) && (
                  <NumberField
                    label={copyText('Buffer size, packets', 'Размер буфера в пакетах')}
                    max={10000}
                    value={b.buffer}
                    update={(buffer) => patch({ buffer })}
                  />
                )}
                {!!outputs(b).length && (
                  <label>
                    {copyText('Routing per output', 'Маршрутизация на выходе')}
                    <select value={b.routing} onChange={(e) => patch({ routing: e.target.value as Block['routing'] })}>
                      {Object.entries(strategies).map(([key, text]) => (
                        <option key={key} value={key}>
                          {text[+ru]}
                        </option>
                      ))}
                    </select>
                  </label>
                )}
                {stats && (
                  <p>
                    {copyText('Received', 'Получено')} {stats.received} · {copyText('Errors', 'Ошибки')} {stats.failed}
                    {isCache(b) && ' · ' + copyText('Hits', 'Попадания') + ' ' + stats.hits}
                    {isQueue(b) &&
                      ' · ' +
                        copyText('Peak queue', 'Макс. очередь') +
                        ' ' +
                        stats.peakQueue +
                        ' · ' +
                        copyText('Max wait', 'Макс. ожидание') +
                        ' ' +
                        Math.round(stats.wait) +
                        copyText(' ms', ' мс')}
                  </p>
                )}
              </>
            )}
          </>
        )}
        {b?.role === 'handler' && (
          <section>
            <h3>{copyText('First matching rule', 'Первое подходящее правило')}</h3>
            {rules.map((r, i) => (
              <div key={i} className="rule">
                <RuleHandle
                  index={i}
                  length={rules.length}
                  move={move}
                  label={copyText('Reorder rule ', 'Переместить правило ') + (i + 1)}
                />
                <div>
                  <select
                    aria-label={copyText('Condition ', 'Условие ') + (i + 1)}
                    value={r.condition}
                    onChange={(e) =>
                      patch({ rules: rules.map((v, j) => (i === j ? { ...v, condition: e.target.value } : v)) })
                    }
                  >
                    <option value="always">{copyText('Any type', 'Любой тип')}</option>
                    {Object.entries(packets).map(([key, text]) => (
                      <option key={key} value={key}>
                        {text[+ru]}
                      </option>
                    ))}
                  </select>
                  <select
                    aria-label={copyText('Action ', 'Действие ') + (i + 1)}
                    value={r.action}
                    onChange={(e) =>
                      patch({ rules: rules.map((v, j) => (i === j ? { ...v, action: e.target.value } : v)) })
                    }
                  >
                    <option value="forward">A · {ports.forward[+ru]}</option>
                    <option value="alternate">B · {ports.alternate[+ru]}</option>
                    <option value="drop">{copyText('Drop', 'Отбросить')}</option>
                  </select>
                </div>
                <div>
                  <button disabled={!i} title={copyText('Move up', 'Поднять')} onClick={() => move(i, i - 1)}>
                    <ArrowUp />
                  </button>
                  <button
                    disabled={i === rules.length - 1}
                    title={copyText('Move down', 'Опустить')}
                    onClick={() => move(i, i + 1)}
                  >
                    <ArrowDown />
                  </button>
                  <button
                    title={copyText('Delete rule', 'Удалить правило')}
                    onClick={() => patch({ rules: rules.filter((_, j) => i !== j) })}
                  >
                    <Trash2 />
                  </button>
                </div>
              </div>
            ))}
            <button
              disabled={rules.length >= 32}
              onClick={() => patch({ rules: [...rules, { condition: 'always', action: 'alternate' }] })}
            >
              <Plus />
              {copyText('Add rule', 'Добавить правило')}
            </button>
          </section>
        )}
        {b &&
          outputs(b).map((port, index) => {
            const targets = board.blocks.filter((n) => canConnect(board, { from: b.id, to: n.id, port }))
            const name = ports[port][+ru]
            return (
              <section key={port}>
                <h3>
                  {b.role === 'handler' ? (index ? 'B · ' : 'A · ') : ''}
                  {name}
                </h3>
                {board.edges
                  .filter((e) => e.from === b.id && e.port === port)
                  .map((e) => (
                    <button className="sd-dest" key={wireId(e)} onClick={() => selectWire(wireId(e))}>
                      <Route />
                      {label(e.to)}
                    </button>
                  ))}
                <select
                  aria-label={title(b, ru) + ' · ' + name}
                  value=""
                  disabled={!targets.length}
                  onChange={(e) =>
                    change({ ...board, edges: [...board.edges, { from: b.id, port, to: e.target.value }] })
                  }
                >
                  <option value="" disabled>
                    {targets.length
                      ? copyText('Add destination', 'Добавить адресата')
                      : copyText('No other targets', 'Нет других адресатов')}
                  </option>
                  {targets.map((n) => (
                    <option key={n.id} value={n.id}>
                      {title(n, ru)}
                    </option>
                  ))}
                </select>
              </section>
            )
          })}
        {b && (
          <label>
            {copyText('Notes', 'Заметки')}
            <textarea maxLength={600} rows={3} value={b.text ?? ''} onChange={(e) => patch({ text: e.target.value })} />
          </label>
        )}
        {!!count && (
          <>
            <button onClick={duplicate}>
              <Copy />
              {copyText('Duplicate', 'Дублировать')}
            </button>
            <button onClick={savePart}>
              <Boxes />
              {copyText('Export selection', 'Экспортировать выделенное')}
            </button>
          </>
        )}
        <button className="sd-danger" onClick={remove}>
          <Trash2 />
          {copyText('Delete', 'Удалить')}
          {b ? ' ' + title(b, ru) : ''}
        </button>
      </div>
    </aside>
  )
}
