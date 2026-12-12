import { describe, expect, it } from 'vitest'
import { pcmWave, TurnBuffer } from './audio'

describe('interview PCM transport', () => {
  it('downsamples canonical WAV chunks with bounded duration and preserved silence', async () => {
    const blob = pcmWave(new Float32Array(48000), 48000)
    expect(blob.type).toBe('audio/wav'); expect(blob.size).toBe(32044)
    const view = new DataView(await blob.arrayBuffer())
    expect(view.getUint32(24, true)).toBe(16000); expect(view.getUint16(22, true)).toBe(1); expect(view.getUint16(34, true)).toBe(16)
    expect(view.getInt16(44, true)).toBe(0); expect(view.getUint32(40, true)).toBe(32000)
  })
  it('clips amplitudes to signed 16-bit PCM rather than overflowing', async () => {
    const view = new DataView(await pcmWave(new Float32Array([2, -2, 1, -1]), 16000).arrayBuffer())
    expect(view.getInt16(44, true)).toBe(32767); expect(view.getInt16(46, true)).toBe(-32768)
  })
})


describe('single interview turn', () => {
  const speech = (n: number) => new Float32Array(n).fill(.2)
  it('keeps a deliberate pause in manual mode and flushes speech without a trailing silence', () => {
    const manual = new TurnBuffer(16000)
    expect(manual.append(speech(4000), false)).toBe(false)
    expect(manual.append(new Float32Array(16000), false)).toBe(false)
    expect(manual.append(speech(4000), false)).toBe(false)
    expect(manual.wave()?.size).toBe(48044)
  })
  it('detects an endpoint only for a voiced automatic response', () => {
    const auto = new TurnBuffer(16000)
    expect(auto.append(new Float32Array(16000), true)).toBe(false)
    expect(auto.append(speech(4000), true)).toBe(false)
    expect(auto.append(new Float32Array(12800), true)).toBe(true)
  })
  it('caps even subthreshold speech and silence without creating a sendable clip', () => {
    const noise = new TurnBuffer(48000)
    expect(noise.append(speech(128), true)).toBe(false)
    expect(noise.append(new Float32Array(48000 * 16), true)).toBe(true)
    expect(noise.seconds).toBe(15)
    expect(noise.wave()).toBeNull()
  })
  it('clamps the last packet to the agreed duration at a non-integer sample ratio', () => {
    const turn = new TurnBuffer(44100)
    expect(turn.append(speech(44100 * 15 + 128), false)).toBe(true)
    expect(turn.wave()?.size).toBe(480044)
  })
})
