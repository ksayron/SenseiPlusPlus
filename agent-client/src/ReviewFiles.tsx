import { Loading } from './Loading'
import { memo, useMemo, useRef, useState } from 'react'
import { CodeEditor } from '@sensei/quiz-ui/code-editor'
import * as api from './api'
import type { Preview, ReviewOptions } from './api'
import type en from './i18n/en.json'

type Message = keyof typeof en
const reasons: Record<string, Message> = {
  binary: 'Binary file', unsupported_encoding: 'Unsupported encoding', credential_path: 'Credential file',
  git_ignored: 'Excluded by Git ignore rules', not_selected: 'Not selected', file_limit_exceeded: 'File count limit',
  text_limit_exceeded: 'Text size limit', oversized: 'File size limit', git_output_limit: 'Git output limit',
  submodule: 'Submodule', symlink_or_reparse_point: 'Symbolic link or reparse point', unmerged: 'Merge conflict',
  recognized_credential: 'Cannot safely mask this file',
}
const adjustable = new Set(['not_selected', 'file_limit_exceeded', 'text_limit_exceeded'])

// Only navigate to an unambiguous patch header. Never rebuild, trim or
// filter the actual payload: legacy and quoted filenames remain readable.
function patchLines(text: string) {
  const files = new Map<string, number>()
  let headers = false
  text.split('\n').forEach((line, i) => {
    if (line.startsWith('diff --git ')) headers = true
    if (line.startsWith('@@ ')) headers = false
    if (!headers || !(line.startsWith('+++ ') || line.startsWith('--- '))) return
    let name = line.slice(4).replace(/[\t\r]+$/, '')
    if (name.startsWith('"')) {
      try {
        const bytes = name.slice(1, -1).replace(/\\([0-7]{3})/g, (_, n) => String.fromCharCode(parseInt(n, 8)))
        name = new TextDecoder('utf-8', { fatal: true }).decode(Uint8Array.from(bytes, c => c.charCodeAt(0)))
      } catch { return }
    }
    if (/^[ab]\//.test(name)) files.set(name.slice(2), i)
  })
  return files
}

const DiffBody = memo(function DiffBody({ text }: { text: string }) {
  const lines = text.split('\n')
  if (lines.length > 8000) {
    // Keep jumps usable on large patches without one DOM node per line.
    const chunks = text.split(/(?=^diff --git )/m)
    let line = 1
    return chunks.map(chunk => {
      const first = line
      line += chunk.split('\n').length - 1
      return <span key={first} data-start={first}>{chunk}</span>
    })
  }
  return lines.map((line, index) => {
    const kind = /^(diff --git |@@|index |--- |\+\+\+ )/.test(line) ? 'header'
      : line.startsWith('+') ? 'added' : line.startsWith('-') ? 'deleted' : undefined
    return <span key={index} data-line={index + 1} data-kind={kind}>{line}{index + 1 < lines.length && '\n'}</span>
  })
})

export function ReviewFiles({ preview, t, busy = false, change, qualify = s => s, failure }: {
  preview: Preview; t: (key: Message) => string; busy?: boolean;
  change?: (review: ReviewOptions) => void; qualify?: (method: string) => string; failure?: (e: unknown) => void;
}) {
  const dialog = useRef<HTMLDialogElement>(null)
  const [inspection, setInspection] = useState<{ id: string; path: string; line: number; text: string } | null>(null)
  const [loading, setLoading] = useState(false)
  const reader = useRef<HTMLPreElement>(null)
  const [wrap, setWrap] = useState(true)
  const [focusedFile, setFocusedFile] = useState('')
  const lineMap = useMemo(() => patchLines(preview.sourceText), [preview.sourceText])
  const entries = preview.entries ?? preview.files.map(path => ({ path, included: true, occurrences: [], reason: null }))
  const review = preview.review
  function navigate(path: string) {
    const line = lineMap.get(path)
    if (line === undefined || !reader.current) return
    const node = reader.current.querySelector<HTMLElement>('[data-line="' + (line + 1) + '"]')
    const anchor = node ?? Array.from(reader.current.querySelectorAll<HTMLElement>('[data-start]')).reverse().find(el => Number(el.dataset.start) <= line + 1)
    if (anchor) {
      setFocusedFile(path)
      reader.current.scrollTop = Math.max(0, anchor.offsetTop - 48)
      reader.current.scrollLeft = 0
      reader.current.focus({ preventScroll: true })
    }
  }
  async function inspect(id: string, path: string, line: number) {
    setLoading(true)
    try {
      const shown = await api.query<{ sourceText: string }>(qualify('quiz.inspect'), { root: preview.root, review, occurrenceId: id })
      setInspection({ id, path, line, text: shown.sourceText })
      dialog.current?.showModal()
    } catch (e) { failure?.(e) }
    finally { setLoading(false) }
  }
  function approve(id: string, allow: boolean) {
    if (!review) return
    const approvedOccurrences = (review.approvedOccurrences ?? []).filter(x => x !== id)
    if (allow) approvedOccurrences.push(id)
    dialog.current?.close(); setInspection(null)
    change?.({ ...review, approvedOccurrences })
  }
  return <div className="review-files">
    {loading && <Loading label={t('Inspect locally')} />}
    {preview.entries && <p className="coverage-note" role="status">{t(preview.complete ? 'All staged content is included.' : 'Partial coverage: some content is excluded or masked.')}</p>}
    <div className="diff-grid">
    <ul className="review-file-list">{entries.map(file => <li key={file.path}>
      <div className="review-file-row">
        {change && review && <input aria-label={file.path} type="checkbox" checked={file.included} disabled={busy || loading || !!file.reason && !adjustable.has(file.reason)} onChange={e => {
          const selectedFiles = entries.filter(f => (f.included || !!f.reason && !adjustable.has(f.reason)) && f.path !== file.path).map(f => f.path)
          if (e.target.checked) selectedFiles.push(file.path)
          change({ stageRevision: review.stageRevision, selectedFiles, approvedOccurrences: [] })
        }} />}
        {file.included && lineMap.has(file.path)
          ? <button type="button" aria-current={focusedFile === file.path ? 'location' : undefined} onClick={() => navigate(file.path)}><code>{file.path}</code></button>
          : <code>{file.path}</code>}
        {!file.included && <span>{t('Excluded')}</span>}</div>
      {file.reason && <p>{t(reasons[file.reason] ?? 'Unsupported content')}</p>}
      {!!file.occurrences.length && <details><summary>{t('Sensitive values')} · {file.occurrences.length}</summary>
        <ul>{file.occurrences.map(o => <li key={o.id}><span>{t('Diff line')} {o.line} · {t(o.approved ? 'Allowed for this preview' : 'Masked')}</span>
          {change && (o.approved ? <button disabled={busy || loading} onClick={() => approve(o.id, false)}>{t('Mask again')}</button>
            : <button disabled={busy || loading} onClick={() => void inspect(o.id, file.path, o.line)}>{t('Inspect locally')}</button>)}
        </li>)}</ul>
      </details>}
    </li>)}</ul>
    {preview.sourceText && <div className="diff-reader">
      <div className="diff-tools"><label><input type="checkbox" checked={wrap} onChange={e => setWrap(e.target.checked)} />{t('Wrap lines')}</label></div>
      <pre ref={reader} tabIndex={0} aria-label={t(change ? 'Source preview' : 'Original source preview')} className={wrap ? 'wrap' : ''}><DiffBody text={preview.sourceText} /></pre>
    </div>}
    </div>

    <dialog ref={dialog} aria-label={t('Inspect sensitive value')} className="secret-inspection" onClose={() => setInspection(null)}>
      <h2>{t('Inspect sensitive value')}</h2>
      <p><code>{inspection?.path}</code> · {t('Diff line')} {inspection?.line}</p>
      <p>{t('Shown locally only. Allowing this occurrence includes its value in the next preview for transmission to the selected model. Other occurrences stay masked.')}</p>
      {inspection && <CodeEditor value={inspection.text} onChange={() => {}} disabled label={t('Local inspection')} />}
      <div className="actions"><button onClick={() => dialog.current?.close()}>{t('Cancel')}</button><button disabled={!inspection || busy} onClick={() => inspection && approve(inspection.id, true)}>{t('Allow this occurrence')}</button></div>
    </dialog>
  </div>
}
