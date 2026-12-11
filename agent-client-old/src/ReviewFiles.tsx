import { useRef, useState } from 'react'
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

export function ReviewFiles({ preview, t, busy = false, change, qualify = s => s, failure }: {
  preview: Preview; t: (key: Message) => string; busy?: boolean;
  change?: (review: ReviewOptions) => void; qualify?: (method: string) => string; failure?: (e: unknown) => void;
}) {
  const dialog = useRef<HTMLDialogElement>(null)
  const [inspection, setInspection] = useState<{ id: string; path: string; line: number; text: string } | null>(null)
  const [loading, setLoading] = useState(false)
  const entries = preview.entries
  if (!entries || !preview.review) return null
  const review = preview.review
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
    const approvedOccurrences = (review.approvedOccurrences ?? []).filter(x => x !== id)
    if (allow) approvedOccurrences.push(id)
    dialog.current?.close(); setInspection(null)
    change?.({ ...review, approvedOccurrences })
  }
  return <div className="review-files">
    <p className="coverage-note" role="status">{t(preview.complete ? 'All staged content is included.' : 'Partial coverage: some content is excluded or masked.')}</p>
    <ul className="review-file-list">{entries.map(file => <li key={file.path}>
      <div className="review-file-row"><label>
        {change && <input type="checkbox" checked={file.included} disabled={busy || loading || !!file.reason && !adjustable.has(file.reason)} onChange={e => {
          const selectedFiles = entries.filter(f => (f.included || !!f.reason && !adjustable.has(f.reason)) && f.path !== file.path).map(f => f.path)
          if (e.target.checked) selectedFiles.push(file.path)
          change({ stageRevision: review.stageRevision, selectedFiles, approvedOccurrences: [] })
        }} />}
        <code>{file.path}</code>
      </label><span>{t(file.included ? 'Included' : 'Excluded')}</span></div>
      {file.reason && <p>{t(reasons[file.reason] ?? 'Unsupported content')}</p>}
      {!!file.occurrences.length && <details><summary>{t('Sensitive values')} · {file.occurrences.length}</summary>
        <ul>{file.occurrences.map(o => <li key={o.id}><span>{t('Diff line')} {o.line} · {t(o.approved ? 'Allowed for this preview' : 'Masked')}</span>
          {change && (o.approved ? <button disabled={busy || loading} onClick={() => approve(o.id, false)}>{t('Mask again')}</button>
            : <button disabled={busy || loading} onClick={() => void inspect(o.id, file.path, o.line)}>{t('Inspect locally')}</button>)}
        </li>)}</ul>
      </details>}
    </li>)}</ul>
    <details className="payload-digest"><summary>{t('Payload fingerprint')}</summary><code>{preview.payloadDigest}</code></details>
    <dialog ref={dialog} aria-label={t('Inspect sensitive value')} className="secret-inspection" onClose={() => setInspection(null)}>
      <h2>{t('Inspect sensitive value')}</h2>
      <p><code>{inspection?.path}</code> · {t('Diff line')} {inspection?.line}</p>
      <p>{t('Shown locally only. Allowing this occurrence includes its value in the next preview for transmission to the selected model. Other occurrences stay masked.')}</p>
      {inspection && <CodeEditor value={inspection.text} onChange={() => {}} disabled label={t('Local inspection')} />}
      <div className="actions"><button onClick={() => dialog.current?.close()}>{t('Cancel')}</button><button disabled={!inspection || busy} onClick={() => inspection && approve(inspection.id, true)}>{t('Allow this occurrence')}</button></div>
    </dialog>
  </div>
}
