import { useEffect, useMemo, useRef, useState } from 'react'
import { Activity, ChevronDown, ChevronLeft, ChevronRight, ChevronUp, Pause, Play, Plus, Send, X } from 'lucide-react'
import { patterns, simulateSandbox, traffic, type Load, type Simulation } from './sandboxEngine'
import { isSource, packets, title, type Board, type PacketType } from './sandboxModel'
import { NumberField } from './SandboxParts'

export type Playback = { result?: Simulation; index: number; speed: number; playing: boolean }
type Props = { locate:(id:string)=>void; board: Board; ru: boolean; player: Playback; set: (p: Playback) => void }
export function SandboxConsole({ board, ru, player, set, locate }: Props) {
  const copyText = (en: string, local: string) => (ru ? local : en)
  const { result, index, speed, playing } = player
  const [producer, choose] = useState('')
  const [type, changeType] = useState<PacketType>('credit')
  const [batch, queue] = useState<PacketType[]>([])
  const [load, setLoad] = useState<Load>({ rate: 100, seconds: 5, pattern: 'steady', type: 'read', keys: 100 })
  const [stress, toggle] = useState(false)
  const [expanded, expand] = useState(false)
  const [single, isolate] = useState(false)
  const [previous, compare] = useState<Simulation>()
  const baseline = useRef<{ key: string; result: Simulation } | undefined>(undefined)
  const sources = board.blocks.filter(isSource)
  const source =
    (producer === '*' && sources.length > 1) || sources.some((b) => b.id === producer)
      ? producer
      : (sources[0]?.id ?? '')
  const events = result?.events
  const active = events?.[index]
  const labels = new Map(board.blocks.map((b) => [b.id, title(b, ru)]))
  const traces = useMemo(() => {
    const map = new Map<string, number[]>()
    events?.forEach((e, i) => {
      if (!map.has(e.id)) map.set(e.id, [])
      map.get(e.id)!.push(i)
    })
    return map
  }, [events])
  const summary = (r: Simulation) =>
    copyText('Delivered: ', 'Доставлено: ') +
    r.correct +
    ' / ' +
    (r.correct + r.lost.length) +
    ' · p50 ' +
    (r.correct ? r.p50 + copyText(' ms', ' мс') : '—') +
    ' · p95 ' +
    (r.correct ? r.p95 + copyText(' ms', ' мс') : '—')
  function run() {
    if (!source) return
    const ids = source === '*' ? sources.map((b) => b.id) : [source]
    const list = batch.length ? batch : [type]
    const input = stress
      ? traffic(load, ids)
      : list.map((type, i) => ({ id: '#' + (i + 1), type, source: ids[i % ids.length] }))
    const result = simulateSandbox(board.blocks, board.edges, ids[0], input, ru)
    const key = JSON.stringify([ids, stress ? load : list])
    compare(baseline.current?.key === key ? baseline.current.result : undefined)
    baseline.current = result.limited ? undefined : { key, result }
    if (!stress) queue([])
    set({
      result,
      index: 0,
      speed,
      playing: !stress && !result.limited && !matchMedia('(prefers-reduced-motion: reduce)').matches,
    })
    isolate(stress)
    expand(true)
  }
  const seek = (i: number) => set({ ...player, index: i, playing: false })
  const trace = active ? (traces.get(active.id) ?? []) : []
  const localIndex = trace.indexOf(index)
  const position = single ? localIndex : index
  const busiest = result && [...result.stats].filter(([,v])=>v.wait>0).sort((a,b)=>b[1].wait-a[1].wait)[0]
  const firstFailure = useMemo(() => events?.find((e) => e.bad), [events])
  const steps = single ? trace.length : (events?.length ?? 0)
  const at = (step: number) => (single ? trace[step] : step)
  const next = at(Math.min(position + 1, steps - 1))
  useEffect(() => {
    if (!playing || !events) return
    const timer = setTimeout(() => set({ ...player, index: next, playing: position + 1 < steps - 1 }), 720 / speed)
    return () => clearTimeout(timer)
  }, [events, next, position, steps, playing, player, set, speed])
  const maximum = Math.max(1, ...(result?.series.map((b) => b.sent) ?? []))
  const total = result ? result.correct + result.lost.length : 0
  return (
    <footer className="sd-console">
      <form
        className="sd-traffic"
        onSubmit={(e) => {
          e.preventDefault()
          run()
        }}
      >
        <div className="sd-mode">
          <button type="button" aria-pressed={!stress} onClick={() => toggle(false)}>
            <Send />
            {copyText('Packet', 'Пакет')}
          </button>
          <button type="button" aria-pressed={stress} onClick={() => toggle(true)}>
            <Activity />
            {copyText('Load test', 'Нагрузка')}
          </button>
        </div>
        {sources.length > 1 && (
          <select aria-label={copyText('Source', 'Источник')} value={source} onChange={(e) => choose(e.target.value)}>
            {sources.map((b) => (
              <option key={b.id} value={b.id}>
                {title(b, ru)}
              </option>
            ))}
            <option value="*">{copyText('All sources', 'Все источники')}</option>
          </select>
        )}
        <select
          aria-label={copyText('Packet type', 'Тип пакета')}
          value={stress ? load.type : type}
          onChange={(e) => {
            const type = e.target.value as PacketType
            if (stress) setLoad({ ...load, type })
            else changeType(type)
          }}
        >
          {Object.entries(packets).map(([id, text]) => (
            <option key={id} value={id}>
              {text[+ru]}
            </option>
          ))}
        </select>
        {stress ? (
          <>
            <select
              aria-label={copyText('Traffic pattern', 'Профиль нагрузки')}
              value={load.pattern}
              onChange={(e) => setLoad({ ...load, pattern: e.target.value as Load['pattern'] })}
            >
              {Object.entries(patterns).map(([id, text]) => (
                <option key={id} value={id}>
                  {text[+ru]}
                </option>
              ))}
            </select>
            <NumberField
              label={copyText('Req/s', 'Запр./с')}
              min={1}
              max={500}
              value={load.rate}
              update={(rate) => setLoad({ ...load, rate })}
            />
            <NumberField
              label={copyText('Seconds', 'Секунды')}
              min={1}
              max={10}
              value={load.seconds}
              update={(seconds) => setLoad({ ...load, seconds })}
            />
            {board.blocks.some((b) => b.routing === 'hash' || b.role === 'router') && (
              <NumberField
                label={copyText('Keys', 'Ключи')}
                min={1}
                max={5000}
                value={load.keys}
                update={(keys) => setLoad({ ...load, keys })}
              />
            )}
          </>
        ) : (
          <button type="button" disabled={!source || batch.length >= 100} onClick={() => queue([...batch, type])}>
            <Plus />
            {copyText('Add to queue', 'В очередь')}
          </button>
        )}
        {!source && (
          <span>
            {copyText(
              'Add a client or producer to send traffic.',
              'Добавьте клиент или поставщика для отправки пакетов.',
            )}
          </span>
        )}
        <button type="submit" className="sd-primary" disabled={!source} title="Ctrl + Enter">
          <Play />
          {stress
            ? copyText('Run test', 'Запустить тест')
            : batch.length
              ? copyText('Send batch', 'Отправить пачку')
              : copyText('Send packet', 'Отправить пакет')}
        </button>
      </form>
      {!stress && batch.length > 0 && (
        <div className="sd-batch">
          {batch.map((item, i) => (
            <button
              key={i}
              title={copyText('Remove from queue', 'Убрать из очереди')}
              onClick={() => queue(batch.filter((_, j) => i !== j))}
            >
              #{i + 1} {packets[item][+ru]} <X />
            </button>
          ))}
        </div>
      )}
      {result && events && active && (
        <section className="trace">
          {result.limited ? (
            <p role="alert">
              {copyText(
                'Simulation stopped at the event limit. Reduce traffic or fan-out.',
                'Достигнут предел событий. Уменьшите нагрузку или число ветвей.',
              )}
            </p>
          ) : (
            <>
              <div className="sd-results">
                <button onClick={() => expand(!expanded)} aria-expanded={expanded}>
                  {expanded ? <ChevronDown /> : <ChevronUp />}
                  {copyText('Packet trace', 'Трассировка пакета')}
                </button>
                <strong>{summary(result)}</strong>
                <span>{copyText('Lost','Потеряно')} · {result.lost.length}</span>
                {busiest && <button className="sd-wait" onClick={()=>locate(busiest[0])}>
                  {copyText('Longest wait','Макс. ожидание')} · {labels.get(busiest[0])} · {busiest[1].wait}{ru?' мс':' ms'}
                </button>}
                {firstFailure && (
                  <button
                    className="sd-danger"
                    onClick={() => {
                      expand(true)
                      isolate(true)
                      seek(firstFailure.tick - 1)
                    }}
                  >
                    {copyText('First failure', 'Первая ошибка')} {firstFailure.id}
                  </button>
                )}
                {result.series.length > 1 && (
                  <div
                    className="sd-bars"
                    aria-label={copyText('Requests by start second', 'Запросы по секундам отправки')}
                  >
                    {result.series.map((s, i) => (
                      <div
                        key={i}
                        title={i + copyText(' s · delivered ', ' с · доставлено ') + s.ok + '/' + s.sent}
                        style={{ height: (100 * s.sent) / maximum + '%' }}
                      >
                        <i style={{ height: (100 * s.ok) / s.sent + '%' }} />
                      </div>
                    ))}
                  </div>
                )}
                {previous && (
                  <span>
                    {copyText('Previous run', 'Прошлый запуск')} · {summary(previous)} · {copyText('Lost','Потеряно')} {previous.lost.length}
                    {' · Δ '}{copyText('delivered','доставлено')} {result.correct-previous.correct}
                    {previous.correct>0 && result.correct>0 && <> · Δ p95 {result.p95-previous.p95}{ru?' мс':' ms'}</>}
                  </span>
                )}
                <button
                  title={copyText('Dismiss results', 'Скрыть результаты')}
                  onClick={() => set({ index: 0, speed, playing: false })}
                >
                  <X />
                </button>
              </div>
              {expanded && (
                <>
                  <div className="sd-player">
                    <button
                      disabled={position === 0}
                      title={copyText('Previous event', 'Предыдущее событие')}
                      onClick={() => seek(at(position - 1))}
                    >
                      <ChevronLeft />
                    </button>
                    <button
                      title={playing ? copyText('Pause', 'Пауза') : copyText('Play', 'Старт')}
                      onClick={() =>
                        set({ ...player, index: position === steps - 1 ? at(0) : index, playing: !playing })
                      }
                    >
                      {playing ? <Pause /> : <Play />}
                    </button>
                    <button
                      disabled={position === steps - 1}
                      title={copyText('Next event', 'Следующее событие')}
                      onClick={() => seek(next)}
                    >
                      <ChevronRight />
                    </button>
                    <select
                      aria-label={copyText('Playback speed', 'Скорость воспроизведения')}
                      value={speed}
                      onChange={(e) => set({ ...player, speed: Number(e.target.value) })}
                    >
                      {[0.5, 1, 2, 4, 8].map((n) => (
                        <option key={n} value={n}>
                          {n}×
                        </option>
                      ))}
                    </select>
                    <input
                      type="range"
                      min={0}
                      max={steps - 1}
                      value={position}
                      aria-label={copyText('Timeline', 'Ход симуляции')}
                      onChange={(e) => seek(at(Number(e.target.value)))}
                    />
                    <code>
                      {position + 1}/{steps}
                    </code>
                    {total > 1 && (
                      <label>
                        <input
                          type="checkbox"
                          checked={single}
                          onChange={(e) => {
                            seek(index)
                            isolate(e.target.checked)
                          }}
                        />
                        {copyText('Only this packet', 'Только этот пакет')}
                      </label>
                    )}
                    <label>
                      {copyText('Packet', 'Пакет')}
                      <input
                        type="number"
                        min={1}
                        max={total}
                        key={active.id}
                        defaultValue={Number(active.id.slice(1))}
                        onBlur={(e) => {
                          const target = traces.get('#' + e.target.value)
                          if (target) seek(target[0])
                          else e.target.value = active.id.slice(1)
                        }}
                        onKeyDown={(e) => {
                          if (e.key === 'Enter') e.currentTarget.blur()
                        }}
                        onFocus={() => seek(index)}
                      />
                    </label>
                    <span>{packets[active.operationType as PacketType][+ru]}</span>
                  </div>
                  <div className="sd-log" key={active.id}>
                    {trace.slice(Math.max(0, localIndex - 100), localIndex + 101).map((i) => {
                      const e = events[i]
                      return (
                        <button
                          key={i}
                          aria-current={index === i}
                          className={e.bad ? 'sd-danger' : ''}
                          onClick={() => seek(i)}
                          ref={(el) => {
                            if (el && index === i && el.parentElement) {
                              const log = el.parentElement
                              const delta = el.getBoundingClientRect().top - log.getBoundingClientRect().top
                              if (delta < 0 || delta + el.offsetHeight > log.clientHeight) log.scrollTop += delta
                            }
                          }}
                        >
                          <code>
                            {Math.round(e.ms)} {copyText('ms', 'мс')}
                          </code>
                          <strong>
                            {labels.get(e.from)}
                            {e.from !== e.to ? ' → ' + labels.get(e.to) : ''}
                          </strong>
                          <span>{e.detail}</span>
                        </button>
                      )
                    })}
                  </div>
                </>
              )}
            </>
          )}
        </section>
      )}
    </footer>
  )
}
