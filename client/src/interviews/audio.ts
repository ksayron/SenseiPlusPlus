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

export class InterviewMicrophone {
  private stream: MediaStream | null = null
  private context: AudioContext | null = null
  private node: AudioWorkletNode | null = null
  private chunks: Float32Array[] = []
  private length = 0
  private voiced = 0
  private silence = 0
  private active = false
  private generation = 0
  async start(onChunk: (wav: Blob) => void, onError: (error: Error) => void, deviceId?: string) {
    this.stop(); const generation = ++this.generation
    if (!navigator.mediaDevices?.getUserMedia) throw new Error('Microphone capture requires localhost or a secure connection.')
    const stream = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true, ...(deviceId ? { deviceId: { exact: deviceId } } : {}) } })
    if (generation !== this.generation) { stream.getTracks().forEach(t => t.stop()); return }
    this.stream = stream; this.context = new AudioContext(); this.active = true
    try {
      await this.context.audioWorklet.addModule('/interview-recorder.js'); await this.context.resume()
      if (generation !== this.generation || !this.context) return
      this.node = new AudioWorkletNode(this.context, 'sensei-interview-recorder')
      this.node.port.onmessage = (event: MessageEvent<Float32Array>) => {
        if (!this.active || !this.context) return
        const chunk = event.data; let energy = 0
        for (const sample of chunk) energy += sample * sample
        const speech = Math.sqrt(energy / chunk.length) > 0.012
        if (speech) { this.voiced += chunk.length; this.silence = 0 } else this.silence += chunk.length
        // Keep a small lead-in, then stop each segment at silence or 15 seconds.
        this.chunks.push(chunk); this.length += chunk.length
        if (!this.voiced && this.length > this.context.sampleRate / 3) { const old = this.chunks.shift(); this.length -= old?.length ?? 0 }
        if (this.voiced > this.context.sampleRate / 5 && (this.silence > this.context.sampleRate * 0.8 || this.length > this.context.sampleRate * 15)) {
          const samples = new Float32Array(this.length); let offset = 0
          for (const part of this.chunks) { samples.set(part, offset); offset += part.length }
          this.chunks = []; this.length = 0; this.voiced = 0; this.silence = 0
          try { onChunk(pcmWave(samples, this.context.sampleRate)) } catch (e) { onError(e instanceof Error ? e : new Error('Audio processing failed.')) }
        }
      }
      this.context.createMediaStreamSource(stream).connect(this.node); this.node.connect(this.context.destination)
      stream.getAudioTracks().forEach(track => { track.onended = () => { if (this.active) { this.stop(); onError(new Error('Microphone disconnected. Reconnect it and start listening again.')) } } })
    } catch (error) { this.stop(); throw error }
  }
  stop() {
    ++this.generation; this.active = false; this.node?.disconnect(); this.node = null
    this.stream?.getTracks().forEach(t => t.stop()); this.stream = null
    void this.context?.close(); this.context = null; this.chunks = []; this.length = 0; this.voiced = 0; this.silence = 0
  }
}
