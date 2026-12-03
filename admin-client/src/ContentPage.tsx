import { useResource } from './resource'
import { useEffect, useRef, useState, type FormEvent } from 'react'
import { ApiError } from '../../client/src/api'
import { Link, useBlocker, useNavigate, useParams } from 'react-router-dom'
import { ArrowDown, ArrowLeft, ArrowUp, Check, Plus, Trash2 } from 'lucide-react'
import { MaterialBlocks, AnswerControl } from '../../client/src/learning/Content'
import type { Item } from '../../client/src/learning/contracts'
import { evaluate } from '../../client/src/offline/policy'
import { admin } from './api'
import { Button, Empty, ErrorNotice, Field, Loading, PageHeading, TabList, UsagePanel } from './common'
import { BlocksEditor, ExerciseEditor } from './Editors'
import { newScenario, type Answer, type Concept, type Definition, type Draft, type DraftSummary, type Pack, type Reference, type Scenario, type Usage, type Validation } from './contracts'
import { dateTime, useAdminText } from './i18n'

export function ContentPage() {
  const t = useAdminText(), navigate = useNavigate()
  const resource = useResource(async () => { const [topics, drafts, packs] = await Promise.all([admin.topics(), admin.drafts(), admin.packs()]); return { topics, drafts, packs } })
  const [tab, setTab] = useState<'drafts' | 'published'>('drafts'), [search, setSearch] = useState(''), [topic, setTopic] = useState(''), [locale, setLocale] = useState('')
  const [error, setError] = useState(''), [busy, setBusy] = useState(false)
  const [confirm, setConfirm] = useState<{ kind: 'withdraw'; pack: Pack } | { kind: 'delete'; draft: DraftSummary } | null>(null)
  const [usage, setUsage] = useState<Usage | null>(null)
  async function act(action: () => Promise<unknown>, refresh = true) { setBusy(true); setError(''); try { await action(); if (refresh) { setConfirm(null); setUsage(null); resource.reload() } } catch (e) { setError(e instanceof Error ? e.message : 'Could not load this page.') } finally { setBusy(false) } }
  const data = resource.data
  const drafts = data?.drafts.filter(x => !x.publishedPackId && (!topic || x.conceptKey === topic) && (!locale || x.locale === locale) && `${x.title} ${x.key}`.toLowerCase().includes(search.toLowerCase())) ?? []
  const packs = data?.packs.filter(x => (!topic || data.topics.find(y => y.id === x.conceptId)?.key === topic) && (!locale || x.locale === locale) && `${x.title} ${x.key}`.toLowerCase().includes(search.toLowerCase())) ?? []
  return <><PageHeading title={t('Materials and exercises')} action={<Link className="admin-primary-link" to="/content/new"><Plus size={17} />{t('Create material')}</Link>}>{t('Prepare lessons, practice, and feedback in one place.')}</PageHeading>
    <ErrorNotice message={error || resource.error} retry={resource.reload} />
    <div className="admin-toolbar"><Field label={t('Search content')}><input type="search" value={search} onChange={e => setSearch(e.target.value)} /></Field><Field label={t('Topic')}><select value={topic} onChange={e => setTopic(e.target.value)}><option value="">{t('All topics')}</option>{data?.topics.map(x => <option key={x.id} value={x.key}>{x.name}</option>)}</select></Field><Field label={t('Language')}><select value={locale} onChange={e => setLocale(e.target.value)}><option value="">{t('All languages')}</option>{Array.from(new Set([...(data?.drafts.map(x => x.locale) ?? []), ...(data?.packs.map(x => x.locale) ?? [])])).sort().map(x => <option key={x}>{x}</option>)}</select></Field></div>
    <TabList label={t('Materials and exercises')}>{(['drafts', 'published'] as const).map(x => <button role="tab" tabIndex={tab === x ? 0 : -1} aria-selected={tab === x} key={x} onClick={() => { setTab(x); setConfirm(null); setUsage(null) }}>{t(x === 'drafts' ? 'Drafts' : 'Published revisions')} <span>{x === 'drafts' ? data?.drafts.filter(d => !d.publishedPackId).length ?? 0 : data?.packs.length ?? 0}</span></button>)}</TabList>
    {resource.loading && !data ? <Loading /> : <div className="admin-table-wrap" tabIndex={0}><table><caption className="sr-only">{t(tab === 'drafts' ? 'Drafts' : 'Published revisions')}</caption><thead><tr><th>{t('Material title')}</th><th>{t('Topic')}</th><th>{t('Language')}</th><th>{t('Revision')}</th><th>{t('Updated')}</th><th>{t('Actions')}</th></tr></thead><tbody>
      {tab === 'drafts' ? drafts.map(d => <tr key={d.id}><td><Link to={`/content/${d.id}`}>{d.title || d.key}</Link><small>{d.key}</small></td><td>{data?.topics.find(x => x.key === d.conceptKey)?.name ?? d.conceptKey}</td><td>{d.locale}</td><td>{d.revision} <span className="admin-badge">{t('Draft')}</span></td><td>{dateTime(d.updatedAt)}</td><td><div className="admin-actions"><Link to={`/content/${d.id}`}>{t('Edit draft')}</Link><Button variant="ghost" disabled={busy} onClick={() => { setConfirm({ kind: 'delete', draft: d }); setUsage(null) }}>{t('Delete draft')}</Button></div></td></tr>)
        : packs.map(p => <tr key={p.id}><td><strong>{p.title}</strong><small>{p.key}</small></td><td>{data?.topics.find(x => x.id === p.conceptId)?.name}</td><td>{p.locale}</td><td>{p.revision} <span className={`admin-badge ${p.withdrawn ? 'admin-badge-muted' : p.state === 'Published' ? 'admin-badge-success' : ''}`}>{t(p.withdrawn ? 'Withdrawn' : p.state)}</span></td><td>{dateTime(p.publishedAt ?? p.createdAt)}</td><td><div className="admin-actions"><Button variant="secondary" disabled={busy} onClick={() => void act(async () => { const d = await admin.revise(p.id); navigate(`/content/${d.id}`) })}>{t('Create revision')}</Button><Button variant="ghost" disabled={busy} onClick={() => void act(async () => { setConfirm(null); setUsage(await admin.packUsage(p.id)) }, false)}>{t('Check usage')}</Button>{p.state === 'Published' && !p.withdrawn && <Button variant="ghost" disabled={busy} onClick={() => void act(async () => { const info = await admin.packUsage(p.id); setUsage(info); setConfirm({ kind: 'withdraw', pack: p }) }, false)}>{t('Withdraw')}</Button>}</div></td></tr>)}
    </tbody></table>{(tab === 'drafts' ? drafts.length : packs.length) === 0 && <Empty>{t('No content matches these filters.')}</Empty>}</div>}
    {usage && <UsagePanel usage={usage} />}
    {confirm && <section className="admin-confirm" aria-label={t(confirm.kind === 'delete' ? 'Delete unused draft?' : 'Withdraw this revision?')}><h2>{t(confirm.kind === 'delete' ? 'Delete unused draft?' : 'Withdraw this revision?')}</h2><p>{confirm.kind === 'delete' ? confirm.draft.title : confirm.pack.title}</p><p>{t(confirm.kind === 'delete' ? 'This unused draft will be permanently deleted.' : 'New sessions and downloads will exclude this content. Existing sessions and earlier downloads remain usable.')}</p><div className="admin-actions"><Button disabled={busy} onClick={() => void act(() => confirm.kind === 'delete' ? admin.deleteDraft(confirm.draft) : admin.withdraw(confirm.pack))}>{t(confirm.kind === 'delete' ? 'Delete draft' : 'Withdraw')}</Button><Button variant="secondary" disabled={busy} onClick={() => setConfirm(null)}>{t('Cancel')}</Button></div></section>}
  </>
}

export function NewMaterialPage() {
  const t = useAdminText(), navigate = useNavigate(), topics = useResource(admin.topics)
  const [busy, setBusy] = useState(false), [error, setError] = useState('')
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); const fields = new FormData(event.currentTarget)
    const topic = topics.data?.find(x => x.key === fields.get('topic')); if (!topic) return
    setBusy(true); setError('')
    const title = String(fields.get('title'))
    const definition: Definition = { key: String(fields.get('key')), revision: 1, title, locale: String(fields.get('locale')), conceptKey: topic.key, conceptName: topic.name,
      description: topic.description, difficulty: topic.difficulty, lesson: [{ kind: 'heading', text: title }, { kind: 'paragraph', text: '' }], references: [], scenarios: [] }
    try { const draft = await admin.createDraft(definition); navigate(`/content/${draft.id}`, { replace: true }) } catch (e) { setError(e instanceof Error ? e.message : 'Could not load this page.'); setBusy(false) }
  }
  return <><PageHeading title={t('Create material')} action={<Link to="/content"><ArrowLeft size={16} />{t('Cancel')}</Link>} />
    <ErrorNotice message={error || topics.error} retry={topics.reload} />{topics.loading ? <Loading /> : !topics.data?.length ? <Empty>{t('Create a topic before adding a material.')} <Link to="/topics">{t('Create topic')}</Link></Empty> :
      <form className="admin-form admin-form-narrow" onSubmit={event => void submit(event)}><Field label={t('Material title')}><input name="title" required maxLength={240} autoFocus disabled={busy} /></Field><Field label={t('Stable content key')}><input name="key" required pattern="[a-z0-9][a-z0-9-]{1,100}" maxLength={101} placeholder="async-await-basics" disabled={busy} /></Field><Field label={t('Topic')}><select name="topic" required disabled={busy}>{topics.data.map(x => <option key={x.id} value={x.key}>{x.name}{!x.isActive ? ` · ${t('Archived')}` : ''}</option>)}</select></Field><Field label={t('Language')}><input name="locale" defaultValue="en" required pattern="[a-z]{2}(-[A-Za-z0-9]{2,8})*" maxLength={32} disabled={busy} /></Field><Button type="submit" disabled={busy}>{t(busy ? 'Saving…' : 'Create draft')}</Button></form>}
  </>
}

export function DraftPage() {
  const { id = '' } = useParams(), resource = useResource(() => admin.draft(id), id)
  return resource.data ? <DraftEditor key={id} initial={resource.data} /> : <><ErrorNotice message={resource.error} retry={resource.reload} />{resource.loading && <Loading />}</>
}
function DraftEditor({ initial }: { initial: Draft }) {
  const t = useAdminText(), [draft, setDraft] = useState(initial), [definition, setDefinition] = useState(initial.definition)
  const [tab, setTab] = useState<'lesson' | 'exercises' | 'sources' | 'preview'>('lesson'), [exerciseIndex, setExerciseIndex] = useState(0)
  const [dirty, setDirty] = useState(false), dirtyRef = useRef(false), [busy, setBusy] = useState(false), [error, setError] = useState(''), [notice, setNotice] = useState('')
  const [validation, setValidation] = useState<Validation | null>(null), [notes, setNotes] = useState('')
  const [conflict, setConflict] = useState(false)
  const topics = useResource(admin.topics), blocker = useBlocker(() => dirtyRef.current)
  const published = !!draft.publishedPackId
  useEffect(() => { const leave = (e: BeforeUnloadEvent) => { if (dirtyRef.current) { e.preventDefault(); e.returnValue = '' } }; window.addEventListener('beforeunload', leave); return () => window.removeEventListener('beforeunload', leave) }, [])
  const change = (value: Definition) => { setDefinition(value); dirtyRef.current = true; setDirty(true); setValidation(null); setNotice('') }
  const patch = (value: Partial<Definition>) => change({ ...definition, ...value })
  async function perform(action: () => Promise<void>) { setBusy(true); setError(''); setNotice(''); try { await action() } catch (e) { setError(e instanceof Error ? e.message : 'Could not load this page.'); if (e instanceof ApiError && e.status === 412) setConflict(true) } finally { setBusy(false) } }
  async function save() { const next = dirtyRef.current ? await admin.saveDraft(draft, definition) : draft; setDraft(next); dirtyRef.current = false; setDirty(false); setNotice('Changes saved.'); return next }
  const scenario = definition.scenarios[exerciseIndex]
  const references = (value: Reference[]) => {
    const renamed = value.length === definition.references.length ? definition.references.map((x, i) => [x.key, value[i].key] as const).filter(([a, b]) => a !== b) : []
    change({ ...definition, references: value, scenarios: renamed.length === 1 ? definition.scenarios.map(s => ({ ...s, rubric: { ...s.rubric, criteria: s.rubric.criteria.map(c => ({ ...c, referenceKeys: c.referenceKeys.map(key => key === renamed[0][0] ? renamed[0][1] : key) })) } })) : definition.scenarios })
  }
  return <><PageHeading title={definition.title || definition.key} action={<Link to="/content"><ArrowLeft size={16} />{t('Materials & exercises')}</Link>}><span>{t('Revision')} {definition.revision} · {definition.locale} · {t(dirty ? 'Unsaved changes' : published ? 'Published' : 'Saved')}</span></PageHeading>
    <ErrorNotice message={error} />{notice && <p className="admin-notice" role="status"><Check size={17} />{t(notice)}</p>}
    {conflict && <section className="admin-confirm"><h2>{t('This draft changed elsewhere.')}</h2><p>{t('Your unsaved edits are still here. Reloading replaces them with the saved version.')}</p><Button variant="secondary" disabled={busy} onClick={() => void perform(async () => { const fresh = await admin.draft(draft.id); setDraft(fresh); setDefinition(fresh.definition); setValidation(null); dirtyRef.current = false; setDirty(false); setConflict(false) })}>{t('Discard edits and reload')}</Button></section>}
    {blocker.state === 'blocked' && <section className="admin-confirm"><h2>{t('Unsaved changes')}</h2><p>{t('Save your draft before leaving, or discard these edits.')}</p><div className="admin-actions"><Button onClick={() => blocker.reset()}>{t('Keep editing')}</Button><Button variant="secondary" onClick={() => { dirtyRef.current = false; blocker.proceed() }}>{t('Discard and leave')}</Button></div></section>}
    {published && <p className="admin-notice">{t('This revision is published. Create a new revision to change it.')}</p>}
    <TabList label={t('Edit draft')}>{(['lesson', 'exercises', 'sources', 'preview'] as const).map(x => <button role="tab" tabIndex={tab === x ? 0 : -1} aria-selected={tab === x} key={x} onClick={() => setTab(x)}>{t({ lesson: 'Lesson', exercises: 'Exercises', sources: 'Sources', preview: 'Preview & publish' }[x])}{x === 'exercises' && ` (${definition.scenarios.length})`}</button>)}</TabList>
    <fieldset className="admin-editor-body" disabled={busy || published && tab !== 'preview'}>
    {tab === 'lesson' && <><div className="admin-grid-two"><Field label={t('Material title')}><input value={definition.title} maxLength={240} onChange={e => patch({ title: e.target.value })} /></Field><Field label={t('Topic')}><select value={definition.conceptKey} onChange={e => { const c = topics.data?.find(x => x.key === e.target.value); if (c) patch({ conceptKey: c.key, conceptName: c.name }) }}>{topics.data?.map(x => <option key={x.id} value={x.key}>{x.name}</option>)}</select></Field><Field label={t('Language')}><input value={definition.locale} maxLength={32} onChange={e => patch({ locale: e.target.value })} /></Field><Field label={t('Difficulty')}><select value={definition.difficulty ?? 'Intermediate'} onChange={e => patch({ difficulty: e.target.value as Concept['difficulty'] })}>{['Beginner', 'Intermediate', 'Advanced'].map(x => <option key={x} value={x}>{t(x)}</option>)}</select></Field></div><Field label={t('Description')}><textarea rows={3} value={definition.description} onChange={e => patch({ description: e.target.value })} /></Field><h2>{t('Lesson')}</h2><BlocksEditor blocks={definition.lesson} onChange={lesson => patch({ lesson })} /></>}
    {tab === 'exercises' && <div className="admin-exercise-layout"><aside className="admin-exercise-list" aria-label={t('Exercises')}>{definition.scenarios.map((s, i) => <button className={exerciseIndex === i ? 'is-selected' : ''} key={i} onClick={() => setExerciseIndex(i)}><span>{i + 1}. {s.title || s.key}</span><small>{t(s.type)}</small></button>)}<Button type="button" variant="secondary" disabled={definition.scenarios.length >= 20} onClick={() => { let n = definition.scenarios.length + 1; while (definition.scenarios.some(s => s.key === `exercise-${n}`)) n++; patch({ scenarios: [...definition.scenarios, newScenario(n)] }); setExerciseIndex(definition.scenarios.length) }}><Plus size={16} />{t('Add exercise')}</Button></aside>
      <div>{scenario && <><div className="admin-actions admin-exercise-actions"><Button variant="ghost" aria-label={t('Move up')} disabled={exerciseIndex === 0} onClick={() => { const next = [...definition.scenarios]; [next[exerciseIndex], next[exerciseIndex - 1]] = [next[exerciseIndex - 1], next[exerciseIndex]]; patch({ scenarios: next }); setExerciseIndex(exerciseIndex - 1) }}><ArrowUp size={16} /></Button><Button variant="ghost" aria-label={t('Move down')} disabled={exerciseIndex === definition.scenarios.length - 1} onClick={() => { const next = [...definition.scenarios]; [next[exerciseIndex], next[exerciseIndex + 1]] = [next[exerciseIndex + 1], next[exerciseIndex]]; patch({ scenarios: next }); setExerciseIndex(exerciseIndex + 1) }}><ArrowDown size={16} /></Button><Button variant="ghost" onClick={() => { patch({ scenarios: definition.scenarios.filter((_, i) => i !== exerciseIndex) }); setExerciseIndex(Math.max(0, exerciseIndex - 1)) }}><Trash2 size={16} />{t('Remove exercise')}</Button></div><ExerciseEditor key={`${exerciseIndex}:${scenario.type}`} index={exerciseIndex} scenario={scenario} onChange={value => patch({ scenarios: definition.scenarios.map((s, i) => i === exerciseIndex ? value : s) })} /></>}</div></div>}
    {tab === 'sources' && <SourcesEditor references={definition.references} onChange={references} />}
    {tab === 'preview' && <><h2>{t('Learner preview')}</h2><div className="admin-preview"><MaterialBlocks blocks={definition.lesson} headingLevel={2} /></div><div className="admin-preview-exercises">{definition.scenarios.map((s, i) => <ScenarioPreview key={i} scenario={s} />)}</div>
      {!published && <section className="admin-publication"><h2>{t('Preview & publish')}</h2><p>{t('Review the lesson, exercises, answers, and sources before publishing.')}</p><Button disabled={busy} onClick={() => void perform(async () => { const saved = await save(); setValidation(await admin.validate(saved.id)) })}>{t('Validate saved draft')}</Button>
        {validation && <div className={`admin-notice ${validation.valid ? '' : 'admin-error'}`} role="status"><h3>{t(validation.valid ? 'Validation passed' : 'Validation needs attention')}</h3>{validation.errors.map(e => <p key={e}>{t(e)}</p>)}</div>}
        <Field label={t('Review notes')}><textarea value={notes} maxLength={3800} rows={3} onChange={e => setNotes(e.target.value)} /></Field><Button disabled={busy || dirty || !validation?.valid || !notes.trim()} onClick={() => void perform(async () => { if (!validation) return; const next = await admin.publish(draft, validation.digest, notes); setDraft(next); dirtyRef.current = false; setDirty(false); setNotice('Content published.') })}>{t('Publish revision')}</Button>
      </section>}</>}
    </fieldset>
    {!published && <footer className="admin-savebar"><span>{t(dirty ? 'Unsaved changes' : 'Saved')}</span><div className="admin-actions"><Button disabled={busy || !dirty} onClick={() => void perform(async () => { await save() })}>{t(busy ? 'Saving…' : 'Save draft')}</Button><Button variant="secondary" disabled={busy} onClick={() => setTab('preview')}>{t('Preview & publish')}</Button></div></footer>}
  </>
}

function SourcesEditor({ references, onChange }: { references: Reference[]; onChange: (value: Reference[]) => void }) {
  const t = useAdminText()
  const patch = (index: number, value: Partial<Reference>) => onChange(references.map((x, i) => i === index ? { ...x, ...value } : x))
  return <><h2>{t('Sources')}</h2>{references.map((r, i) => <fieldset key={i} className="admin-edit-group"><legend>{t('Source title')} {i + 1}</legend><div className="admin-grid-two">
    <Field label={t('Source key')}><input value={r.key} onChange={e => patch(i, { key: e.target.value })} /></Field><Field label={t('Source title')}><input value={r.title} maxLength={240} onChange={e => patch(i, { title: e.target.value })} /></Field>
    <Field label={t('HTTPS URL')}><input type="url" value={r.url} onChange={e => patch(i, { url: e.target.value })} /></Field><Field label={t('Section')}><input value={r.section} onChange={e => patch(i, { section: e.target.value })} /></Field>
    <Field label={t('Source version')}><input value={r.sourceVersion} onChange={e => patch(i, { sourceVersion: e.target.value })} /></Field><Field label={t('Checked on')}><input type="date" value={r.checkedOn} max={new Date().toISOString().slice(0, 10)} onChange={e => patch(i, { checkedOn: e.target.value })} /></Field></div>
    <Field label={t('Source summary')}><textarea rows={3} value={r.summary} onChange={e => patch(i, { summary: e.target.value })} /></Field><Button type="button" variant="ghost" onClick={() => onChange(references.filter((_, n) => n !== i))}><Trash2 size={16} />{t('Remove source')}</Button>
  </fieldset>)}<Button type="button" variant="secondary" onClick={() => { let n = references.length + 1; let key = n === 1 ? 'source' : `source-${n}`; while (references.some(r => r.key === key)) key = `source-${++n}`; onChange([...references, { key, title: '', url: '', section: '', sourceVersion: '', checkedOn: new Date().toISOString().slice(0, 10), summary: '' }]) }}><Plus size={16} />{t('Add source')}</Button></>
}
function ScenarioPreview({ scenario: s }: { scenario: Scenario }) {
  const t = useAdminText(), [answer, setAnswer] = useState<Answer>({ selected: s.type === 'Ordering' ? s.interaction.choices.map(x => x.id) : [] }), [result, setResult] = useState(''), [revealed, setRevealed] = useState(false)
  const item: Item = { id: 'preview', exerciseVersionId: 'preview', conceptId: 'preview', position: 0, type: s.type, locale: 'en', prompt: s.prompt, interaction: s.interaction, draft: { answer: null, note: '' }, outcome: null, hintUsed: false, referenceUsed: false, revealed, hintCount: s.hints.length, materialVersionId: null, feedback: [] }
  return <section className="admin-preview"><h3>{s.title || s.key} <span className="admin-badge">{t(s.type)}</span></h3><MaterialBlocks blocks={s.prompt} /><AnswerControl item={item} answer={answer} onChange={setAnswer} disabled={false} />
    {s.type === 'Flashcard' ? <Button variant="secondary" onClick={() => setRevealed(!revealed)}>{t('Reference answer')}</Button> : <Button variant="secondary" onClick={() => { try { setResult(evaluate({ id: '', exerciseId: '', revision: 1, familyId: '', primaryConceptId: '', materialVersionId: null, type: s.type, locale: 'en', schemaVersion: 1, estimatedSeconds: s.estimatedSeconds, promptJson: JSON.stringify(s.prompt), interactionJson: JSON.stringify(s.interaction), hintsJson: JSON.stringify(s.hints), evaluationJson: JSON.stringify(s.evaluation), evaluatorVersion: 'binary-v1' }, answer) ? 'Correct' : 'Incorrect') } catch (e) { setResult(e instanceof Error ? e.message : 'Validation needs attention') } }}>{t('Check answer')}</Button>}
    {result && <p role="status">{t(result)}</p>}{(revealed || result) && <div><p>{s.evaluation.referenceAnswer}</p><p>{s.evaluation.explanation}</p></div>}
  </section>
}
