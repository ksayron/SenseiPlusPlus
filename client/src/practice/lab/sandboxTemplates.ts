import { createBlock, outputs, type Block, type BlockRole, type Board } from './sandboxModel'

export const templates = {
  web: ['Cached web API', 'Веб-API с кешем'],
  jobs: ['Background jobs', 'Фоновые задачи'],
  orders: ['Order events', 'События заказов'],
  shards: ['Sharded storage', 'Шардированное хранилище'],
  payments: ['Payment router', 'Маршрутизация платежей'],
} as const
export type Template = keyof typeof templates

export function template(key: Template): Board {
  const blocks: Block[] = [],
    edges: Board['edges'] = []
  function add(role: BlockRole, col: number, row = 0, settings: Partial<Block> = {}) {
    const block = { ...createBlock(role, blocks.length + 1, col * 260, row * 150), ...settings }
    blocks.push(block)
    return block
  }
  function link(a: Block, b: Block, label = '', port = outputs(a)[0]) {
    edges.push({ from: a.id, to: b.id, port, label, latency: 2 })
  }
  const client = add(key === 'payments' ? 'source' : 'client', 0)
  switch (key) {
    case 'web': {
      const lb = add('balancer', 1),
        a = add('service', 2, -0.6),
        b = add('service', 2, 0.6)
      const cache = add('cache', 3, 0, { hit: 70 }),
        db = add('sql', 4, 0, { capacity: 30 })
      link(client, lb, 'HTTPS')
      link(lb, a)
      link(lb, b)
      link(a, cache)
      link(b, cache)
      link(cache, db, 'SQL')
      break
    }
    case 'jobs': {
      const api = add('gateway', 1),
        q = add('queue', 2, 0, { capacity: 60, buffer: 90 }),
        db = add('storage', 4)
      link(client, api, 'POST')
      link(api, q, 'AMQP')
      for (const row of [-0.6, 0.6]) {
        const w = add('worker', 3, row)
        link(q, w)
        link(w, db)
      }
      break
    }
    case 'orders': {
      const api = add('service', 1),
        topic = add('topic', 2)
      link(client, api, 'POST')
      link(api, topic)
      const worker = add('worker', 3, -1)
      link(topic, worker)
      link(worker, add('sql', 4, -1))
      link(topic, add('search', 3))
      link(topic, add('mail', 3, 1))
      break
    }
    case 'shards': {
      const app = add('service', 1, 0, { replicas: 4 }),
        router = add('router', 2)
      link(client, app, 'GET')
      link(app, router)
      for (const row of [-1, 0, 1]) {
        const db = add('sql', 3, row)
        link(router, db)
        link(db, add('replica', 4, row))
      }
      break
    }
    case 'payments': {
      const broker = add('broker', 1)
      const handler = add('handler', 2, 0, {
        rules: [
          { condition: 'notice', action: 'alternate' },
          { condition: 'always', action: 'forward' },
        ],
      })
      link(client, broker)
      link(broker, handler)
      link(handler, add('ledger', 3, -0.6))
      link(handler, add('mail', 3, 0.6), '', 'alternate')
    }
  }
  return { version: 1, blocks, edges }
}

// Rank by the longest dependency chain. Cyclic remainders still get distinct slots.
export function arrange(board: Board, vertical = false): Board {
  const rank = new Map<string, number>(),
    degree = new Map(board.blocks.map((b) => [b.id, 0]))
  for (const e of board.edges) degree.set(e.to, degree.get(e.to)! + 1)
  const ready = board.blocks.filter((b) => !degree.get(b.id)).map((b) => b.id)
  for (const id of ready) {
    for (const edge of board.edges.filter((e) => e.from === id)) {
      rank.set(edge.to, Math.max(rank.get(edge.to) ?? 0, (rank.get(id) ?? 0) + 1))
      degree.set(edge.to, degree.get(edge.to)! - 1)
      if (!degree.get(edge.to)) ready.push(edge.to)
    }
  }
  const columns = new Map<number, Block[]>()
  for (const b of board.blocks) {
    const i = rank.get(b.id) ?? 0
    if (!columns.has(i)) columns.set(i, [])
    columns.get(i)!.push(b)
  }
  return {
    ...board,
    vertical,
    blocks: board.blocks.map((b) => {
      const col = rank.get(b.id) ?? 0,
        items = columns.get(col)!
      const row = items.indexOf(b) - (items.length - 1) / 2
      return vertical ? { ...b, x: row * 210, y: col * 160 } : { ...b, x: col * 260, y: row * 160 }
    }),
  }
}
