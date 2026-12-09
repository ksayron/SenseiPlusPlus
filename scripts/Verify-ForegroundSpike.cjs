// Real desktop/window/extension measurements. Run with no simultaneous manual input.
// Only this script's observer, fixture and isolated browser are closed in finally.
const { createRequire } = require('node:module');
const { resolve, join } = require('node:path');
const fs = require('node:fs');
const net = require('node:net');
const { spawn, execFileSync } = require('node:child_process');
const { once } = require('node:events');
const { performance } = require('node:perf_hooks');
const root = resolve(__dirname, '..');
const requireClient = createRequire(join(root, 'agent-client/package.json'));
const { chromium } = requireClient('playwright');
const executable = join(root, 'agent-spp/tools/Sensei.ForegroundSpike/bin/Release/net10.0-windows/Sensei.ForegroundSpike.exe');
const extension = join(root, '.local/foreground-spike/extension');
const output = join(root, '.local/foreground-spike', `measurement-${new Date().toISOString().replace(/[:.]/g, '-')}`);
const smoke = process.argv.includes('--smoke');
const nativePid = Number(process.argv.find(a => a.startsWith('--native-pid='))?.split('=')[1] ?? 0);
if (!nativePid) throw new Error('Specify --native-pid for an already running dedicated AI desktop app. No apps are installed automatically.');
const env = JSON.parse(execFileSync(executable, ['--environment'], { encoding: 'utf8' }));
const nativeTarget = JSON.parse(execFileSync(executable, ['--target-info', String(nativePid)], { encoding: 'utf8' }));
if (!nativeTarget.tool) throw new Error('The named PID is not a recognized dedicated AI app.');
if (env.administrator) throw new Error('Standard-user token required.');
fs.mkdirSync(output, { recursive: true });
let observer, ordinary, context, socket;
const cases = [];
const sleep = ms => new Promise(r => setTimeout(r, ms));
const focus = pid => {
  try { execFileSync(executable, ['--focus', String(pid)], { windowsHide: true, timeout: 4000 }); return true; }
  catch { return false; }
};
const queue = []; let buffered = '';
async function command(command) {
  return new Promise((resolve, reject) => {
    const timeout = setTimeout(() => reject(new Error('control_timeout')), 5000);
    queue.push(value => { clearTimeout(timeout); resolve(value); });
    socket.write(`${JSON.stringify({ command })}\n`);
  });
}
async function connect() {
  for (let i = 0; i < 50; i++) {
    try {
      const s = net.createConnection(`\\\\.\\pipe\\${env.pipe}`);
      await Promise.race([once(s, 'connect'), once(s, 'error').then(([e]) => { throw e; })]);
      socket = s; s.on('error', () => {});
      s.on('data', data => { buffered += data; let index; while ((index = buffered.indexOf('\n')) >= 0) {
        const line = buffered.slice(0, index); buffered = buffered.slice(index + 1); queue.shift()?.(JSON.parse(line));
      } });
      s.write('{"type":"control"}\n'); return;
    } catch { await sleep(100); }
  }
  throw new Error('observer_not_ready');
}
async function cycle(name, expected, action, prepare = async () => {}, dwell = 650) {
  await prepare();
  if (!focus(ordinary.pid)) throw new Error('ordinary_focus_failed');
  await sleep(300);
  await command('new');
  const before = await command('begin');
  const started = performance.now();
  const actionResult = await action();
  const acted = typeof actionResult === 'object' ? actionResult.succeeded : actionResult;
  await sleep(dwell);
  const after = await command('status');
  await command('submit');
  const record = { name, expected, actionSucceeded: acted, observed: after.state.signalObserved,
    coverageInterrupted: after.state.coverageInterrupted, run: before.state.run,
    elapsedMs: Math.round(performance.now() - started), ...(typeof actionResult === 'object' ? actionResult : {}),
    pass: acted && after.state.signalObserved === expected };
  cases.push(record); console.log(JSON.stringify(record));
  return record;
}
(async () => {
  try {
    observer = spawn(executable, ['--output', output, '--test-control'], { windowsHide: false, stdio: 'ignore' });
    ordinary = spawn(executable, ['--ordinary-window'], { windowsHide: false, stdio: 'ignore' });
    await connect();
    const launchBrowser = () => chromium.launchPersistentContext(join(output, 'browser-profile'), {
      headless: false, args: [`--disable-extensions-except=${extension}`, `--load-extension=${extension}`],
      viewport: { width: 1000, height: 700 },
    });
    context = await launchBrowser();
    const browserVersion = context.browser().version();
    let workers = context.serviceWorkers();
    if (!workers.length) workers = [await context.waitForEvent('serviceworker', { timeout: 15000 })];
    const ordinaryTab = await context.newPage(); await ordinaryTab.goto('about:blank');
    const aiTab = await context.newPage();
    // No login, prompt submission or model call. Record only the bounded portal ID.
    let liveSiteLoaded = true;
    try { await aiTab.goto('https://chatgpt.com/', { waitUntil: 'domcontentloaded', timeout: 30000 }); }
    catch { liveSiteLoaded = false; }
    for (let i = 0; i < 30 && !(await command('status')).connections; i++) await sleep(200);
    const connected = await command('status');
    if (!connected.connections) throw new Error('extension_not_connected:' + connected.transportState);
    await sleep(1000);
    const browserPid = JSON.parse(execFileSync('powershell.exe', ['-NoProfile', '-Command',
      "Get-Process chrome | Where-Object MainWindowHandle -ne 0 | Select-Object -First 1 -ExpandProperty Id | ConvertTo-Json"], { encoding: 'utf8' }));
    const repetitions = smoke ? 1 : 10;
    for (let i = 0; i < repetitions; i++) {
      await cycle('native-positive', true, async () => focus(nativePid));
      await cycle('native-background-negative', false, async () => focus(ordinary.pid));
      await cycle('browser-positive', true, async () => { await aiTab.bringToFront(); return focus(browserPid); });
      await cycle('browser-ordinary-tab-negative', false, async () => { await ordinaryTab.bringToFront(); return focus(browserPid); });
      await cycle('browser-unfocused-ai-tab-negative', false, async () => focus(ordinary.pid), async () => { await aiTab.bringToFront(); });
    }
    if (!smoke) {
      for (const dwell of [100, 250, 500, 1000]) {
        await cycle(`native-rapid-${dwell}`, true, async () => {
          const actionStart = performance.now();
          if (!focus(nativePid)) return false;
          const confirmed = performance.now(); await sleep(dwell);
          const lowerBound = performance.now() - confirmed;
          return { succeeded: focus(ordinary.pid), requestedHoldMs: dwell,
            confirmedHoldLowerBoundMs: Math.round(lowerBound), actionSpanMs: Math.round(performance.now() - actionStart) };
        }, undefined, 300);
        await cycle(`browser-rapid-${dwell}`, true, async () => {
          const actionStart = performance.now();
          await aiTab.bringToFront(); if (!focus(browserPid)) return false;
          const confirmed = performance.now(); await sleep(dwell);
          const lowerBound = performance.now() - confirmed;
          await ordinaryTab.bringToFront();
          return { succeeded: true, requestedHoldMs: dwell, confirmedHoldLowerBoundMs: Math.round(lowerBound),
            actionSpanMs: Math.round(performance.now() - actionStart) };
        }, undefined, 300);
      }
      // Initial browser sample without relying on a post-start tab activation.
      for (let i = 0; i < 3; i++) {
        await command('new'); await aiTab.bringToFront(); if (!focus(browserPid)) throw new Error('browser_focus_failed');
        const before = await command('begin'); await sleep(650); const state = await command('status'); await command('submit');
        cases.push({ name: 'browser-initial-snapshot', run: before.state.run, pass: state.state.signalObserved });
      }
      for (let i = 0; i < 3; i++) {
        const first = await cycle('followup-native-first-segment', true, async () => focus(nativePid));
        await command('begin'); const state = await command('status'); await command('submit');
        cases.push({ name: 'followup-retains-signal', pass: state.state.run === first.run && state.state.signalObserved });
        await command('new'); const fresh = await command('status');
        cases.push({ name: 'new-attempt-separate', pass: fresh.state.run !== first.run && !fresh.state.signalObserved });
      }
      // Real native transport loss, not a forged browser snapshot.
      for (let i = 0; i < 3; i++) {
        if (!focus(ordinary.pid)) throw new Error('ordinary_focus_failed');
        await sleep(500);
        await command('new'); await command('begin');
        if (!focus(nativePid)) throw new Error('native_focus_failed');
        await sleep(500);
        await context.close(); context = null; await sleep(1800);
        const s = await command('status');
        cases.push({ name: 'browser-disconnect-retains-native-signal', pass: s.state.coverageInterrupted && s.state.signalObserved });
        await command('submit');
        if (i < 2) {
          context = await launchBrowser();
          for (let j = 0; j < 30 && !(await command('status')).connections; j++) await sleep(200);
          await sleep(1000);
        }
      }
      for (let i = 0; i < 3; i++) {
        if (!focus(ordinary.pid)) throw new Error('ordinary_focus_failed');
        await command('new'); await command('begin'); await sleep(500);
        const s = await command('status');
        cases.push({ name: 'missing-browser-is-coverage-gap', pass: s.state.coverageInterrupted && !s.state.signalObserved });
        await command('submit');
      }
    }
    const events = fs.readFileSync(join(output, 'events.jsonl'), 'utf8').trim().split('\n').filter(Boolean).map(JSON.parse);
    for (const row of cases.filter(c => c.run && c.expected === true)) {
      const runEvents = events.filter(e => e.run === row.run);
      const start = runEvents.find(e => e.category === 'segment-started');
      const signal = runEvents.find(e => e.category === 'native-foreground' || e.category === 'browser-foreground');
      if (start && signal) row.beginToSignalMs = Math.round((signal.hostMs - start.hostMs) * 1000) / 1000;
    }
    const summary = { kind: 'real-windows-focus-measurement', environment: env, nativeTarget, browserVersion,
      sensorVersion: 'foreground-spike/0.1.0', extensionVersion: '0.1.0',
      liveSiteLoaded, cases, passed: cases.filter(c => c.pass).length, total: cases.length,
      note: 'Ordinary window is a controlled native fixture. Stale-message tests are separate state fixtures. This is not production Sensei integration.' };
    fs.writeFileSync(join(output, 'summary.json'), JSON.stringify(summary, null, 2));
    console.log(JSON.stringify({ output, passed: summary.passed, total: summary.total }));
    if (summary.passed !== summary.total) process.exitCode = 1;
  } catch (error) {
    fs.writeFileSync(join(output, 'failure.json'), JSON.stringify({ error: error.message, environment: env, cases }, null, 2));
    console.error(error.message); process.exitCode = 1;
  } finally {
    if (socket?.writable) { try { await command('quit'); } catch {} socket.destroy(); }
    if (context) await context.close();
    if (ordinary && ordinary.exitCode === null) ordinary.kill();
    if (observer && observer.exitCode === null) { await sleep(500); if (observer.exitCode === null) observer.kill(); }
    focus(nativePid);
  }
})();
