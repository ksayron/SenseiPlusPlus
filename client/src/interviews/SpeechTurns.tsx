import { useEffect, useEffectEvent, useLayoutEffect, useRef, useState } from 'react'
import { Mic, MicOff, Play } from 'lucide-react'
import { Button } from '../components/ui/button'
import { Spinner } from '../components/ui/loading'
import { ApiError } from '../api'
import { useLocale } from '../i18n'
import { interviews, type Interview } from './api'
import { InterviewMicrophone, maxTurnSeconds } from './audio'

interface Props {
  session: Interview
  token?: string
  busy: boolean
  muted: boolean
  automatic: boolean
  setAutomatic: (active: boolean) => void
  onBlocked: (blocked: boolean) => void
  accept: (session: Interview) => void
  refresh: () => Promise<void>
}

type Clip = { wav: Blob; operationId: ReturnType<typeof crypto.randomUUID>; question: string }
type Phase = 'idle' | 'synthesizing' | 'playing' | 'permission' | 'recording' | 'preview' | 'sending' | 'uncertain' | 'saved'

function Preview({ wav, label }: { wav: Blob; label: string }) {
  const ref = useRef<HTMLAudioElement>(null)
  useLayoutEffect(() => {
    const player = ref.current!
    const url = URL.createObjectURL(wav)
    player.src = url
    return () => { player.pause(); player.removeAttribute('src'); URL.revokeObjectURL(url) }
  }, [wav])
  return <audio controls controlsList="nodownload" preload="metadata" ref={ref} aria-label={label} />
}

/** Mounted per session, participant, active question and room lifecycle. No audio in storage. */
export function SpeechTurns({ session, token, busy, muted, automatic, setAutomatic, onBlocked, accept, refresh }: Props) {
  const locale = useLocale()
  const tr = (en: string, ru: string) => locale === 'ru' ? ru : en
  const voice = session.mode === 'Voice'
  const interviewer = session.ownerIsInterviewer ? !token : !!token
  const [consent, setConsent] = useState(false)
  const [phase, setPhase] = useState<Phase>('idle')
  const [error, setError] = useState('')
  const [seconds, setSeconds] = useState(0)
  const [clip, setClip] = useState<Clip | null>(null)
  const [devices, setDevices] = useState<MediaDeviceInfo[]>([])
  const [deviceId, setDeviceId] = useState('')
  const [mic] = useState(() => new InterviewMicrophone())
  const request = useRef<AbortController | null>(null)
  const player = useRef<HTMLAudioElement | null>(null)
  const attempt = useRef(0)
  const pending = voice && session.questions.some(q => q.assessmentPending)
  const active = session.status === 'Active' && !!session.activeQuestionId && !pending
  const ready = phase === 'idle' || phase === 'saved'
  const preview = phase === 'preview' || phase === 'uncertain'
  const speaking = phase === 'playing' || phase === 'synthesizing'
  const recording = phase === 'permission' || phase === 'recording'

  useLayoutEffect(() => {
    onBlocked(!ready || automatic)
    return () => onBlocked(false)
  }, [ready, automatic, onBlocked])

  function release() {
    ++attempt.current
    mic.stop()
    request.current?.abort()
    request.current = null
    const sound = player.current
    if (sound) {
      sound.onended = sound.onerror = null
      sound.pause()
      URL.revokeObjectURL(sound.src)
      player.current = null
    }
  }

  const dispose = useEffectEvent(release)
  useLayoutEffect(() => () => dispose(), [])
  function reset(reason = '') {
    release()
    setAutomatic(false)
    setPhase('idle')
    setClip(null)
    setError(reason)
  }

  async function send(turn: Clip) {
    if (request.current || !active || turn.question !== session.activeQuestionId) return
    const controller = new AbortController()
    request.current = controller
    setPhase('sending')
    const timer = window.setTimeout(() => controller.abort(), 60000)
    try {
      const result = await interviews.audio(session, turn.question, turn.wav, token, turn.operationId, controller.signal)
      if (request.current !== controller) return
      setClip(null)
      setPhase('saved')
      accept(result)
      void refresh()
    } catch (cause) {
      if (request.current !== controller) return
      if (cause instanceof ApiError && cause.status >= 400 && cause.status < 500 && ![408, 429].includes(cause.status)) {
        reset(cause.status === 409
          ? tr('The interview changed. Check the current question before answering again.', 'Интервью изменилось. Проверьте текущий вопрос перед новым ответом.')
          : tr('Recording rejected. Check your access and the current question, or use text.', 'Запись отклонена. Проверьте доступ и текущий вопрос или используйте текст.'))
        void refresh()
        return
      }
      // The server may have committed before the response was lost. Keep exact bytes + receipt key.
      setAutomatic(false)
      setPhase('uncertain')
      void refresh()
    } finally {
      window.clearTimeout(timer)
      if (request.current === controller) request.current = null
    }
  }

  function finish(wav: Blob | null, autoSend: boolean) {
    if (!wav || !session.activeQuestionId) {
      reset(tr('No clear speech detected. Try again or use text.', 'Речь не распознана. Повторите запись или используйте текст.'))
      return
    }
    const next = { wav, operationId: crypto.randomUUID(), question: session.activeQuestionId }
    setClip(next)
    if (autoSend) void send(next)
    else {
      setAutomatic(false)
      setPhase('preview')
    }
  }

  async function listen(handsFree: boolean) {
    const current = ++attempt.current
    setSeconds(0)
    setError('')
    setPhase('permission')
    const started = await mic.start({
      deviceId, handsFree, onSeconds: setSeconds,
      onTurn: (wav, paused) => finish(wav, handsFree && paused),
      onError: () => reset(tr('Microphone unavailable. Check access and the input device, or use text.', 'Микрофон недоступен. Проверьте разрешение и устройство или используйте текст.')),
    })
    if (!started || current !== attempt.current) return
    setPhase('recording')
    try {
      const inputs = await navigator.mediaDevices.enumerateDevices()
      if (current === attempt.current) setDevices(inputs.filter(d => d.kind === 'audioinput'))
    } catch { /* Listing devices is optional. */ }
  }

  async function speak(handsFree: boolean) {
    if (!session.activeQuestionId || request.current) return
    const controller = new AbortController()
    request.current = controller
    setError('')
    setPhase('synthesizing')
    const fail = () => {
      if (request.current === controller) reset(tr('Could not play the question. Read it below or try again.', 'Не удалось озвучить вопрос. Прочитайте его ниже или повторите попытку.'))
    }
    const timer = window.setTimeout(() => controller.abort(), 45000)
    try {
      const wav = await interviews.speak(session, session.activeQuestionId, controller.signal)
      if (request.current !== controller) return
      const sound = new Audio(URL.createObjectURL(wav))
      player.current = sound
      sound.onerror = fail
      sound.onended = () => {
        if (request.current !== controller) return
        release()
        if (handsFree) void listen(true)
        else setPhase('idle')
      }
      await sound.play()
      if (request.current === controller) setPhase('playing')
    } catch { fail() } finally { window.clearTimeout(timer) }
  }

  const startCall = useEffectEvent(() => { void speak(true) })
  useEffect(() => {
    if (automatic && active && !session.failure) startCall()
  }, [automatic, active, session.failure])

  const status = {
    idle: muted ? tr('Call microphone muted.', 'Микрофон звонка выключен.') : '',
    synthesizing: tr('Preparing question…', 'Подготовка вопроса…'),
    playing: tr('Playing question', 'Озвучивание вопроса'),
    permission: tr('Waiting for microphone access…', 'Ожидание доступа к микрофону…'),
    recording: tr('Recording', 'Идёт запись'),
    preview: tr('Preview only. Nothing sent.', 'Предпросмотр. Запись не отправлена.'),
    sending: tr('Sending for transcription…', 'Отправка на распознавание…'),
    uncertain: tr('Save not confirmed. Retry this same clip or check the transcript before typing. Discard only removes the local copy.', 'Сохранение не подтверждено. Повторите отправку той же записи или проверьте стенограмму перед вводом текста. Удаляется только локальная копия.'),
    saved: tr('Turn saved in transcript.', 'Реплика сохранена в стенограмме.'),
  }[phase]
  return <div className="interview-speech">
    <p className="interview-note">{voice
      ? tr('Record up to 15 seconds and preview before sending. AI call plays the question and automatically sends your voice after a pause. Sensei saves the transcript, not the audio.', 'Запишите до 15 секунд и прослушайте перед отправкой. В звонке с ИИ вопрос озвучивается, а пауза автоматически отправляет речь. Sensei сохраняет стенограмму, а не звук.')
      : tr('Separate from the call: record your own microphone for up to 15 seconds. Sensei transcribes sent clips and saves the transcript, not the audio.', 'Отдельно от звонка: запись вашего микрофона до 15 секунд. Sensei распознаёт отправленные записи и сохраняет стенограмму, а не звук.')}</p>
    {!voice && <label className="interview-consent"><input type="checkbox" checked={consent} disabled={!active || phase === 'sending'} onChange={e => { setConsent(e.target.checked); if (!e.target.checked) reset() }} />{tr('Everyone agreed to transcription', 'Все участники согласны на расшифровку')}</label>}
    {error && <p className="form-error" role="alert">{error}</p>}
    {status && <p className="interview-turn-status" role="status">
      {(phase === 'synthesizing' || phase === 'permission' || phase === 'sending') && <Spinner />}
      {phase === 'recording' && <Mic size={16} />} {status}
      {phase === 'recording' && <span role="timer" aria-live="off">0:{String(seconds).padStart(2, '0')} / 0:{maxTurnSeconds}</span>}
    </p>}
    {preview && clip && <Preview wav={clip.wav} label={tr('Review your recording', 'Прослушать запись')} />}
    <div className="interview-actions">
      {voice && automatic && <Button onClick={() => phase === 'sending' ? setAutomatic(false) : reset()}>{tr('Stop AI call', 'Остановить звонок с ИИ')}</Button>}
      {ready && !automatic && <>
        <Button disabled={!active || busy || muted || (!voice && !consent)} onClick={() => void listen(false)}><Mic size={16} />{interviewer ? tr('Record interviewer speech', 'Записать речь интервьюера') : tr('Answer by microphone', 'Ответить в микрофон')}</Button>
        {voice && <>
          <Button variant="outline" disabled={!active || busy || !!session.failure} onClick={() => setAutomatic(true)}>{tr('Start AI call', 'Начать звонок с ИИ')}</Button>
          <Button variant="outline" disabled={!active || busy} onClick={() => void speak(false)}><Play size={16} />{tr('Play question', 'Озвучить вопрос')}</Button>
        </>}
      </>}
      {speaking && !automatic && <Button variant="outline" onClick={() => reset()}>{tr('Interrupt speech', 'Прервать озвучивание')}</Button>}
      {phase === 'recording' && <Button onClick={() => finish(mic.finish(), false)}><MicOff size={16} />{automatic ? tr('Stop listening', 'Остановить прослушивание') : tr('Finish recording', 'Завершить запись')}</Button>}
      {recording && <Button variant="outline" onClick={() => reset()}>{tr('Cancel recording', 'Отменить запись')}</Button>}
      {preview && clip && <>
        <Button disabled={!active || busy} onClick={() => void send(clip)}>{phase === 'uncertain' ? tr('Retry sending', 'Повторить отправку') : tr('Send recording', 'Отправить запись')}</Button>
        <Button variant="outline" onClick={() => reset()}>{tr('Discard local clip', 'Удалить локальную запись')}</Button>
      </>}
    </div>
    {!!devices.length && ready && !automatic && <label className="interview-device">{tr('Microphone input', 'Вход микрофона')}<select value={deviceId} onChange={e => setDeviceId(e.target.value)}><option value="">{tr('Default device', 'По умолчанию')}</option>{devices.map((d, i) => <option key={d.deviceId} value={d.deviceId}>{d.label || `${tr('Microphone', 'Микрофон')} ${i + 1}`}</option>)}</select></label>}
  </div>
}
