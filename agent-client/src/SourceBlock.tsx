// shadcn/ui base-nova Code Block (MIT), adapted for the agent's scoped CSS and diff offsets.
import { Button } from '@base-ui/react/button'
import { Check, Copy, WrapText } from 'lucide-react'
import { useState } from 'react'
import type en from './i18n/en.json'

type T = (key: keyof typeof en) => string
type Props = { copied?: (text: string) => void; t: T; lines: string[]; line?: number; reference?: string; path?: string }

// A legacy quiz persists the line text, not its offset. Never guess a file or
// line number for a repeated line, and never read the current working tree.
export function SourceBlock({ t, lines, line, reference, path, copied }: Props) {
  const [wrap, setWrap] = useState(true)
  const [copy, setCopy] = useState<'idle' | 'done' | 'failed'>('idle')
  const index = line != null ? line - 1 : reference ? lines.indexOf(reference) : -1
  const anchored = Number.isInteger(index) && index >= 0 && index < lines.length && !!lines[index].trim()
    && (line != null || index === lines.lastIndexOf(reference!))
  if (!anchored && !reference) return null
  let start = index, end = index + 1
  const boundary = /^(?:diff --git |@@ |--- |\+\+\+ )/
  if (anchored) {
    while (start > 0 && start > index - 3 && !boundary.test(lines[start - 1])) start--
    while (end < lines.length && end <= index + 3 && !boundary.test(lines[end])) end++
  }
  const excerpt = anchored ? lines.slice(start, end) : reference!.split('\n')
  async function copyText() {
    try { await navigator.clipboard.writeText(excerpt.join('\n')); copied?.(excerpt.join('\n')); setCopy('done') }
    catch { setCopy('failed') }
  }
  return <div data-slot="code-block" className="review-source">
    <div data-slot="code-block-header">
      <span data-slot="code-block-title">{path || t('Saved code reference')}{anchored && <> · {t('Preview line')} {index + 1}</>}</span>
      <Button aria-label={t('Wrap lines')} aria-pressed={wrap} onClick={() => setWrap(!wrap)}><WrapText size={16} /></Button>
      <Button aria-label={t(copy === 'done' ? 'Code copied' : 'Copy code')} onClick={() => void copyText()}>{copy === 'done' ? <Check size={16} /> : <Copy size={16} />}</Button>
    </div>
    <pre data-slot="code-block-content" data-wrap={wrap} tabIndex={0} aria-label={path || t('Saved code reference')}><code>{excerpt.map((text, i) =>
      <span key={i} data-line={anchored ? start + i + 1 : undefined} data-focus={anchored && start + i === index}>{text}{i + 1 < excerpt.length && '\n'}</span>)}</code></pre>
    {copy === 'failed' && <p role="alert">{t('Could not copy code. Select the text instead.')}</p>}
  </div>
}
