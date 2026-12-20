import { z } from 'zod'
import type { Rule, Edge } from './model'

export const groups = {
  entry: ['Traffic', 'Трафик', '#80caff'],
  edge: ['Network', 'Сеть', '#bdadff'],
  compute: ['Compute', 'Вычисления', '#76dfce'],
  async: ['Messaging', 'Сообщения', '#ffbc80'],
  data: ['Storage', 'Хранение данных', '#98d989'],
  outside: ['Integrations', 'Интеграции', '#f8a5cd'],
  docs: ['Annotations', 'Пояснения', '#ead089'],
} as const

// Defaults are illustrative parameters of the local model, in ms and requests/s per replica.
function part(group: keyof typeof groups, en: string, ru: string, latency: number, capacity: number, port = 'forward') {
  return { group, en, ru, latency, capacity, port }
}
export const catalog = {
  client: part('entry', 'Web client', 'Веб-клиент', 0, 10000, 'publish'),
  mobile: part('entry', 'Mobile app', 'Мобильное приложение', 25, 10000, 'publish'),
  source: part('entry', 'Producer', 'Поставщик', 0, 10000, 'publish'),
  gateway: part('edge', 'API gateway', 'API-шлюз', 4, 500),
  balancer: part('edge', 'Load balancer', 'Балансировщик', 1, 5000),
  limiter: part('edge', 'Rate limiter', 'Ограничитель запросов', 1, 50),
  cdn: part('edge', 'CDN', 'CDN', 6, 5000, 'miss'),
  router: part('edge', 'Shard router', 'Маршрутизатор шардов', 2, 1000),
  service: part('compute', 'Service', 'Сервис', 12, 100),
  worker: part('compute', 'Worker', 'Фоновый обработчик', 25, 40),
  handler: part('compute', 'Handler', 'Обработчик', 3, 500),
  function: part('compute', 'Function', 'Функция', 40, 25),
  custom: part('compute', 'Custom component', 'Свой компонент', 5, 200),
  broker: part('async', 'Broker', 'Брокер', 4, 500, 'delivery'),
  queue: part('async', 'Message queue', 'Очередь сообщений', 2, 50, 'delivery'),
  topic: part('async', 'Pub/sub topic', 'Тема pub/sub', 3, 500, 'delivery'),
  cache: part('data', 'Cache', 'Кеш', 2, 1500, 'miss'),
  sql: part('data', 'SQL database', 'База данных SQL', 20, 60, 'replicate'),
  replica: part('data', 'Read replica', 'Реплика для чтения', 8, 150, ''),
  kv: part('data', 'Key-value store', 'Хранилище ключей', 4, 800, ''),
  storage: part('data', 'Object storage', 'Объектное хранилище', 45, 200, ''),
  search: part('data', 'Search index', 'Поисковый индекс', 15, 120, ''),
  ledger: part('data', 'Ledger', 'Хранилище', 8, 200, ''),
  mail: part('outside', 'Notifier', 'Уведомитель', 35, 80, ''),
  api: part('outside', 'External API', 'Внешний API', 90, 50, ''),
  note: part('docs', 'Sticky note', 'Заметка', 0, 1, ''),
}
export type BlockRole = keyof typeof catalog
export const roles = Object.keys(catalog) as BlockRole[]
export const packets = {
  read: ['Read', 'Чтение'],
  write: ['Write', 'Запись'],
  event: ['Event', 'Событие'],
  credit: ['Credit', 'Зачисление'],
  refund: ['Refund', 'Возврат'],
  notice: ['Notification', 'Уведомление'],
} as const
export type PacketType = keyof typeof packets
export type Packet = { id: string; type: PacketType; at?: number; key?: number; source?: string }
export const ports: Record<string, [string, string]> = {
  publish: ['Publish', 'Публикация'],
  delivery: ['Deliver', 'Доставка'],
  forward: ['Forward', 'Передача'],
  alternate: ['Alternate', 'Другой выход'],
  miss: ['Miss', 'Промах'],
  replicate: ['Replicate', 'Репликация'],
}
export const strategies = {
  all: ['All destinations', 'Все адресаты'],
  round: ['Round robin', 'По очереди'],
  hash: ['By key', 'По ключу'],
  healthy: ['Healthy targets only', 'Только доступные узлы'],
  first: ['First available', 'Первый доступный'],
} as const
const id = z.string().regex(/^[a-z]+-[1-9]\d{0,7}$/)
const pct = z.int().min(0).max(100)
const ms = z.int().min(0).max(60000)
const settings = z.object({
  name: z.string().max(64),
  text: z.string().max(600),
  latency: ms,
  failure: pct,
  down: z.boolean(),
  capacity: z.int().min(1).max(100000),
  replicas: z.int().min(1).max(100),
  hit: pct,
  buffer: z.int().min(0).max(10000),
  routing: z.enum(Object.keys(strategies) as (keyof typeof strategies)[]),
})
export type Block = { id: string; role: BlockRole; x: number; y: number; rules: Rule[] } & Partial<
  z.infer<typeof settings>
>
export type Wire = Edge & {
  label?: string
  latency?: number
  failure?: number
  down?: boolean
  filter?: PacketType
  retries?: number
  backoff?: number
}
export type Board = { version: 1; vertical?: boolean; blocks: Block[]; edges: Wire[] }
export const blank: Board = { version: 1, blocks: [], edges: [] }
export const isSource = (b: Block) => catalog[b.role].group === 'entry'
export const accepts = (b: Block) => !isSource(b) && b.role !== 'note'
export const isCache = (b: Block) => b.role === 'cache' || b.role === 'cdn'
export const isQueue = (b: Block) => b.role === 'queue' || b.role === 'broker'
export const outputs = (b: Block) =>
  b.role === 'handler' ? ['forward', 'alternate'] : [catalog[b.role].port].filter(Boolean)
export const title = (b: Block, ru: boolean) =>
  b.name?.trim() || catalog[b.role][ru ? 'ru' : 'en'] + ' ' + b.id.split('-')[1]
export const wireId = (e: Edge) => [e.from, e.port, e.to].join('.')
export function config(b: Block) {
  const { capacity, latency } = catalog[b.role]
  const routing: keyof typeof strategies =
    b.role === 'balancer' ? 'healthy' : b.role === 'router' ? 'hash' : isQueue(b) ? 'round' : 'all'
  return { capacity, latency, routing, replicas: 1, hit: 80, buffer: 100, down: false, failure: 0, ...b }
}
export function createBlock(role: BlockRole, n: number, x: number, y: number): Block {
  return {
    id: role + '-' + n,
    role,
    x,
    y,
    rules: role === 'handler' ? [{ condition: 'always', action: 'forward' }] : [],
  }
}
export const nextId = (board: Board) => Math.max(0, ...board.blocks.map((b) => Number(b.id.split('-')[1]))) + 1
export const maxBlocks = 250
export const maxWires = 1500
export function canConnect(board: Board, edge: Edge) {
  const from = board.blocks.find((b) => b.id === edge.from),
    to = board.blocks.find((b) => b.id === edge.to)
  return (
    !!from &&
    !!to &&
    from !== to &&
    outputs(from).includes(edge.port) &&
    accepts(to) &&
    board.edges.length < maxWires &&
    !board.edges.some((e) => wireId(e) === wireId(edge))
  )
}
const position = z.number().min(-1000000).max(1000000)
const schema = z.object({
  version: z.literal(1),
  vertical: z.boolean().optional(),
  blocks: z
    .array(
      settings
        .partial()
        .extend({
          id,
          role: z.enum(roles),
          x: position,
          y: position,
          rules: z
            .array(
              z.object({
                condition: z.enum(['always', ...Object.keys(packets)]),
                action: z.enum(['forward', 'alternate', 'drop']),
              }),
            )
            .max(32),
        }),
    )
    .max(maxBlocks),
  edges: z
    .array(
      z.object({
        from: id,
        to: id,
        port: z.string().max(20),
        label: z.string().max(32).optional(),
        latency: ms.optional(),
        failure: pct.optional(),
        down: z.boolean().optional(),
        filter: z.enum(Object.keys(packets) as PacketType[]).optional(),
        retries: z.int().min(0).max(5).optional(),
        backoff: ms.optional(),
      }),
    )
    .max(maxWires),
})
export function parseBoard(json: string): Board {
  if (json.length > 2000000) throw Error('size')
  const board = schema.parse(JSON.parse(json))
  const ids = new Map(board.blocks.map((b) => [b.id, b]))
  const links = new Set<string>()
  if (ids.size !== board.blocks.length || nextId(board) > 99999000) throw Error('ids')
  for (const edge of board.edges) {
    const from = ids.get(edge.from),
      to = ids.get(edge.to)
    if (!from || !to || from === to || !outputs(from).includes(edge.port) || !accepts(to) || links.has(wireId(edge)))
      throw Error('wire')
    links.add(wireId(edge))
  }
  return board
}
export function section(board: Board, ids: string[]): Board {
  const chosen = new Set(ids)
  return {
    version: 1,
    vertical: board.vertical,
    blocks: board.blocks.filter((b) => chosen.has(b.id)),
    edges: board.edges.filter((e) => chosen.has(e.from) && chosen.has(e.to)),
  }
}
export function paste(board: Board, copy: Board, dx: number, dy: number) {
  const ids = new Map<string, string>()
  let n = nextId(board)
  const blocks = copy.blocks.map((b) => {
    const id = b.role + '-' + n++
    ids.set(b.id, id)
    return { ...b, id, x: b.x + dx, y: b.y + dy }
  })
  const edges = copy.edges.map((e) => ({ ...e, from: ids.get(e.from)!, to: ids.get(e.to)! }))
  return { ...board, blocks: [...board.blocks, ...blocks], edges: [...board.edges, ...edges] }
}
