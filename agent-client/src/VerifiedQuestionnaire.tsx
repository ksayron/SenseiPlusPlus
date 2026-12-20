import { useEffect, useRef, useState } from 'react'
import { QuizProgress, QuizWorkspace, type ReviewObservation } from '@sensei/quiz-ui'
import { query, type Quiz } from './api'
import type en from './i18n/en.json'
import { SourceBlock } from './SourceBlock'

type Prompt = {
  id: string; prompt: string; codeReference: string; answer: string; assistanceUsed: boolean | null
  index: number; answered: boolean[]; observation: ReviewObservation
}
type Props = { activity: (active: boolean) => void; quiz: Quiz; lines: string[]; busy: boolean; update: (next: Quiz) => void; grade: () => void; t: (key: keyof typeof en) => string }
type Action = 'start' | 'pulse' | 'navigate' | 'stop' | 'lock'

function bridge(action: string, segment: string, exceptions: string[]) {
  window.postMessage({ scope: 'sensei-review-v1', action, segment, exceptions }, location.origin)
}

export function VerifiedQuestionnaire({ quiz, lines, busy, t, update, grade, activity }: Props) {
  const policy = quiz.verification!
  useEffect(() => () => activity(false), [activity])
  const [ready, setReady] = useState(false)
  const [saving, setSaving] = useState(false)
  const [failed, setFailed] = useState<'start' | 'save' | null>(null)
  const [away, setAway] = useState(false)
  const [prompt, setPrompt] = useState<Prompt | null>(null)
  const [saved, setSaved] = useState(true)
  const draft = useRef<Prompt | null>(null)
  const segment = useRef('')
  const seq = useRef(0)
  const copied = useRef({ text: '', until: 0 })
  const paste = useRef<string | null>(null)
  const lastSeen = useRef(0)
  const lastReady = useRef(0)
  const pulsing = useRef(false)
  const queue = useRef(Promise.resolve())
  const live = useRef(false)
  const pending = useRef(false)
  const config = useRef(policy.exceptions)
  function edit(change: Partial<Prompt>) {
    if (!draft.current) return
    draft.current = { ...draft.current, ...change }
    setPrompt(draft.current); setSaved(false)
  }
  function observe(change: Partial<ReviewObservation>) {
    if (draft.current) edit({ observation: { ...draft.current.observation, ...change } })
  }
  function copy(text: string) {
    if (!text || !draft.current) return
    copied.current = { text: text.replaceAll('\r\n', '\n'), until: Date.now() + 120000 }
    observe({ copies: draft.current.observation.copies + 1 })
  }
  function end() {
    bridge('stop', segment.current, [])
    paste.current = null
    live.current = false; activity(false)
    copied.current = { text: '', until: 0 }
    draft.current = null
    setPrompt(null); setAway(false)
  }
  function send(action: Action, navigate?: number) {
    if (action === 'pulse') {
      if (pulsing.current) return
      pulsing.current = true
    } else {
      if (pending.current) return
      pending.current = true; setSaving(true)
    }
    queue.current = queue.current.then(async () => {
      const current = draft.current
      if (action !== 'start' && (!current || !live.current)) return
      if (action === 'start') {
        activity(true)
        segment.current = crypto.randomUUID()
        seq.current = 0
        live.current = true
        lastSeen.current = Date.now()
        bridge('start', segment.current, config.current)
      }
      const o = current?.observation
      const result = await query<Prompt | Quiz>('work.verification.exchange', {
        id: quiz.id, action, segment: segment.current, sequence: seq.current++, navigate,
        question: current?.id, answer: current?.answer, assisted: current?.assistanceUsed,
        ai: o?.ai, switched: o?.switch, copies: o?.copies, pastes: o?.pastes, characters: o?.characters,
        gap: !!o?.interrupted || Date.now() - lastSeen.current > 3500
      })
      if (!live.current) return
      setFailed(null)
      if ('questions' in result) {
        end(); update(result)
        if (action === 'lock') grade()
      } else if (action !== 'pulse' || current === draft.current) {
        draft.current = result; setPrompt(result); setSaved(true)
      } else if (draft.current) {
        const received = result.observation
        const local = draft.current.observation
        if (received.ai && !local.ai || received.switch && !local.switch || received.interrupted && !local.interrupted)
          observe({ ai: local.ai || received.ai, switch: local.switch || received.switch, interrupted: local.interrupted || received.interrupted })
      }
    }).catch(() => {
      setFailed(action === 'start' ? 'start' : 'save')
      if (action === 'start') end()
      else observe({ interrupted: true })
    }).finally(() => {
      if (action === 'pulse') pulsing.current = false
      else { pending.current = false; setSaving(false) }
    })
  }

  useEffect(() => {
    const probe = crypto.randomUUID()
    function receive(e: MessageEvent) {
      if (e.source !== window || e.origin !== location.origin || e.data?.scope !== 'sensei-observation-v1') return
      const { segment: id, kind } = e.data
      if (id === probe) { lastReady.current = kind === 'ready' ? Date.now() : 0; setReady(kind === 'ready'); return }
      if (!live.current || id !== segment.current) return
      lastSeen.current = Date.now()
      if (kind === 'ai' && !draft.current?.observation.ai) observe({ ai: true })
      if (kind === 'switch' && !draft.current?.observation.switch) observe({ switch: true })
      if (kind === 'gap' || kind === 'unavailable') observe({ interrupted: true })
    }
    const focus = () => setAway(!document.hasFocus() || document.hidden)
    const unload = () => { bridge('stop', segment.current, []); live.current = false }
    window.addEventListener('message', receive)
    window.addEventListener('focus', focus)
    window.addEventListener('blur', focus)
    document.addEventListener('visibilitychange', focus)
    window.addEventListener('pagehide', unload)
    const tick = () => {
      if (copied.current.until && Date.now() > copied.current.until) copied.current = { text: '', until: 0 }
      if (!live.current) {
        if (Date.now() - lastReady.current > 3500) setReady(false)
        bridge('probe', probe, [])
      }
      else {
        bridge('beat', segment.current, [])
        if (!pending.current && draft.current) send('pulse')
      }
    }
    tick()
    const timer = window.setInterval(tick, 850)
    return () => {
      clearInterval(timer); unload()
      window.removeEventListener('message', receive)
      window.removeEventListener('focus', focus)
      window.removeEventListener('blur', focus)
      window.removeEventListener('pagehide', unload)
      document.removeEventListener('visibilitychange', focus)
    }
  }, [quiz.id])

  const allowed = <p>{t('Allowed apps and sites')} — {policy.exceptions.join(', ') || t('None approved')}</p>
  const error = failed && <p role="alert">{t(failed === 'start' ? 'Could not start monitoring. Close other attempts and check project access and the staged changes.' : 'Could not confirm the local save. Check the agent connection and retry before leaving.')}</p>
  if (policy.locked) return <section id="agent-quiz"><p>{t('Answers locked. Monitoring stopped.')}</p><button disabled={busy} onClick={grade}>{t('Get AI feedback')}</button></section>
  if (!prompt) return <section className="verified-notice" id="agent-quiz" data-sensei-review="">
    <h2>{t(policy.round === 1 ? 'Verified review' : 'Follow-up questions')} · {t('Attempt')} {policy.attempt}</h2>
    <p>{t('While you answer, Sensei++ checks the focused app or tab and counts copies and pastes in the questionnaire. Background work is allowed.')}</p>
    {allowed}
    <p>{t('Switching to an unapproved app or tab, including an AI assistant, or pasting text without a recent matching copy in this review flags the current question and may add a follow-up.')}</p>
    <p><strong>{t(policy.deductions ? 'A flag deducts 75% of earned credit once. A fresh follow-up can restore up to 50% of the original credit.' : 'No deductions in this pilot')}</strong></p>
    <p>{t('If you send the report, your lead sees the flags, interruptions and both scores. You can retake a flagged check before sending.')}</p>
    {!ready && <p role="status">{t('Enable Sensei++ Verified Reviews in Chrome on Windows, allow its listed sites and reload this page.')}</p>}
    <p>{t('Stopping before submission saves your draft and records an interruption. Approved calls do not require a stop.')}</p>
    {error}
    <button className="primary" disabled={saving || busy || !ready} onClick={() => send('start')}>{t('Accept and start monitoring')}</button>
  </section>
  const o = prompt.observation
  const done = prompt.answered.map((value, i) => i === prompt.index ? !!prompt.answer.trim() && prompt.assistanceUsed != null : value)
  return <section id="agent-quiz" data-sensei-review="" data-observing="" onCopy={e => {
    const el = e.target
    copy(el instanceof HTMLTextAreaElement ? el.value.slice(el.selectionStart, el.selectionEnd) : window.getSelection()?.toString() ?? '')
  }}>
    <div className="section-toolbar"><strong>{t('Monitoring active')} · {t(saved ? 'Saved locally' : 'Unsaved changes')}</strong>
      <button disabled={saving} onClick={() => send('stop')}>{t('Save and stop monitoring')}</button></div>
    {error}
    {allowed}
    <div role="status" className="review-flags">
      {o.ai && <span>{t('AI app or site in focus')}</span>}{o.switch && <span>{t('Unapproved switch')}</span>}
      {o.pastes > 0 && <span>{t('Unverified paste')} × {o.pastes}</span>}{o.interrupted && <span>{t('Observation interrupted')}</span>}
    </div>
    {away && <p>{t('Return to this window to continue. Focus checks remain active.')}</p>}
    <div hidden={away}>
      <QuizProgress disabled={saving} count={done.length} current={prompt.index} answered={done} label={t('Choose a question')} onSelect={i => send('navigate', i)} />
      <QuizWorkspace context={<SourceBlock lines={lines} reference={prompt.codeReference} t={t} copied={copy} />}>
        <div className="question-heading"><span>{t(o.kind === 'Fresh' ? 'Fresh case' : o.kind === 'Clarification' ? 'Clarification' : 'Question')} {prompt.index + 1} / {done.length}</span>
          <h2>{prompt.prompt}</h2></div>
        <label className="verified-answer">{t('Your answer')}
          <textarea disabled={saving} rows={7} maxLength={6000} onPaste={event => {
            paste.current = event.clipboardData.getData('text/plain')
            window.setTimeout(() => { paste.current = null }, 0)
          }} value={prompt.answer} onChange={e => {
            const value = e.target.value
            const input = e.nativeEvent as InputEvent
            if (input.inputType === 'insertFromPaste' && value !== prompt.answer) {
              const text = (input.data ?? paste.current)?.replaceAll('\r\n', '\n')
              if (!text || text !== copied.current.text || Date.now() > copied.current.until)
                observe({ pastes: o.pastes + 1, characters: o.characters + (text?.length ?? Math.max(0, value.length - prompt.answer.length)) })
            }
            edit({ answer: value })
          }} />
        </label>
        <label>{t('Did you use help to answer this question?')} <select disabled={saving} value={prompt.assistanceUsed == null ? '' : String(prompt.assistanceUsed)} onChange={e => edit({ assistanceUsed: e.target.value === 'true' })}>
          <option value="" disabled>{t('Select an answer')}</option><option value="false">{t('No assistance reported')}</option><option value="true">{t('Assistance used')}</option>
        </select></label>
        <div className="question-nav">
          <button disabled={saving || !prompt.index} onClick={() => send('navigate', prompt.index - 1)}>{t('Previous question')}</button>
          <button disabled={saving || prompt.index + 1 === done.length} onClick={() => send('navigate', prompt.index + 1)}>{t('Next question')}</button>
        </div>
      </QuizWorkspace>
      <button className="primary" disabled={saving || !done.every(Boolean)} onClick={() => send('lock')}>{t('Submit answers and stop monitoring')}</button>
    </div>
  </section>
}
