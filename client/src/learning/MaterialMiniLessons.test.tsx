import { renderToStaticMarkup } from 'react-dom/server'
import { expect, it, vi } from 'vitest'
import { MaterialMiniLessons } from './MaterialMiniLessons'

vi.mock('./materialMiniLessons.json', () => {
  const copy = (summary: string) => ({ summary, example: summary + ': example', takeaway: summary + ': takeaway' })
  return { default: ['alpha', 'beta'].map(conceptKey => ({ conceptKey, en: copy('en:' + conceptKey), ru: copy('ru:' + conceptKey) })) }
})
const concept = (key: string) => ({ id: 'id:' + key, key, name: key, description: '' })
const reader = (locale: string, keys: string[]) => renderToStaticMarkup(<MaterialMiniLessons locale={locale} concepts={keys.map(concept)} />)

it('renders each matching topic once in article order, without persisting or grading', () => {
  const html = reader('ru', ['beta', 'unknown', 'alpha', 'beta'])
  expect(html.match(/<details /g)).toHaveLength(2)
  expect(html.indexOf('ru:beta')).toBeLessThan(html.indexOf('ru:alpha'))
  expect(html).toContain('Разбор примера')
  expect(html).not.toMatch(/unknown|en:alpha|href=|data-reading-block|<form|<button/)
})
it('omits empty, unsupported and unrelated mini-lessons instead of substituting one', () => {
  expect(reader('en', [])).toBe('')
  expect(reader('en', ['id:alpha', 'alpha-neighbour'])).toBe('')
  expect(reader('fr', ['alpha'])).toBe('')
})
