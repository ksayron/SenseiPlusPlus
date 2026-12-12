/** Canonical, bounded PCM chunks; audio is never kept in browser storage. */
export function pcmWave(samples: Float32Array, sampleRate: number): Blob {
  const count = Math.floor(samples.length * 16000 / sampleRate)
  const bytes = new ArrayBuffer(44 + count * 2); const view = new DataView(bytes)
  const text = (offset: number, value: string) => { for (let i = 0; i < value.length; i++) view.setUint8(offset + i, value.charCodeAt(i)) }
  text(0, 'RIFF'); view.setUint32(4, bytes.byteLength - 8, true); text(8, 'WAVE'); text(12, 'fmt ')
  view.setUint32(16, 16, true); view.setUint16(20, 1, true); view.setUint16(22, 1, true); view.setUint32(24, 16000, true)
  view.setUint32(28, 32000, true); view.setUint16(32, 2, true); view.setUint16(34, 16, true); text(36, 'data'); view.setUint32(40, count * 2, true)
  const ratio = sampleRate / 16000
  for (let i = 0; i < count; i++) {
    const start = Math.floor(i * ratio); const end = Math.min(samples.length, Math.floor((i + 1) * ratio)); let sum = 0
    for (let j = start; j < end; j++) sum += samples[j]
    const value = Math.max(-1, Math.min(1, sum / Math.max(1, end - start)))
    view.setInt16(44 + i * 2, Math.round(value * (value < 0 ? 32768 : 32767)), true)
  }
  return new Blob([bytes], { type: 'audio/wav' })
}

export const maxTurnSeconds = 15

/** A single in-memory turn, even if noise never reaches the speech threshold. */
export class TurnBuffer {
  private readonly rate: number
  private readonly samples: Float32Array
  private length = 0
  private voiced = 0
  private silence = 0

  constructor(sampleRate: number) {
    this.rate = sampleRate
    this.samples = new Float32Array(sampleRate * maxTurnSeconds)
  }

  get seconds() { return Math.floor(this.length / this.rate) }

  append(chunk: Float32Array, handsFree: boolean) {
    const part = chunk.subarray(0, this.samples.length - this.length)
    this.samples.set(part, this.length)
    this.length += part.length
    let energy = 0
    for (const sample of part) energy += sample * sample
    if (energy > 0.012 ** 2 * part.length) {
      this.voiced += part.length
      this.silence = 0
    } else this.silence += part.length
    return this.length >= this.samples.length ||
      (handsFree && this.voiced >= this.rate / 5 && this.silence >= this.rate * .8)
  }

  wave() {
    return this.voiced >= this.rate / 5 ? pcmWave(this.samples.subarray(0, this.length), this.rate) : null
  }
}

interface Capture {
  deviceId: string
  handsFree: boolean
  onTurn: (wav: Blob | null, paused: boolean) => void
  onSeconds: (seconds: number) => void
  onError: () => void
}

export class InterviewMicrophone {
  private stream: MediaStream | null = null
  private context: AudioContext | null = null
  private node: AudioWorkletNode | null = null
  private buffer: TurnBuffer | null = null
  private timer?: number
  private generation = 0

  async start({ onTurn, onSeconds, onError, deviceId, handsFree }: Capture) {
    this.stop()
    const generation = this.generation
    const active = () => generation === this.generation
    const fail = () => {
      if (!active()) return
      this.stop()
      onError()
    }
    try {
      const stream = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true, ...(deviceId ? { deviceId: { exact: deviceId } } : {}) } })
      if (!active()) { stream.getTracks().forEach(t => t.stop()); return false }
      this.stream = stream
      const track = stream.getAudioTracks()[0]
      if (!track || track.readyState === 'ended') { fail(); return false }
      track.onended = fail
      const context = new AudioContext()
      this.context = context
      await context.audioWorklet.addModule('/interview-recorder.js')
      if (!active()) return false
      await context.resume()
      if (!active()) return false
      const node = new AudioWorkletNode(context, 'sensei-interview-recorder')
      this.node = node
      const buffer = new TurnBuffer(context.sampleRate)
      this.buffer = buffer
      node.onprocessorerror = fail
      node.port.onmessage = (event: MessageEvent<Float32Array>) => {
        if (!active()) return
        const before = buffer.seconds
        if (buffer.append(event.data, handsFree)) onTurn(this.finish(), handsFree && buffer.seconds < maxTurnSeconds)
        else if (before !== buffer.seconds) onSeconds(buffer.seconds)
      }
      context.createMediaStreamSource(stream).connect(node)
      node.connect(context.destination)
      // A suspended context can stop dispatching audio frames while the mic remains open.
      this.timer = window.setTimeout(() => { if (active()) onTurn(this.finish(), false) }, maxTurnSeconds * 1000)
      return true
    } catch { fail(); return false }
  }

  finish() {
    const buffer = this.buffer
    this.stop()
    return buffer?.wave() ?? null
  }

  stop() {
    ++this.generation
    window.clearTimeout(this.timer)
    if (this.node) {
      this.node.port.onmessage = null
      this.node.onprocessorerror = null
      this.node.disconnect()
      this.node = null
    }
    this.stream?.getTracks().forEach(t => { t.onended = null; t.stop() })
    this.stream = null
    void this.context?.close().catch(() => {})
    this.context = null
    this.buffer = null
  }
}
