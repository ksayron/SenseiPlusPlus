/** WebSocket-only SignalR JSON transport for the localhost demo.
 * Protocol: dotnet/aspnetcore src/SignalR/docs/specs/HubProtocol.md.
 * Deliberately bounded; no package download, CDN script or external signaling service.
 */
export class InterviewRoom {
  private socket: WebSocket | null = null
  private ping: ReturnType<typeof setInterval> | null = null
  private pending = new Map<string, { resolve: () => void; reject: (error: Error) => void; timer: ReturnType<typeof setTimeout> }>()
  private sequence = 0
  private buffer = ''
  onChanged: () => void = () => {}
  onSignal: (kind: string, payload: string) => void = () => {}
  onClosed: () => void = () => {}
  async connect(session: string, guestToken?: string) {
    this.close(); this.buffer = ''
    const url = new URL('/realtime/interviews', window.location.origin); url.protocol = url.protocol === 'https:' ? 'wss:' : 'ws:'
    const socket = new WebSocket(url); this.socket = socket
    await new Promise<void>((resolve, reject) => {
      const timeout = setTimeout(() => { socket.close(); reject(new Error('Room connection timed out. Retry connecting.')) }, 12000)
      let handshake = false
      socket.onopen = () => socket.send(JSON.stringify({ protocol: 'json', version: 1 }) + '\x1e')
      socket.onerror = () => { clearTimeout(timeout); reject(new Error('Room connection failed. Retry connecting.')) }
      socket.onclose = () => {
        clearTimeout(timeout); if (!handshake) reject(new Error('Room access ended.'))
        this.clearPending(); this.onClosed()
      }
      socket.onmessage = event => {
        if (typeof event.data !== 'string' || event.data.length > 65536 || this.buffer.length + event.data.length > 131072) { socket.close(); return }
        this.buffer += event.data
        let index: number
        while ((index = this.buffer.indexOf('\x1e')) >= 0) {
          const frame = this.buffer.slice(0, index); this.buffer = this.buffer.slice(index + 1)
          try {
            const message = JSON.parse(frame) as { type?: number; error?: string; invocationId?: string; target?: string; arguments?: unknown[] }
            if (!handshake) {
              clearTimeout(timeout); if (message.error) { reject(new Error('Room handshake failed.')); socket.close(); return }
              handshake = true; resolve(); continue
            }
            if (message.type === 1 && message.target === 'changed') this.onChanged()
            if (message.type === 1 && message.target === 'signal' && typeof message.arguments?.[0] === 'string' && typeof message.arguments?.[1] === 'string') this.onSignal(message.arguments[0], message.arguments[1])
            if (message.type === 3 && message.invocationId) {
              const pending = this.pending.get(message.invocationId); if (pending) { clearTimeout(pending.timer); this.pending.delete(message.invocationId); if (message.error) pending.reject(new Error('Room action was rejected. Reconnect to the active interview.')); else pending.resolve() }
            }
            if (message.type === 7) socket.close()
          } catch { socket.close() }
        }
      }
    })
    await this.invoke('Join', [session, guestToken ?? null])
    this.ping = setInterval(() => { if (socket.readyState === WebSocket.OPEN) socket.send('{"type":6}\x1e') }, 10000)
  }
  private invoke(target: string, args: unknown[]) {
    const socket = this.socket
    if (!socket || socket.readyState !== WebSocket.OPEN) return Promise.reject(new Error('Connect to the room first.'))
    const invocationId = String(++this.sequence)
    return new Promise<void>((resolve, reject) => {
      const timer = setTimeout(() => { this.pending.delete(invocationId); reject(new Error('Room action timed out.')) }, 10000)
      this.pending.set(invocationId, { resolve, reject, timer }); socket.send(JSON.stringify({ type: 1, invocationId, target, arguments: args }) + '\x1e')
    })
  }
  signal(kind: string, payload: string) { return this.invoke('Signal', [kind, payload]) }
  private clearPending() { for (const p of this.pending.values()) { clearTimeout(p.timer); p.reject(new Error('Room connection closed.')) } this.pending.clear(); if (this.ping) clearInterval(this.ping); this.ping = null }
  close() { const socket = this.socket; this.socket = null; if (socket) { socket.onclose = null; socket.close() } this.clearPending() }
}

export class InterviewVideo {
  private connection: RTCPeerConnection | null = null
  private stream: MediaStream | null = null
  private candidates: RTCIceCandidateInit[] = []
  private generation = 0
  constructor(private room: InterviewRoom, private local: HTMLVideoElement, private remote: HTMLVideoElement) {}
  async start() {
    this.stop(); const generation = ++this.generation
    const stream = await navigator.mediaDevices.getUserMedia({ video: true, audio: { echoCancellation: true, noiseSuppression: true } })
    if (generation !== this.generation) { stream.getTracks().forEach(t => t.stop()); return }
    this.stream = stream; this.local.srcObject = stream; this.local.muted = true
    // Host candidates are enough for the chosen one-PC demo. No public STUN or TURN dependency.
    const peer = new RTCPeerConnection({ iceServers: [] }); this.connection = peer
    stream.getTracks().forEach(track => peer.addTrack(track, stream))
    peer.onicecandidate = event => { if (event.candidate) void this.room.signal('ice', JSON.stringify(event.candidate)).catch(() => this.stop()) }
    peer.ontrack = event => { this.remote.srcObject = event.streams[0] }
    this.room.onSignal = (kind, payload) => { void this.receive(kind, payload).catch(() => this.stop()) }
  }
  async call() {
    const peer = this.connection; if (!peer) throw new Error('Enable camera and microphone first.')
    const offer = await peer.createOffer(); await peer.setLocalDescription(offer); await this.room.signal('offer', JSON.stringify(offer))
  }
  private async receive(kind: string, payload: string) {
    const peer = this.connection; if (!peer) return
    if (kind === 'hangup') { this.stop(); return }
    if (kind === 'ice') { const candidate = JSON.parse(payload) as RTCIceCandidateInit; if (peer.remoteDescription) await peer.addIceCandidate(candidate); else this.candidates.push(candidate); return }
    if (kind === 'offer' || kind === 'answer') {
      await peer.setRemoteDescription(JSON.parse(payload) as RTCSessionDescriptionInit)
      for (const candidate of this.candidates) await peer.addIceCandidate(candidate); this.candidates = []
      if (kind === 'offer') { const answer = await peer.createAnswer(); await peer.setLocalDescription(answer); await this.room.signal('answer', JSON.stringify(answer)) }
    }
  }
  mute(muted: boolean) { this.stream?.getAudioTracks().forEach(track => { track.enabled = !muted }) }
  stop(notify = false) { if (notify && this.connection) void this.room.signal('hangup', '{}').catch(() => {}); ++this.generation; this.connection?.close(); this.connection = null; this.stream?.getTracks().forEach(t => t.stop()); this.stream = null; this.local.srcObject = null; this.remote.srcObject = null; this.candidates = [] }
}
