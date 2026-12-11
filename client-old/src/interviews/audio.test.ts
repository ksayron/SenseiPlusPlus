import { describe, expect, it } from 'vitest'
import { pcmWave } from './audio'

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
