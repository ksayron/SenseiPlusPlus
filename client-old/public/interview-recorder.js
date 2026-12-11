// Capture only. The main thread performs VAD, bounded segmentation and PCM conversion.
class SenseiInterviewRecorder extends AudioWorkletProcessor {
  process(inputs) {
    const input = inputs[0]?.[0]
    if (input) this.port.postMessage(new Float32Array(input))
    return true
  }
}
registerProcessor('sensei-interview-recorder', SenseiInterviewRecorder)
