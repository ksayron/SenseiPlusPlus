import type { Trace } from './model'
import {
  accepts,
  config,
  isCache,
  isQueue,
  isSource,
  outputs,
  title,
  wireId,
  type Block,
  type Packet,
  type PacketType,
  type Wire,
} from './sandboxModel'

export type { Block, BlockRole, Packet, PacketType } from './sandboxModel'
export const sandboxLayout = (blocks: Block[], ru: boolean) => ({
  mission: { nodes: blocks.map((b) => ({ ...b, title: title(b, ru) })) },
})

export const patterns = {
  steady: ['Steady', 'Равномерно'],
  spike: ['3× spike', 'Пик ×3'],
  burst: ['All at once', 'Одновременно'],
} as const
export type Load = { rate: number; seconds: number; pattern: keyof typeof patterns; type: PacketType; keys: number }
export function traffic(load: Load, sources: string[]): Packet[] {
  const result: Packet[] = []
  for (let second = 0; second < load.seconds; second++) {
    const count = load.rate * (load.pattern === 'spike' && second === Math.floor(load.seconds / 2) ? 3 : 1)
    for (let i = 0; i < count; i++) {
      const n = result.length
      result.push({
        id: '#' + (n + 1),
        type: load.type,
        source: sources[n % sources.length],
        key: n % load.keys,
        at: load.pattern === 'burst' ? 0 : (second + i / count) * 1000,
      })
    }
  }
  return result
}

export type Stats = { received: number; failed: number; hits: number; peakQueue: number; wait: number }
export type Event = Trace & { ms: number; wire?: string; bad?: boolean }
export type Simulation = {
  passed: boolean
  correct: number
  lost: string[]
  events: Event[]
  cases: never[]
  stats: Map<string, Stats>
  links: Map<string, number>
  broken: Set<string>
  p50: number
  p95: number
  elapsed: number
  limited: boolean
  series: { sent: number; ok: number; failed: number }[]
}
type Job = { packet: Packet; node: string; time: number; path: string[]; order: number }
const earlier = (a: Job, b: Job) => a.time < b.time || (a.time === b.time && a.order < b.order)
// Stable min-heap. Requests that take slower paths enter shared queues later.
class Schedule {
  jobs: Job[] = []
  count = 0
  push(packet: Packet, node: string, time: number, path: string[]) {
    const job = { packet, node, time, path, order: this.count++ }
    let i = this.jobs.length
    while (i > 0) {
      const parent = (i - 1) >> 1
      if (!earlier(job, this.jobs[parent])) break
      this.jobs[i] = this.jobs[parent]
      i = parent
    }
    this.jobs[i] = job
  }
  pop() {
    const first = this.jobs[0],
      last = this.jobs.pop()!
    if (this.jobs.length) {
      let i = 0
      while (i * 2 + 1 < this.jobs.length) {
        let child = i * 2 + 1
        if (child + 1 < this.jobs.length && earlier(this.jobs[child + 1], this.jobs[child])) child++
        if (!earlier(this.jobs[child], last)) break
        this.jobs[i] = this.jobs[child]
        i = child
      }
      this.jobs[i] = last
    }
    return first
  }
}
function hash(value: string) {
  let h = 2166136261
  for (let i = 0; i < value.length; i++) h = Math.imul(h ^ value.charCodeAt(i), 16777619)
  return (h ^ (h >>> 16)) >>> 0
}
const budget = 60000
export function simulateSandbox(
  blocks: Block[],
  edges: Wire[],
  producer: string,
  packets: Packet[],
  ru: boolean,
): Simulation {
  const byId = new Map(blocks.map((b) => [b.id, config(b)]))
  const stats = new Map<string, Stats>(),
    links = new Map<string, number>()
  const broken = new Set<string>()
  const outgoing = new Map<string, Wire[]>()
  for (const e of edges) {
    const key = e.from + '.' + e.port
    if (!outgoing.has(key)) outgoing.set(key, [])
    outgoing.get(key)!.push(e)
  }
  const schedule = new Schedule()
  const finish = new Map<string, number>(),
    failed = new Set<string>()
  const events: Event[] = []
  const state = new Map<string, { second: number; used: number; next: number; cursor: number }>()
  let limited = false
  for (const b of blocks) {
    stats.set(b.id, { received: 0, failed: 0, hits: 0, peakQueue: 0, wait: 0 })
    state.set(b.id, { second: -1, used: 0, next: 0, cursor: 0 })
  }
  for (const p of packets) {
    const source = byId.get(p.source ?? producer)
    if (source && isSource(source)) schedule.push(p, source.id, p.at ?? 0, [])
  }
  while (schedule.jobs.length) {
    if (events.length >= budget) {
      limited = true
      break
    }
    const { packet, node: from, time, path } = schedule.pop()
    const block = byId.get(from)!,
      s = stats.get(from)!,
      runtime = state.get(from)!
    const id = packet.id
    s.received++
    let ms = time,
      rule = -1,
      port = outputs(block)[0] ?? ''
    const trace = (kind: string, en: string, local: string, edge?: Wire, bad = false) => {
      events.push({
        id,
        operationType: packet.type,
        delivery: '',
        tick: events.length + 1,
        ms,
        from,
        to: edge?.to ?? from,
        port,
        kind,
        rule,
        detail: ru ? local : en,
        wire: edge && wireId(edge),
        bad,
      })
    }
    const fail = (en: string, local: string, kind = 'disconnect', edge?: Wire) => {
      failed.add(id)
      s.failed++
      trace(kind, en, local, edge, true)
    }
    const done = (en: string, local: string) => {
      finish.set(id, Math.max(finish.get(id) ?? 0, ms))
      trace('effect', en, local)
    }
    if (path.includes(from)) {
      fail('Loop detected. Packet stopped.', 'Обнаружен цикл. Пакет остановлен.')
      continue
    }
    if (block.down) {
      fail('Component offline.', 'Компонент отключён.')
      continue
    }
    const capacity = block.capacity * block.replicas
    if (isQueue(block)) {
      const interval = 1000 / capacity
      const waiting = Math.ceil((runtime.next - time) / interval - 1e-8)
      if (waiting > block.buffer) {
        fail('Queue buffer full.', 'Буфер очереди заполнен.')
        continue
      }
      ms = Math.max(ms, runtime.next)
      runtime.next = ms + interval
      s.peakQueue = Math.max(s.peakQueue, waiting)
      s.wait = Math.max(s.wait, ms - time)
      const wait = Math.round(ms - time)
      trace('queued', 'Dequeued after ' + wait + ' ms.', 'Извлечено из очереди через ' + wait + ' мс.')
    } else {
      const second = Math.floor(time / 1000)
      if (runtime.second !== second) {
        runtime.second = second
        runtime.used = 0
      }
      if (++runtime.used > capacity) {
        fail('Rate limit exceeded.', 'Превышен лимит запросов.')
        continue
      }
    }
    ms += block.latency
    if (hash(id + from) % 100 < block.failure) {
      fail('Simulated processing error.', 'Смоделирована ошибка обработки.')
      continue
    }
    if (isCache(block)) {
      if (packet.type !== 'write' && hash('cache' + from + id) % 100 < block.hit) {
        s.hits++
        done('Cache hit.', 'Данные найдены в кеше.')
        continue
      }
      trace(
        'miss',
        packet.type === 'write' ? 'Write bypassed cache.' : 'Cache miss.',
        packet.type === 'write' ? 'Запись в обход кеша.' : 'Данных в кеше нет.',
      )
    }
    if (block.role === 'handler') {
      rule = block.rules.findIndex((r) => r.condition === 'always' || r.condition === packet.type)
      port = block.rules[rule]?.action
      if (!port || port === 'drop') {
        fail(
          port ? 'Matching rule dropped the packet.' : 'No rule matched. Packet dropped.',
          port ? 'Правило отбросило пакет.' : 'Нет подходящего правила. Пакет отброшен.',
          'ignored',
        )
        continue
      }
    }
    let targets = outgoing.get(from + '.' + port) ?? []
    if (!port || (!targets.length && ['sql', 'service', 'function', 'worker', 'custom'].includes(block.role))) {
      if (block.role === 'mail') done('Notification sent.', 'Уведомление отправлено.')
      else if (block.role === 'ledger' || block.role === 'sql') done('Packet recorded.', 'Пакет записан.')
      else done('Request completed.', 'Запрос выполнен.')
      continue
    }
    if (!targets.length) {
      fail('Output not connected: packet stopped.', 'Выход не подключён: пакет остановлен.')
      continue
    }
    targets = targets.filter((e) => !e.filter || e.filter === packet.type)
    if (!targets.length) {
      fail('No connection accepts this packet type.', 'Нет соединения для пакетов этого типа.')
      continue
    }
    const mode = block.routing
    if (mode === 'healthy' || mode === 'first') {
      targets = targets.filter((e) => !e.down && !byId.get(e.to)?.down)
      if (!targets.length) {
        fail('No available destinations.', 'Нет доступных адресатов.')
        continue
      }
    }
    if (mode !== 'all') {
      const index = mode === 'first' ? 0 : mode === 'hash' ? (packet.key ?? hash(id)) : runtime.cursor++
      targets = [targets[index % targets.length]]
    }
    const visited = [...path, from]
    const departure = ms
    for (const edge of targets) {
      if (schedule.count >= budget || events.length >= budget) {
        limited = true
        break
      }
      const destination = byId.get(edge.to),
        key = wireId(edge)
      ms = departure
      let delivered = false
      for (let attempt = 0; attempt <= (edge.retries ?? 0); attempt++) {
        links.set(key, (links.get(key) ?? 0) + 1)
        if (
          destination &&
          accepts(destination) &&
          !edge.down &&
          hash(id + key + '-' + attempt) % 100 >= (edge.failure ?? 0)
        ) {
          delivered = true
          break
        }
        ms += edge.latency ?? 0
        if (attempt < (edge.retries ?? 0)) {
          trace('retry', 'Connection failed. Retrying.', 'Сбой соединения. Повторная отправка.', edge)
          ms += edge.backoff ?? 100
        }
      }
      if (!delivered) {
        broken.add(key)
        fail('Connection failed.', 'Сбой соединения.', 'disconnect', edge)
        continue
      }
      if (isSource(block)) trace('publish', 'Packet published.', 'Пакет отправлен.', edge)
      else if (rule >= 0)
        trace('rule', 'Matched rule ' + (rule + 1) + '.', 'Сработало правило ' + (rule + 1) + '.', edge)
      else trace('delivery', 'Packet forwarded.', 'Пакет передан.', edge)
      schedule.push(packet, edge.to, ms + (edge.latency ?? 0), visited)
    }
    if (limited) break
  }
  events.sort((a, b) => a.ms - b.ms)
  events.forEach((e, i) => (e.tick = i + 1))
  // All branches must complete. Count original requests, never copies created by fan-out.
  const durations: number[] = [],
    lost: string[] = []
  const series: Simulation['series'] = []
  for (const packet of packets) {
    const start = packet.at ?? 0,
      second = Math.floor(start / 1000)
    const bucket = (series[second] ??= { sent: 0, ok: 0, failed: 0 })
    bucket.sent++
    if (!finish.has(packet.id) || failed.has(packet.id) || limited) {
      lost.push(packet.id)
      bucket.failed++
    } else {
      durations.push(finish.get(packet.id)! - start)
      bucket.ok++
    }
  }
  durations.sort((a, b) => a - b)
  const percentile = (q: number) => Math.round(durations[Math.ceil(q * durations.length) - 1] ?? 0)
  return {
    passed: !lost.length && !limited,
    correct: durations.length,
    events,
    cases: [],
    lost,
    stats,
    links,
    broken,
    p50: percentile(0.5),
    p95: percentile(0.95),
    elapsed: Math.round(events.at(-1)?.ms ?? 0),
    limited,
    series,
  }
}
