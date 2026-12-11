import { afterEach, describe, expect, it, vi } from 'vitest'
import ts from 'typescript'
import ru from './ru.json'
import en from './en.json'
import { date, intlLocale, localeStorageKey, plural, resolveLocale, setLocale, t } from './index'

afterEach(() => { setLocale('en'); vi.unstubAllGlobals() })

describe('interface language', () => {
  it('honors a saved choice and falls back from unsupported browser languages', () => {
    expect(resolveLocale('en', ['ru-RU'])).toBe('en')
    expect(resolveLocale('ru', ['en-US'])).toBe('ru')
    expect(resolveLocale('broken', ['ru-BY'])).toBe('ru')
    expect(resolveLocale(null, ['de-DE', 'ru'])).toBe('en')
    expect(resolveLocale(null, [])).toBe('en')
  })

  it('keeps a language change usable when browser persistence is blocked', () => {
    vi.stubGlobal('localStorage', { setItem() { throw new Error('blocked') } })
    setLocale('ru')
    expect(t('Save changes')).toBe('Сохранить изменения')
    expect(t('Unknown server message')).toBe('Unknown server message')
    expect(t(' Signed in as {v0}', { v0: '$& <Anna>' })).toBe(' Вы вошли как $& <Anna>')
  })

  it('persists the choice, formats dates, and applies Russian plural rules', () => {
    const setItem = vi.fn()
    vi.stubGlobal('localStorage', { setItem })
    setLocale('ru')
    expect(setItem).toHaveBeenCalledWith(localeStorageKey, 'ru')
    expect(intlLocale()).toBe('ru-RU')
    expect(date('2026-11-26T12:00:00Z', { timeZone: 'UTC' })).toBe('26.11.2026')
    for (const [count, expected] of [[1, '1 упражнение'], [2, '2 упражнения'], [5, '5 упражнений'], [11, '11 упражнений'], [21, '21 упражнение'], [22, '22 упражнения']] as const) {
      expect(plural(count, 'упражнение', 'упражнения', 'упражнений', `${count} exercises`)).toBe(expected)
    }
    const savedNotice = t('Saved')
    setLocale('en')
    expect(t(savedNotice)).toBe('Saved')
  })

  it('translates revised English notices stored in state without changing source keys', () => {
    setLocale('en')
    const notice = t(' Could not load knowledge changes. ')
    expect(notice).toBe(' Could not load changes to topic estimates. ')
    expect(t(notice)).toBe(notice)
    setLocale('ru')
    const translated = t(notice)
    expect(translated).toBe(' Не удалось загрузить изменения оценок. ')
    setLocale('en')
    expect(t(translated)).toBe(notice)
    expect(t('Explain {v0} without notes.', { v0: '$& <C#>' })).toBe('Study $& <C#>')
    // A source key takes precedence over an identical displayed alias.
    expect(t('Code checks')).toBe('Code checks')
  })

  it('covers authored translation keys and preserves interpolation placeholders', () => {
    const dictionary: Record<string, string> = ru
    const modules = import.meta.glob(['../**/*.tsx', '../learning/uiMessages.ts', '../learning/messages.ts'], { query: '?raw', import: 'default', eager: true })
    const missing: string[] = []
    for (const [file, raw] of Object.entries(modules)) {
      if (file.includes('/demo/')) continue
      const source = ts.createSourceFile(file, raw as string, ts.ScriptTarget.Latest, true, ts.ScriptKind.TSX)
      function visit(node: ts.Node) {
        if (ts.isJsxAttribute(node) && ['key', 'value', 'defaultValue', 'name', 'type', 'to', 'href'].includes(node.name.getText(source))) {
          expect(node.initializer?.getText(source) ?? '', `${file}: untranslated ${node.name.getText(source)}`).not.toMatch(/\bt\(/)
        }
        if (ts.isCallExpression(node) && node.expression.getText(source) === 't' && node.arguments[0] && ts.isStringLiteral(node.arguments[0])) {
          const key = node.arguments[0].text.trim()
          if (!(key in dictionary) && !['fixture', 'distributed-locks'].includes(key)) missing.push(`${file}: ${key}`)
        }
        if ((file.endsWith('uiMessages.ts') || file.endsWith('messages.ts')) && ts.isPropertyAssignment(node) && ts.isStringLiteral(node.initializer) && !(node.initializer.text.trim() in dictionary)) missing.push(`${file}: ${node.initializer.text}`)
        ts.forEachChild(node, visit)
      }
      visit(source)
    }
    expect(missing).toEqual([])
    for (const [source, translated] of [...Object.entries(dictionary), ...Object.entries(en)]) {
      expect(translated.trim(), source).not.toBe('')
      expect([...translated.matchAll(/\{\w+\}/g)].map(match => match[0]).sort(), source).toEqual([...source.matchAll(/\{\w+\}/g)].map(match => match[0]).sort())
    }
    expect(Object.keys(en).filter(key => !(key in dictionary))).toEqual([])
  })
})
