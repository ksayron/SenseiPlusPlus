import { expect, it } from 'vitest'
import ts from 'typescript'
import en from './en.json'
import ru from './ru.json'

// Match known rejected wording, not individual words such as "path" or "growth"
// that may be necessary technical terminology. Semantic review remains required.
const rejected = [
  /\b(?:a little practice|clearer understanding|make the next idea stick|put understanding into practice)\b/i,
  /\b(?:your learning (?:path|journey)|worth understanding deeply|from your code to your next lesson)\b/i,
  /\b(?:keep what you learn|build on what you know)\b/i,
  /(?:немного практики|больше понимания|(?:твой|ваш) путь развития|с новым пониманием|начало пути)/iu,
]

it('keeps known rejected slogans out of displayed interface copy', () => {
  const english: Record<string, string> = en
  const russian: Record<string, string> = ru
  const modules = import.meta.glob(['../**/*.tsx', '../learning/uiMessages.ts', '../learning/messages.ts'], { query: '?raw', import: 'default', eager: true })
  const violations = new Set<string>()
  for (const [file, raw] of Object.entries(modules)) {
    // The standalone component gallery is not the product interface.
    if (file.includes('/demo/')) continue
    const source = ts.createSourceFile(file, raw as string, ts.ScriptTarget.Latest, true, ts.ScriptKind.TSX)
    function inspect(node: ts.Node) {
      if (ts.isStringLiteral(node) || ts.isNoSubstitutionTemplateLiteral(node) || ts.isJsxText(node)) {
        const text = node.text.trim()
        // Resolve legacy message keys before checking what users actually see.
        const displayed = Object.hasOwn(russian, text)
          ? [english[text] ?? text, russian[text]]
          : [text]
        for (const message of displayed) {
          if (rejected.some(pattern => pattern.test(message))) {
            const line = source.getLineAndCharacterOfPosition(node.getStart(source)).line + 1
            violations.add(`${file}:${line}: ${message}`)
          }
        }
      }
      ts.forEachChild(node, inspect)
    }
    inspect(source)
  }
  expect([...violations], 'Rewrite rejected copy using docs/ui/interface-copy.md; do not remove this guard.').toEqual([])
})
