import { useEffect, useRef } from 'react'
import { EditorState } from '@codemirror/state'
import { EditorView, keymap, lineNumbers, drawSelection, highlightActiveLine } from '@codemirror/view'
import { defaultKeymap, history, historyKeymap, indentWithTab } from '@codemirror/commands'
import { HighlightStyle, syntaxHighlighting, StreamLanguage, bracketMatching } from '@codemirror/language'
import { tags } from '@lezer/highlight'
import { csharp } from '@codemirror/legacy-modes/mode/clike'

export function CodeEditor({ value, onChange, disabled, label }: { value: string; onChange: (value: string) => void; disabled: boolean; label: string }) {
  const host = useRef<HTMLDivElement>(null)
  const view = useRef<EditorView | null>(null)
  const change = useRef(onChange)
  useEffect(() => { change.current = onChange }, [onChange])
  useEffect(() => {
    const editor = new EditorView({ parent: host.current!, state: EditorState.create({ doc: value, extensions: [
      lineNumbers(), drawSelection(), highlightActiveLine(), history(), bracketMatching(), StreamLanguage.define(csharp), syntaxHighlighting(HighlightStyle.define([
        { tag: tags.keyword, color: 'var(--code-keyword)' }, { tag: tags.typeName, color: 'var(--code-type)' },
        { tag: tags.comment, color: 'var(--code-comment)' }, { tag: tags.string, color: 'var(--code-string)' },
        { tag: tags.number, color: 'var(--code-number)' },
      ])),
      keymap.of([...defaultKeymap, ...historyKeymap, indentWithTab]), EditorView.lineWrapping,
      EditorView.contentAttributes.of({ 'aria-label': label, 'aria-multiline': 'true' }),
      EditorState.readOnly.of(disabled), EditorView.editable.of(!disabled),
      EditorView.updateListener.of(update => { if (update.docChanged) change.current(update.state.doc.toString()) }),
    ] }) })
    view.current = editor
    return () => { editor.destroy(); view.current = null }
    // Document changes are synchronized separately so typing keeps selection and undo history.
  }, [disabled, label])
  useEffect(() => { const editor = view.current; if (editor && editor.state.doc.toString() !== value) editor.dispatch({ changes: { from: 0, to: editor.state.doc.length, insert: value } }) }, [value])
  return <div className="scenario-editor" ref={host} />
}
