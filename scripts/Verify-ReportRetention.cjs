// Real local backend/UI acceptance; only repository permissions and model-produced payloads are fixtures.
// Start backend/tools/Sensei.ReportCards.Acceptance and the main Vite client first.
const { chromium, expect } = require('../client/node_modules/@playwright/test');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const root = path.resolve(__dirname, '..');
const accounts = JSON.parse(fs.readFileSync(process.env.SENSEI_ACCEPTANCE_OUTPUT || path.join(root, '.local/issue69-accounts.json'), 'utf8'));
const base = 'http://localhost:5173';
const out = path.join(root, '.local/issue69-live'); fs.mkdirSync(out, { recursive: true });
const evidence = { boundary: 'Real HTTP, cookies, CSRF, OAuth, PostgreSQL and UI; repository permission and review/model payload fixtures; no live provider/VPN.', checks: [] };
const mark = name => { evidence.checks.push(name); fs.writeFileSync(path.join(out, 'evidence.json'), JSON.stringify(evidence, null, 2)); console.log('PASS: ' + name); };
const id = () => crypto.randomUUID();
let browser;
async function json(response) { expect(response.ok(), `${response.status()}: ${await response.text()}`).toBeTruthy(); return response.status() === 204 ? null : response.json(); }
async function csrf(context) { return { 'X-CSRF-Token': (await json(await context.request.get(base + '/api/v1/auth/csrf'))).token }; }
async function post(context, url, data, headers = {}) { return context.request.post(base + url, { data, headers: { ...await csrf(context), ...headers } }); }
async function login(role) {
  const c = await browser.newContext({ viewport: { width: 1440, height: 1050 }, locale: 'en-US' });
  await c.addInitScript(() => localStorage.setItem('sensei:locale:v1', 'en'));
  const a = accounts.Accounts[role];
  expect(a.Email).toMatch(/^issue69-/); // Never offboard a supplied real account.
  await json(await post(c, '/api/v1/auth/login', { email: a.Email, password: a.Password })); return c;
}
async function native(work) {
  const verifier = crypto.randomBytes(32).toString('base64url'); const redirect = 'http://localhost:51111/';
  const query = new URLSearchParams({ client_id: 'sensei-local-agent', redirect_uri: redirect, response_type: 'code', scope: 'openid profile offline_access work:model:invoke work:reports:write', code_challenge: crypto.createHash('sha256').update(verifier).digest('base64url'), code_challenge_method: 'S256', state: 'retention-fixture', nonce: 'retention-fixture' });
  const start = await work.request.get(base + '/connect/authorize?' + query, { maxRedirects: 0 });
  expect(start.status(), start.status() === 302 ? '' : await start.text()).toBe(302); const ticket = new URL(start.headers().location).searchParams.get('request');
  const consent = await json(await post(work, '/api/v1/auth/work-cli-consent/' + ticket, { approve: true }));
  const grant = await work.request.get(base + consent.redirect, { maxRedirects: 0 }); expect(grant.status()).toBe(302);
  const code = new URL(grant.headers().location).searchParams.get('code');
  const empty = await browser.newContext();
  const tokens = await json(await empty.request.post(base + '/connect/token', { form: { grant_type: 'authorization_code', client_id: 'sensei-local-agent', redirect_uri: redirect, code, code_verifier: verifier } }));
  return { client: empty, headers: { Authorization: 'Bearer ' + tokens.access_token }, refresh: tokens.refresh_token };
}
async function run() {
  browser = await chromium.launch({ channel: process.env.PLAYWRIGHT_CHANNEL || 'msedge' });
  const manager = await login('Manager'), lead = await login('Lead'), observer = await login('Observer'), work = await login('Developer'), personal = await login('Personal');
  if (!(await json(await personal.request.get(base + '/api/v1/auth/account-link'))).id) {
    const start = await json(await post(personal, '/api/v1/auth/account-link/requests'));
    const claim = await json(await post(work, '/api/v1/auth/account-link/claim', { code: start.code }));
    await json(await post(personal, `/api/v1/auth/account-link/requests/${start.id}/confirm`, undefined, { 'If-Match': '"' + claim.versionToken + '"' }));
  }
  const policyPath = `/api/v1/organizations/${accounts.Company}/knowledge-transfer-policy`;
  const policy = await json(await manager.request.get(base + policyPath));
  await json(await manager.request.put(base + policyPath, { data: { enabled: true }, headers: { ...await csrf(manager), 'If-Match': '"' + policy.versionToken + '"' } }));
  mark('Disposable Work/Personal accounts linked and company transfer enabled through real endpoints');
  const agent = await native(work), reportId = id(), now = new Date().toISOString(), reviewId = id();
  const report = { id: reportId, schemaVersion: 2, organizationId: accounts.Company, projectId: accounts.Project, repositoryId: accounts.Repository, checkId: reportId, checkRevision: 2, fingerprint: 'a'.repeat(64), presentation: { title: 'Transaction ownership', summary: 'Recorded caller ownership and the remaining review limitation.' }, model: 'acceptance-fixture', assisted: false, answerAware: false, completedAt: now,
    questions: [{ id: 'q1', conceptIds: [accounts.Concept], prompt: 'Who owns the transaction?', answer: 'The caller owns the transaction boundary.', score: .5, feedback: 'Name the caller explicitly.', criterion: 'Identify the transaction owner.' }], mode: 'Reviewed', review: { id: reviewId, revision: 2, completedAt: now, rulesRevision: 0, limitations: ['Caller implementation is outside the selected preview.'], findings: [{ id: 'f1', path: 'src/worker.cs', sourceLine: 8, severity: 'Low', message: 'Caller ownership', reason: 'The caller is outside the reviewed content.', suggestedAction: 'Confirm caller ownership.', confidence: 'Low', limitations: [], resolution: 'Left', explanation: 'The transaction belongs to the caller.' }] } };
  const receipt = await json(await agent.client.request.post(base + '/api/v1/agent/work/reports', { data: report, headers: agent.headers }));
  const reportPath = `/api/v1/organizations/${accounts.Company}/projects/${accounts.Project}/reports/${reportId}`;
  expect(await json(await agent.client.request.post(base + '/api/v1/agent/work/reports', { data: report, headers: agent.headers }))).toEqual(receipt);
  const safe = await json(await observer.request.get(base + reportPath)); expect(Object.keys(safe).sort()).toEqual(['id', 'summary', 'title']);
  expect((await manager.request.get(base + reportPath)).status()).toBe(404);
  mark('Native OAuth send/replay, lead access, exact Observer projection and manager-only denial');
  const leadPage = await lead.newPage(), observerPage = await observer.newPage();
  await leadPage.goto(base + receipt.path); await expect(leadPage.getByRole('article', { name: report.presentation.title })).toContainText(report.review.findings[0].explanation);
  await observerPage.goto(base + receipt.path); await expect(observerPage.getByRole('article', { name: report.presentation.title })).not.toContainText(report.questions[0].answer);
  await leadPage.screenshot({ path: path.join(out, 'lead-before.png'), fullPage: true }); await observerPage.screenshot({ path: path.join(out, 'observer.png'), fullPage: true });
  const connection = await json(await agent.client.request.post(base + '/connect/work-knowledge/request', { data: { reviewId, conceptIds: [accounts.Concept], modelRecipient: 'Acceptance fixture', workOwnerId: accounts.Accounts.Developer.Id } }));
  await json(await post(personal, `/api/v1/work-knowledge/requests/${connection.id}`, { approve: true }));
  const delegated = await json(await agent.client.request.post(base + '/connect/work-knowledge/poll', { data: { id: connection.id, pollSecret: connection.pollSecret } }));
  const capability = { Authorization: 'Bearer ' + delegated.capability };
  const snapshot = await json(await agent.client.request.get(base + '/api/v1/agent/work-knowledge/snapshot', { headers: capability }));
  const privateReport = { id: id(), schemaVersion: 1, reviewId, snapshotId: snapshot.id, familyId: id(), revision: 1, model: 'acceptance-fixture', assessmentPolicy: 'work-knowledge-agent-v1', assessedAt: now, concepts: snapshot.concepts.map(c => ({ conceptId: c.conceptId, baseVersion: c.version, previousValue: c.value, newValue: .6, state: 'Changed', feedback: 'Transaction ownership is identified; validation remains limited.', assistance: 'None', answerAware: false })), replacesId: null, presentation: { title: 'Transaction ownership', summary: 'Explained transaction ownership and the limits of the available evidence.' } };
  await json(await agent.client.request.post(base + '/api/v1/agent/work-knowledge/reports', { data: privateReport, headers: capability }));
  const personalPage = await personal.newPage(); await personalPage.goto(base + '/profile?knowledgeReport=' + privateReport.id);
  await personalPage.locator('#private-report-' + privateReport.id).getByRole('button', { name: 'Confirm and save to Personal', exact: true }).click();
  await expect(personalPage.locator('#private-report-' + privateReport.id)).toContainText('Saved to Personal');
  mark('Personal owner inspected and saved the separate report through the UI');
  const managerPage = await manager.newPage(); await managerPage.goto(base + '/work');
  await managerPage.getByRole('button', { name: 'Employees', exact: true }).click();
  const row = managerPage.locator('.company-rows li').filter({ hasText: accounts.Accounts.Developer.Email });
  await row.getByRole('button', { name: 'Permanently offboard employee', exact: true }).click();
  await managerPage.locator('.link-confirmation').getByRole('button', { name: 'Permanently offboard employee', exact: true }).click();
  await expect(row).toContainText('Work account permanently offboarded.');
  expect((await work.request.get(base + '/api/v1/auth/me')).status()).toBe(401);
  expect((await agent.client.request.post(base + '/api/v1/agent/work/reports', { data: report, headers: agent.headers })).status()).toBe(401);
  expect((await agent.client.request.get(base + '/api/v1/agent/work-knowledge/snapshot', { headers: capability })).status()).toBe(401);
  const refresh = await agent.client.request.post(base + '/connect/token', { form: { grant_type: 'refresh_token', client_id: 'sensei-local-agent', refresh_token: agent.refresh } });
  expect(refresh.status()).toBe(400);
  expect((await refresh.json()).error).toBe('invalid_grant');
  const retained = await json(await lead.request.get(base + reportPath)); expect(retained.authorActive).toBe(false); expect(retained.review.findings[0].explanation).toBe(report.review.findings[0].explanation);
  expect((await json(await personal.request.get(base + '/api/v1/auth/account-link'))).id).toBeNull();
  const history = await json(await personal.request.get(base + '/api/v1/work-knowledge/reports')); expect(history.items.find(x => x.id === privateReport.id).state).toBe('Applied');
  mark('Manager UI offboarding revoked cookie, access/refresh token and delegated capability; Personal history and author snapshot survived');
  await leadPage.reload(); await expect(leadPage.getByRole('article', { name: report.presentation.title })).toContainText('Former Work account');
  await leadPage.screenshot({ path: path.join(out, 'lead-departed.png'), fullPage: true });
  await personalPage.reload(); await expect(personalPage.locator('#private-report-' + privateReport.id)).toContainText('Saved to Personal');
  await personalPage.screenshot({ path: path.join(out, 'personal-after.png'), fullPage: true });
  evidence.report = { id: reportId, path: receipt.path, personalReport: privateReport.id }; mark('Retained lead card and independent Personal history rehearsed in the running UI');
}
run().catch(error => { console.error(error); process.exitCode = 1; }).finally(async () => { if (browser) await browser.close(); });
