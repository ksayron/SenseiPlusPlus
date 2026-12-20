import { spawn, ChildProcessWithoutNullStreams } from 'node:child_process';
import { EventEmitter } from 'node:events';

const readMethods = new Set(['hello', 'state', 'stage.status', 'quiz.get', 'quiz.list', 'quiz.preview', 'quiz.settings']);
const defaultDeadline = (method: string) => readMethods.has(method) || method === 'cancel' ? 30_000 : 10 * 60_000;

export class Bridge extends EventEmitter {
  private child: ChildProcessWithoutNullStreams;
  private next = 0;
  private buffer = '';
  private closed = false;
  private pending = new Map<string, { resolve: (v: unknown) => void; reject: (e: Error) => void; timer: NodeJS.Timeout }>();
  constructor(executable: string, args: string[] = [], private readonly deadline = defaultDeadline) {
    super();
    this.child = spawn(executable, [...args, 'bridge'], { shell: false, windowsHide: true, stdio: 'pipe' });
    this.child.stdout.setEncoding('utf8');
    this.child.stdout.on('data', (chunk: string) => this.read(chunk));
    // Never forward subprocess stderr: errors are surfaced as structured codes only.
    this.child.stderr.resume();
    this.child.on('error', () => this.fail('agent_start_failed'));
    this.child.stdin.on('error', () => this.fail('agent_disconnected'));
    this.child.on('exit', () => this.fail('agent_disconnected'));
  }
  request<T>(method: string, params: unknown = {}): { promise: Promise<T>; cancel: () => void } {
    const id = String(++this.next);
    const promise = new Promise<T>((resolve, reject) => {
      if (this.closed) { reject(new Error('agent_disconnected')); return; }
      const line = JSON.stringify({ version: 1, id, method, params });
      if (line.length > 64 * 1024) { reject(new Error('request_too_large')); return; }
      const timer = setTimeout(() => {
        this.pending.delete(id);
        reject(new Error(readMethods.has(method) ? 'agent_timeout' : 'agent_timeout_outcome_unknown'));
      }, this.deadline(method));
      this.pending.set(id, { resolve: value => resolve(value as T), reject, timer });
      this.child.stdin.write(line + '\n');
    });
    return { promise, cancel: () => {
      const call = this.pending.get(id);
      if (!call) return;
      this.pending.delete(id); clearTimeout(call.timer);
      call.reject(new Error(readMethods.has(method) ? 'agent_cancelled' : 'agent_cancelled_outcome_unknown'));
      void this.call('cancel', { requestId: id }).catch(() => {});
    } };
  }
  call<T>(method: string, params: unknown = {}): Promise<T> { return this.request<T>(method, params).promise; }
  private read(chunk: string) {
    this.buffer += chunk;
    let newline: number;
    while ((newline = this.buffer.indexOf('\n')) >= 0) {
      if (newline > 4 * 1024 * 1024) { this.fail('response_too_large'); this.dispose(); return; }
      const line = this.buffer.slice(0, newline); this.buffer = this.buffer.slice(newline + 1);
      try {
        const m = JSON.parse(line);
        if (m.version !== 1) throw new Error();
        if (typeof m.notification === 'string') this.emit('notification', m.notification, m.data);
        else if (typeof m.id === 'string' && this.pending.has(m.id)) {
          const p = this.pending.get(m.id)!; this.pending.delete(m.id); clearTimeout(p.timer);
          if (m.error) p.reject(new Error(typeof m.error.code === 'string' ? m.error.code : 'agent_operation_failed'));
          else p.resolve(m.result);
        } else if (typeof m.id === 'string' && /^[1-9]\d*$/.test(m.id) && Number(m.id) <= this.next) {
          // A completed, cancelled or timed-out call can still send a late reply.
        } else if (m.error) { this.fail('protocol_error'); this.dispose(); }
      } catch { this.fail('protocol_error'); this.dispose(); return; }
    }
    if (this.buffer.length > 4 * 1024 * 1024) { this.fail('response_too_large'); this.dispose(); }
  }
  private fail(code: string) {
    if (this.closed) return;
    this.closed = true;
    for (const p of this.pending.values()) { clearTimeout(p.timer); p.reject(new Error(code)); }
    this.pending.clear(); this.emit('disconnected', code);
  }
  dispose() {
    this.fail('agent_disconnected'); this.child.stdin.end();
    const child = this.child;
    const timeout = setTimeout(() => { if (child.exitCode === null) child.kill(); }, 1500);
    timeout.unref();
  }
}
