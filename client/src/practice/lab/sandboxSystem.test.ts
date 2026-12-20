import { describe, expect, it } from 'vitest'
import { simulateSandbox, traffic, type Load } from './sandboxEngine'
import { parseBoard, paste, section, wireId, type Board } from './sandboxModel'
import { arrange, template, templates, type Template } from './sandboxTemplates'

const load: Load = { rate: 100, seconds: 5, type: 'read', keys: 20, pattern: 'steady' }
function simulate(board: Board, overrides: Partial<Load> = {}) {
  const source = board.blocks[0].id
  return simulateSandbox(board.blocks, board.edges, source, traffic({ ...load, ...overrides }, [source]), false)
}
describe('system design sandbox', () => {
  it.each(Object.keys(templates) as Template[])('round trips the %s example and delivers one request', (key) => {
    const board = template(key)
    const parsed = parseBoard(JSON.stringify(board))
    expect(parsed).toEqual(board)
    expect(simulate(parsed, { rate: 1, seconds: 1 }).correct).toBe(1)
    expect(arrange(board).edges).toEqual(board.edges)
  })
  it('replays a load deterministically and relieves a bottleneck with a replica', () => {
    const board = template('web')
    const result = simulate(board)
    expect(simulate(board)).toEqual(result)
    expect(result.correct).toBeLessThan(500)
    expect(result.p95).toBe(43)
    expect(result.stats.get('sql-6')!.failed).toBe(result.lost.length)
    board.blocks[5].replicas = 2
    expect(simulate(board).correct).toBe(500)
  })
  it('splits traffic, drains failed targets and bypasses cache for writes', () => {
    const board = template('web')
    board.blocks[4].hit = 100
    expect(simulate(board).stats.get('service-3')?.received).toBe(250)
    board.blocks[2].down = true
    const read = simulate(board)
    expect(read.stats.get('service-3')?.received).toBe(0)
    expect(read.stats.get('service-4')?.received).toBe(500)
    expect(read.stats.get('sql-6')?.received).toBe(0)
    expect(simulate(board, { type: 'write' }).stats.get('sql-6')?.received).toBe(500)
    board.blocks[3].down = true
    expect(simulate(board).correct).toBe(0)
  })
  it('queues a burst in arrival order, accounts for waiting and rejects overflow', () => {
    const board = template('jobs')
    const q = board.blocks.find((b) => b.role === 'queue')!
    q.capacity = 10
    q.buffer = 3
    const result = simulate(board, { seconds: 1, rate: 8, pattern: 'burst' })
    expect(result.stats.get(q.id)).toMatchObject({ peakQueue: 3, wait: 300, failed: 4 })
    expect(result.lost).toEqual(['#5', '#6', '#7', '#8'])
    expect(result.correct).toBe(4)
    expect(result.events.every((e, i) => !i || result.events[i - 1].ms <= e.ms)).toBe(true)
  })
  it('counts fan-out once and fails an incomplete branch even when siblings deliver', () => {
    const board = template('orders')
    const request = { rate: 1, seconds: 1 }
    const ok = simulate(board, request)
    expect(ok.events.filter((e) => e.kind === 'effect')).toHaveLength(3)
    expect(ok.correct).toBe(1)
    board.edges.at(-1)!.failure = 100
    const failure = simulate(board, request)
    expect(failure.correct).toBe(0)
    expect(failure.lost).toEqual(['#1'])
    expect(failure.events.find((e) => e.bad)?.wire).toBe(wireId(board.edges.at(-1)!))
  })
  it('routes a hot key to a single shard and applies link latency', () => {
    const board = template('shards')
    const hot = simulate(board, { keys: 1 })
    expect(hot.stats.get('sql-4')?.received).toBe(500)
    expect(hot.stats.get('sql-6')?.received).toBe(0)
    board.edges[0].latency = 102
    expect(simulate(board, { keys: 1 }).p95).toBe(hot.p95 + 100)
  })
  it('filters destinations by type and retries only failed links', () => {
    const board = template('web')
    board.blocks[1].routing = 'all'
    board.edges[1].filter = 'read'
    board.edges[2].filter = 'write'
    const reads = simulate(board, { seconds: 1, rate: 10 })
    expect(reads.stats.get('service-4')?.received).toBe(0)
    expect(reads.stats.get('service-3')?.received).toBe(10)
    Object.assign(board.edges[2], { failure: 100, retries: 2, backoff: 50 })
    const write = simulate(board, { type: 'write', seconds: 1, rate: 1 })
    expect(write.events.map((e) => e.kind)).toEqual(['publish', 'retry', 'retry', 'disconnect'])
    expect(write.elapsed).toBe(109)
    expect(write.links.get(wireId(board.edges[2]))).toBe(3)
    expect(write.lost).toEqual(['#1'])
  })
  it('rejects invalid imports and preserves exactly the internal wires of a copy', () => {
    const board = template('web')
    const copy = section(board, ['balancer-2', 'service-3', 'service-4'])
    expect(copy.edges).toHaveLength(2)
    const pasted = paste(board, copy, 20, 400)
    expect(parseBoard(JSON.stringify(pasted))).toEqual(pasted)
    expect(pasted.edges.at(-1)).toMatchObject({ from: 'balancer-7', to: 'service-9' })
    for (const broken of [
      { ...board, version: 2 },
      { ...board, blocks: board.blocks.slice(1) },
      { ...board, edges: [...board.edges, board.edges[0]] },
      { ...board, blocks: [...board.blocks, board.blocks[0]] },
      { ...board, blocks: [{ ...board.blocks[0], capacity: 0 }, ...board.blocks.slice(1)] },
    ])
      expect(() => parseBoard(JSON.stringify(broken))).toThrow()
  })
  it('bounds exponential fan-out without reporting partial success', () => {
    const board = template('orders')
    for (const b of board.blocks) b.capacity = 100000
    for (let i = 0; i < 20; i++) {
      const sink = { ...board.blocks.at(-1)!, id: 'mail-' + (100 + i) }
      board.blocks.push(sink)
      board.edges.push({ ...board.edges.at(-1)!, to: sink.id })
    }
    expect(simulate(board, { rate: 500, seconds: 10 }).limited).toBe(true)
  })
})
