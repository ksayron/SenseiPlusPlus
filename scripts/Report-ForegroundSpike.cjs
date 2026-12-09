const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const { execFileSync } = require('node:child_process');
const root = path.resolve(__dirname, '..');
const input = process.argv[2];
if (!input) throw new Error('Usage: node scripts/Report-ForegroundSpike.cjs MEASUREMENT_DIRECTORY [OUTPUT_JSON]');
const summary = JSON.parse(fs.readFileSync(path.join(input, 'summary.json'), 'utf8'));
const events = fs.readFileSync(path.join(input, 'events.jsonl'), 'utf8').trim().split('\n').filter(Boolean).map(JSON.parse);
const fields = new Set(['launch', 'run', 'segment', 'sequence', 'hostMs', 'category', 'tool', 'catalogVersion', 'sensorVersion']);
for (const event of events) {
  if (Object.keys(event).some(key => !fields.has(key))) throw new Error('Unexpected event field: privacy review required.');
  if (event.tool !== null && !['openai-desktop', 'claude-desktop', 'chatgpt', 'claude', 'gemini', 'copilot'].includes(event.tool))
    throw new Error('Unbounded tool identifier in log.');
}
const groups = {};
for (const row of summary.cases) {
  const group = groups[row.name] ??= { attempts: 0, passed: 0, detected: 0, misses: 0, falsePositives: 0, coverageGaps: 0 };
  group.attempts++; group.passed += Number(row.pass);
  group.detected += Number(row.observed === true);
  group.misses += Number(row.expected === true && row.observed === false);
  group.falsePositives += Number(row.expected === false && row.observed === true);
  group.coverageGaps += Number(row.coverageInterrupted === true);
}
const timing = {};
for (const name of ['native-positive', 'browser-positive']) {
  const values = summary.cases.filter(c => c.name === name).map(c => c.beginToSignalMs).filter(Number.isFinite).sort((a,b) => a-b);
  timing[name] = { metric: 'segment-begin-to-signal-including-actuator-and-transport', count: values.length,
    minMs: values[0], medianMs: values[Math.floor(values.length / 2)], maxMs: values.at(-1) };
}
function sources(directory) {
  return fs.readdirSync(path.join(root, directory), { withFileTypes: true }).flatMap(entry => {
    const relative = path.posix.join(directory, entry.name);
    if (entry.isDirectory()) return ['bin', 'obj'].includes(entry.name) ? [] : sources(relative);
    return /\.(cs|csproj|json|js|mjs)$/.test(entry.name) ? [relative] : [];
  });
}
const files = [...sources('agent-spp/tools/Sensei.ForegroundSpike'), ...sources('extensions/foreground-spike'),
  'scripts/Prepare-ForegroundSpike.ps1', 'scripts/Verify-ForegroundSpike.cjs', 'scripts/Report-ForegroundSpike.cjs'];
const report = {
  schemaVersion: 1, measuredAtUtc: path.basename(path.resolve(input)).replace(
    /^measurement-(\d{4}-\d{2}-\d{2})T(\d{2})-(\d{2})-(\d{2})-(\d{3})Z$/, '$1T$2:$3:$4.$5Z'),
  baseCommit: execFileSync('git', ['rev-parse', 'HEAD'], { cwd: root, encoding: 'utf8' }).trim(),
  environment: { windows: summary.environment.windows, elevated: summary.environment.administrator,
    monitors: summary.environment.monitors, nativeTarget: summary.nativeTarget,
    browser: { name: 'Chrome for Testing', version: summary.browserVersion, profiles: 1, site: 'chatgpt' },
    liveLandingPageLoaded: summary.liveSiteLoaded, sensorVersion: summary.sensorVersion,
    extensionVersion: summary.extensionVersion, catalogVersion: summary.environment.catalog },
  checks: { passed: summary.passed, total: summary.total }, groups, timing,
  rapid: summary.cases.filter(c => c.name.includes('-rapid-')).map(c => ({ name: c.name, detected: c.observed,
    requestedHoldMs: c.requestedHoldMs, confirmedHoldLowerBoundMs: c.confirmedHoldLowerBoundMs, actionSpanMs: c.actionSpanMs,
    beginToSignalMs: c.beginToSignalMs, coverageInterrupted: c.coverageInterrupted })),
  eventCategories: events.reduce((all, event) => { all[event.category] = (all[event.category] ?? 0) + 1; return all; }, {}),
  sourceSha256: Object.fromEntries(files.map(file => [file, crypto.createHash('sha256').update(fs.readFileSync(path.join(root, file))).digest('hex')])),
  limits: ['Foreground activity does not prove reading or assistance.',
    'Ordinary native window is a controlled fixture; no production questionnaire integration was exercised.',
    'Native app version is executable metadata; installed Codex package was separately inspected.',
    'Rapid holds are conservative measured lower bounds after focus confirmation, not a guaranteed detection threshold.',
    'One monitor and one Chromium profile were measured. Other browsers/profiles, desktop transitions and app/site rules are not accepted by inference.',
    'Embedded IDE/terminal AI, pasted answers, other devices, and visible AI without focus are outside coverage.']
};
const json = JSON.stringify(report, null, 2) + '\n';
if (process.argv[3]) fs.writeFileSync(process.argv[3], json); else process.stdout.write(json);
