import { describe, expect, it } from 'vitest'
import type { Topic } from './contracts'
import { topicUnderstanding } from './understanding'

function topic(id: string, parent?: string, reading = true): Topic {
  return {
    concept: { id, key: id, name: id, description: id },
    relations: parent ? [{ sourceId: id, targetId: parent, kind: 'PartOf' }] : [],
    materialVersions: reading ? [id+'-material'] : [], availableFamilies: 0,
  } as Topic
}

describe('topic understanding', () => {
  it('displays zero for topics without results, including explicit null estimates', () => {
    const values = topicUnderstanding([topic('a'), topic('b'), topic('c')], [{ id: 'a', estimate: null }, { id: 'b', estimate: 0 }])
    expect([...values.values()]).toEqual([0, 0, 0])
  })

  it('uses the existing per-topic estimate and bounds malformed values', () => {
    const values = topicUnderstanding([topic('a'), topic('b'), topic('c'), topic('d')], [
      { id: 'a', estimate: .62 }, { id: 'b', estimate: -1 }, { id: 'c', estimate: 2 }, { id: 'd', estimate: NaN },
    ])
    expect([...values.values()]).toEqual([.62, 0, 1, 0])
  })

  it('includes untouched children as zero in the parent mean', () => {
    const values = topicUnderstanding([topic('root', undefined, false), topic('a', 'root'), topic('b', 'root'), topic('c', 'root')], [{ id: 'a', estimate: 1 }])
    expect(values.get('root')).toBeCloseTo(1/3)
  })

  it('recursively averages immediate children without weighting by leaf count', () => {
    const topics = [topic('root', undefined, false), topic('left', 'root', false), topic('right', 'root', false),
      topic('a', 'left'), topic('b', 'right'), topic('c', 'right'), topic('d', 'right')]
    const values = topicUnderstanding(topics, [{ id: 'a', estimate: 1 }])
    expect(values.get('left')).toBe(1)
    expect(values.get('right')).toBe(0)
    expect(values.get('root')).toBe(.5)
  })

  it('does not round intermediate section averages', () => {
    const topics = [topic('root', undefined, false), topic('section', 'root', false), topic('a', 'section'), topic('b', 'section'), topic('c', 'section'), topic('d', 'root')]
    const values = topicUnderstanding(topics, [{ id: 'a', estimate: 1 }, { id: 'd', estimate: 1 }])
    expect(values.get('root')).toBeCloseTo(2/3)
  })

  it('aggregates only pure containers, ignoring their own historic estimate', () => {
    const values = topicUnderstanding([topic('container', undefined, false), topic('mixed'), topic('a', 'container'), topic('b', 'mixed')], [
      { id: 'container', estimate: 1 }, { id: 'mixed', estimate: .8 }, { id: 'a', estimate: .2 }, { id: 'b', estimate: .1 },
    ])
    expect(values.get('container')).toBe(.2)
    expect(values.get('mixed')).toBe(.8)
  })

  it('deduplicates containment and excludes other relationship types', () => {
    const a = topic('a', 'root')
    a.relations.push(...a.relations, { sourceId: 'b', targetId: 'root', kind: 'Prerequisite' })
    const values = topicUnderstanding([topic('root', undefined, false), a, topic('b')], [{ id: 'a', estimate: .6 }, { id: 'b', estimate: 1 }])
    expect(values.get('root')).toBe(.6)
  })

  it('terminates on malformed cycles rather than blocking the topic browser', () => {
    const values = topicUnderstanding([topic('a', 'b', false), topic('b', 'a', false)], [])
    expect(values.get('a')).toBe(0)
    expect(values.get('b')).toBe(0)
  })
})
