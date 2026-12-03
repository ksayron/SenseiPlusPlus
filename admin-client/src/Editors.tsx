import { useEffect, useRef, useState } from 'react'
import { ArrowDown, ArrowUp, Plus, Trash2 } from 'lucide-react'
import { Button, Field } from './common'
import { changeFormat, formats, type Answer, type Block, type Choice, type Scenario } from './contracts'
import { useAdminText } from './i18n'

export function Tokens({ values, onChange, lines = false, label }: { values: string[]; onChange: (value: string[]) => void; lines?: boolean; label: string }) {
  const separator = lines ? '\n' : ', '
  const [text, setText] = useState(values.join(separator)); const focused = useRef(false)
  const serialized = values.join(separator)
  useEffect(() => { if (!focused.current) setText(serialized) }, [serialized])
  const props = { value: text, onFocus: () => { focused.current = true }, onBlur: () => { focused.current = false; const clean = text.split(lines ? '\n' : ',').map(x => x.trim()).filter(Boolean); setText(clean.join(separator)); onChange(clean) },
    onChange: (event: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) => { setText(event.target.value); onChange(event.target.value.split(lines ? '\n' : ',').map(x => x.trim()).filter(Boolean)) } }
  return <Field label={label}>{lines ? <textarea {...props} rows={3} /> : <input {...props} />}</Field>
}
export function BlocksEditor({ blocks, onChange }: { blocks: Block[]; onChange: (value: Block[]) => void }) {
  const t = useAdminText()
  const patch = (index: number, value: Partial<Block>) => onChange(blocks.map((block, i) => i === index ? { ...block, ...value } : block))
  const move = (index: number, direction: number) => { const next = [...blocks]; [next[index], next[index + direction]] = [next[index + direction], next[index]]; onChange(next) }
  return <div className="admin-blocks">{blocks.map((block, index) => <fieldset className="admin-edit-group" key={index}><legend>{t('Block type')} {index + 1}</legend>
    <div className="admin-block-toolbar"><select aria-label={`${t('Block type')} ${index + 1}`} value={block.kind} onChange={event => patch(index, { kind: event.target.value })}>{['heading', 'paragraph', 'code', 'list', 'image', 'link'].map(kind => <option key={kind} value={kind}>{t(kind)}</option>)}</select><div className="admin-actions">
      <Button type="button" variant="ghost" disabled={index === 0} aria-label={`${t('Move up')} ${index + 1}`} onClick={() => move(index, -1)}><ArrowUp size={16} /></Button>
      <Button type="button" variant="ghost" disabled={index === blocks.length - 1} aria-label={`${t('Move down')} ${index + 1}`} onClick={() => move(index, 1)}><ArrowDown size={16} /></Button>
      <Button type="button" variant="ghost" aria-label={`${t('Remove block')} ${index + 1}`} onClick={() => onChange(blocks.filter((_, i) => i !== index))}><Trash2 size={16} /></Button></div></div>
    {block.kind === 'list' ? <Tokens label={t('List items, one per line')} values={block.items ?? []} onChange={items => patch(index, { items })} lines /> : block.kind !== 'image' && <Field label={t('Text')}><textarea className={block.kind === 'code' ? 'admin-code-input' : ''} value={block.text} rows={block.kind === 'code' ? 7 : 3} onChange={event => patch(index, { text: event.target.value })} /></Field>}
    {block.kind === 'code' && <Field label={t('Code language')}><input value={block.language ?? ''} onChange={event => patch(index, { language: event.target.value })} /></Field>}
    {(block.kind === 'image' || block.kind === 'link') && <Field label={t('HTTPS URL')}><input type="url" value={block.url ?? ''} onChange={event => patch(index, { url: event.target.value })} /></Field>}
    {block.kind === 'image' && <Field label={t('Alternative text')}><input value={block.alt ?? ''} onChange={event => patch(index, { alt: event.target.value })} /></Field>}
  </fieldset>)}<Button type="button" variant="secondary" onClick={() => onChange([...blocks, { kind: 'paragraph', text: '' }])}><Plus size={16} />{t('Add block')}</Button></div>
}
function ChoicesEditor({ choices, onChange, prefix }: { choices: Choice[]; onChange: (value: Choice[]) => void; prefix: string }) {
  const t = useAdminText()
  return <fieldset className="admin-edit-group"><legend>{prefix}</legend>{choices.map((choice, index) => <div className="admin-choice-row" key={index}>
    <Field label={t('Choice ID')}><input value={choice.id} onChange={event => onChange(choices.map((x, i) => i === index ? { ...x, id: event.target.value } : x))} /></Field>
    <Field label={t('Choice text')}><input value={choice.text} onChange={event => onChange(choices.map((x, i) => i === index ? { ...x, text: event.target.value } : x))} /></Field>
    <Button type="button" variant="ghost" aria-label={`${t('Remove choice')} ${index + 1}`} onClick={() => onChange(choices.filter((_, i) => i !== index))}><Trash2 size={16} /></Button>
  </div>)}<Button type="button" variant="secondary" onClick={() => { let n = choices.length + 1; while (choices.some(x => x.id === `choice-${n}`)) n++; onChange([...choices, { id: `choice-${n}`, text: '' }]) }}><Plus size={16} />{t('Add choice')}</Button></fieldset>
}
function AnswerEditor({ scenario: s, value, onChange }: { scenario: Scenario; value: Answer; onChange: (answer: Answer) => void }) {
  const t = useAdminText()
  if (s.type === 'Ordering') return <Tokens label={t('Correct order, comma-separated choice IDs')} values={value.selected} onChange={selected => onChange({ selected })} />
  if (s.type === 'Matching') return <div className="admin-grid-two">{s.interaction.choices.map(choice => <Field key={choice.id} label={choice.text || choice.id}>
    <select value={value.pairs?.[choice.id] ?? ''} onChange={event => onChange({ selected: [], pairs: { ...value.pairs, [choice.id]: event.target.value } })}><option value="">—</option>{s.interaction.counterparts?.map(c => <option key={c.id} value={c.id}>{c.text || c.id}</option>)}</select>
  </Field>)}</div>
  const multiple = s.type === 'BugSpotting' || s.type === 'MultipleChoice' && s.interaction.multiple
  return <fieldset className="admin-answer-options"><legend>{t('Accepted answers')}</legend>
    {s.type === 'BugSpotting' && <label className="admin-check"><input type="checkbox" checked={!!value.noIssue} onChange={event => onChange({ selected: [], noIssue: event.target.checked })} />{t('No issue is the correct answer')}</label>}
    {s.interaction.choices.map(choice => <label className="admin-check" key={choice.id}><input type={multiple ? 'checkbox' : 'radio'} name={`answer-${s.key}-${s.evaluation.accepted.indexOf(value)}`} disabled={!!value.noIssue} checked={value.selected.includes(choice.id)} onChange={event => onChange({ selected: multiple ? event.target.checked ? [...value.selected, choice.id] : value.selected.filter(x => x !== choice.id) : [choice.id] })} />{choice.text || choice.id}</label>)}
  </fieldset>
}
export function ExerciseEditor({ scenario: s, onChange }: { scenario: Scenario; index: number; onChange: (value: Scenario) => void }) {
  const t = useAdminText()
  const patch = (value: Partial<Scenario>) => onChange({ ...s, ...value })
  const choices = (value: Choice[], counterparts = false) => {
    const old = counterparts ? s.interaction.counterparts ?? [] : s.interaction.choices
    const rename = new Map(old.map((choice, i) => [choice.id, value[i]?.id]))
    const renamed = value.length === old.length && old.filter((x, i) => x.id !== value[i]?.id).length === 1
    const accepted = s.evaluation.accepted.map(answer => ({ ...answer,
      selected: counterparts ? answer.selected : answer.selected.map(id => renamed ? rename.get(id) ?? id : id).filter(id => value.some(x => x.id === id)),
      ...(answer.pairs ? { pairs: Object.fromEntries(Object.entries(answer.pairs).flatMap(([key, pair]) => {
        const nextKey = !counterparts && renamed ? rename.get(key) ?? key : key, nextPair = counterparts && renamed ? rename.get(pair) ?? pair : pair
        return counterparts ? value.some(x => x.id === nextPair) ? [[nextKey, nextPair]] : [] : value.some(x => x.id === nextKey) ? [[nextKey, nextPair]] : []
      })) } : {}),
    }))
    patch({ interaction: { ...s.interaction, [counterparts ? 'counterparts' : 'choices']: value }, evaluation: { ...s.evaluation, accepted } })
  }
  return <div className="admin-exercise-editor">
    <div className="admin-grid-two"><Field label={t('Exercise title')}><input value={s.title} maxLength={240} onChange={e => patch({ title: e.target.value })} /></Field>
      <Field label={t('Format')} hint={t('Changing format keeps choice text and resets accepted answers.')}><select value={s.type} onChange={e => onChange(changeFormat(s, e.target.value as Scenario['type']))}>{formats.map(type => <option key={type} value={type}>{t(type)}</option>)}</select></Field>
      <Field label={t('Exercise key')}><input value={s.key} onChange={e => patch({ key: e.target.value })} /></Field><Field label={t('Family key')}><input value={s.family} onChange={e => patch({ family: e.target.value })} /></Field>
      <Field label={t('Estimated seconds')}><input type="number" min={1} max={7200} value={s.estimatedSeconds} onChange={e => patch({ estimatedSeconds: Number(e.target.value) })} /></Field></div>
    <h3>{t('Prompt')}</h3><BlocksEditor blocks={s.prompt} onChange={prompt => patch({ prompt })} />
    {s.type !== 'Flashcard' ? <><ChoicesEditor prefix={t('Answer choices')} choices={s.interaction.choices} onChange={value => choices(value)} />
      {s.type === 'Matching' && <><ChoicesEditor prefix={t('Counterparts')} choices={s.interaction.counterparts ?? []} onChange={value => choices(value, true)} /><label className="admin-check"><input type="checkbox" checked={s.interaction.oneToOne} onChange={e => patch({ interaction: { ...s.interaction, oneToOne: e.target.checked } })} />{t('One-to-one matching')}</label></>}
      {s.type === 'MultipleChoice' && <label className="admin-check"><input type="checkbox" checked={s.interaction.multiple} onChange={e => patch({ interaction: { ...s.interaction, multiple: e.target.checked } })} />{t('Multiple answers')}</label>}
      <section><h3>{t('Accepted answers')}</h3>{s.evaluation.accepted.map((answer, i) => <div className="admin-accepted" key={i}><AnswerEditor scenario={s} value={answer} onChange={value => patch({ evaluation: { ...s.evaluation, accepted: s.evaluation.accepted.map((x, n) => n === i ? value : x) } })} /><Button type="button" variant="ghost" onClick={() => patch({ evaluation: { ...s.evaluation, accepted: s.evaluation.accepted.filter((_, n) => i !== n) } })}>{t('Remove accepted answer')}</Button></div>)}
        <Button type="button" variant="secondary" onClick={() => patch({ evaluation: { ...s.evaluation, accepted: [...s.evaluation.accepted, { selected: [] }] } })}>{t('Add accepted answer')}</Button></section>
    </> : <p className="admin-note">{t('Flashcards use self-review after revealing the reference answer.')}</p>}
    <Field label={t('Explanation')}><textarea value={s.evaluation.explanation} rows={3} onChange={e => patch({ evaluation: { ...s.evaluation, explanation: e.target.value } })} /></Field>
    <Field label={t('Reference answer')}><textarea value={s.evaluation.referenceAnswer} rows={3} onChange={e => patch({ evaluation: { ...s.evaluation, referenceAnswer: e.target.value } })} /></Field>
    <Tokens lines label={t('Hints, one per line')} values={s.hints} onChange={hints => patch({ hints })} />
    <h3>{t('Grading criteria')}</h3>{s.rubric.criteria.map((criterion, i) => <fieldset key={i} className="admin-edit-group"><legend>{t('Grading criteria')} {i + 1}</legend>
      <Field label={t('Criterion key')}><input value={criterion.key} onChange={e => patch({ rubric: { ...s.rubric, criteria: s.rubric.criteria.map((x, n) => n === i ? { ...x, key: e.target.value } : x) } })} /></Field>
      <Field label={t('Expected reasoning')}><textarea value={criterion.expectation} rows={3} onChange={e => patch({ rubric: { ...s.rubric, criteria: s.rubric.criteria.map((x, n) => n === i ? { ...x, expectation: e.target.value } : x) } })} /></Field>
      <Tokens label={t('Source keys, comma-separated')} values={criterion.referenceKeys} onChange={referenceKeys => patch({ rubric: { ...s.rubric, criteria: s.rubric.criteria.map((x, n) => n === i ? { ...x, referenceKeys } : x) } })} />
      <Button type="button" variant="ghost" onClick={() => patch({ rubric: { ...s.rubric, criteria: s.rubric.criteria.filter((_, n) => n !== i) } })}>{t('Remove criterion')}</Button>
    </fieldset>)}<Button type="button" variant="secondary" onClick={() => patch({ rubric: { ...s.rubric, criteria: [...s.rubric.criteria, { key: `criterion-${s.rubric.criteria.length + 1}`, expectation: '', referenceKeys: [] }] } })}>{t('Add criterion')}</Button>
    <Tokens lines label={t('Accepted alternatives, one per line')} values={s.rubric.acceptedAlternatives} onChange={acceptedAlternatives => patch({ rubric: { ...s.rubric, acceptedAlternatives } })} />
    <Tokens lines label={t('Misconceptions, one per line')} values={s.rubric.misconceptions} onChange={misconceptions => patch({ rubric: { ...s.rubric, misconceptions } })} />
  </div>
}
