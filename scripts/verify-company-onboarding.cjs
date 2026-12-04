// Live acceptance: all successful onboarding/management writes are made through UI.
// No intercepted responses, fixture accounts, SQL seeding or database reset.
const { chromium, expect } = require('../client/node_modules/@playwright/test');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const root = path.resolve(__dirname, '..');
const local = path.join(root, '.local');
const base = process.env.SENSEI_LIVE_CLIENT || 'https://localhost:5173';
const adminUrl = process.env.SENSEI_LIVE_ADMIN || 'https://localhost:5175';
const run = new Date().toISOString().replace(/\D/g, '').slice(0,14);
const password = () => crypto.randomBytes(20).toString('base64url') + 'Aa1!';
const credentials = { run, company: `Onboarding ${run}`, accounts: {} };
const evidence = { run, client: base, admin: adminUrl, checks: [], errors: [] };
const save = () => { fs.writeFileSync(path.join(local, 'onboarding-accounts.json'), JSON.stringify(credentials, null, 2)); fs.writeFileSync(path.join(local, 'onboarding-evidence.json'), JSON.stringify(evidence, null, 2)); };
const mark = name => { evidence.checks.push(name); save(); console.log('PASS: ' + name); };
let browser;
async function context() { const c = await browser.newContext({ ignoreHTTPSErrors: true, viewport: { width: 1440, height: 1050 } }); await c.addInitScript(() => { if (!localStorage.getItem('sensei:locale:v1')) localStorage.setItem('sensei:locale:v1', 'en') }); return c; }
async function page(c) { const p = await c.newPage(); p.on('pageerror', e => evidence.errors.push(e.message)); return p; }
async function signIn(p, email, pass, url = base) {
  await p.goto(url); await p.getByLabel('Email', { exact: true }).fill(email); await p.getByLabel('Password', { exact: true }).fill(pass); await p.getByRole('button', { name: 'Sign in', exact: true }).click();
  await expect(p.getByLabel('Email', { exact: true })).toHaveCount(0, { timeout: 20000 });
}
async function account(p) { const r = await p.request.get(base + '/api/v1/auth/me'); expect(r.status()).toBe(200); return r.json(); }
async function activate(url, key, name) {
  const c = await context(), p = await page(c), pass = password();
  credentials.accounts[key] = { password: pass, name, activationUrl: url }; save();
  await p.goto(url); await p.getByLabel('Choose password', { exact: true }).fill(pass);
  await p.getByRole('button', { name: 'Activate Work account', exact: true }).click(); await p.waitForURL('**/work');
  const a = await account(p); expect(a.accountType).toBe('Work');
  credentials.accounts[key] = { email: a.email, password: pass, id: a.id, name }; save();
  // Actual fresh password sign-in, separate from the activation session.
  await p.goto(base + '/sign-out'); await p.getByRole('button', {name:'Sign out',exact:true}).click(); await expect(p.getByLabel('Email',{exact:true})).toBeVisible(); await signIn(p, a.email, pass); await p.goto(base + '/work');
  await expect(p.getByRole('heading', { name: credentials.company, exact: true })).toBeVisible();
  return { c, p, ...a };
}
async function createCompany(p, name, email, managerName) {
  const section = p.locator('section').filter({ has: p.getByRole('heading', { name: 'Create company', exact: true }) });
  await section.getByLabel('Company name', { exact: true }).fill(name); await section.getByLabel('Manager name', { exact: true }).fill(managerName); await section.getByLabel('Manager email', { exact: true }).fill(email);
  await section.getByRole('button', { name: 'Create company and manager', exact: true }).click();
  const link = p.getByRole('link', { name: 'Open local activation link', exact: true }); await expect(link).toBeVisible(); return link.getAttribute('href');
}
async function openProject(p, name) { await p.getByRole('button', { name, exact: true }).click(); await expect(p.getByRole('heading', { name: 'Project details', exact: true })).toBeVisible(); }
async function assign(p, name, role) {
  const f = p.locator('form').filter({ has: p.getByRole('button', { name: 'Assign to project', exact: true }) });
  await f.getByLabel('Employee', { exact: true }).selectOption({ label: name }); await f.getByLabel('Project role', { exact: true }).selectOption(role); await f.getByRole('button', { name: 'Assign to project', exact: true }).click();
  await expect(p.locator('.company-rows > li').filter({ has: p.getByText(name.split(' · ')[0], { exact: true }) }).getByRole('button', { name: 'Save role', exact: true })).toBeVisible();
}
async function negative(p, method, url, body, version) {
  return p.evaluate(async ({ method, url, body, version }) => {
    const csrf = await (await fetch('/api/v1/auth/csrf', { credentials: 'include' })).json();
    const r = await fetch(url, { method, credentials: 'include', headers: { 'X-CSRF-Token': csrf.token, 'Content-Type':'application/json', ...(version ? { 'If-Match': `"${version}"` } : {}) }, ...(body === undefined ? {} : { body: JSON.stringify(body) }) });
    return { status: r.status, data: await r.json().catch(() => null) };
  }, { method, url, body, version });
}
(async () => {
  fs.mkdirSync(local, { recursive: true }); save(); browser = await chromium.launch({ channel: process.env.PLAYWRIGHT_CHANNEL || 'msedge', headless: true });
  const ac = await context(), ap = await page(ac);
  const adminText = fs.readFileSync(path.join(local, 'admin-credentials.txt'), 'utf8');
  const adminEmail = adminText.match(/^Email:\s*(.+)$/m)?.[1].trim(), adminPass = adminText.match(/^Password:\s*(.+)$/m)?.[1].trim();
  if (!adminEmail || !adminPass) throw new Error('The existing local Admin credentials file is missing Email/Password fields.');
  await signIn(ap, adminEmail, adminPass, adminUrl); await ap.getByRole('link', { name: 'Companies', exact: true }).click();
  await expect(ap.getByRole('heading', { name: 'Companies', exact: true })).toBeVisible();
  const managerEmail = `manager-${run}@onboarding.test`;
  const activation = await createCompany(ap, credentials.company, managerEmail, 'Onboarding manager'); mark('Admin creates company and provisions manager through UI');
  const manager = await activate(activation, 'manager', 'Onboarding manager'); const mp = manager.p;
  credentials.companyId = manager.organizationId; save(); mark('Manager activates and signs in with a chosen password');
  await mp.getByRole('button', { name: 'Employees', exact: true }).click();
  const employees = [];
  for (const [key, name] of [['employee','Alex'],['lead','Blair'],['observer','Casey']]) {
    const email = `${key}-${run}@onboarding.test`; await mp.getByLabel('Employee name', { exact: true }).fill(name); await mp.getByLabel('Employee email', { exact: true }).fill(email); await mp.getByRole('button', { name: 'Add employee', exact: true }).click();
    const row = mp.locator('.company-rows > li').filter({ has: mp.getByText(email, { exact: true }) }).filter({ has: mp.getByRole('link', { name: 'Open local activation link', exact: true }) });
    const l = row.getByRole('link', { name: 'Open local activation link', exact: true }); await expect(l).toBeVisible(); employees.push({ key, name, email, ...(await activate(await l.getAttribute('href'), key, name)) });
  }
  mark('Manager provisions three employees; each activates and signs in');
  await mp.getByRole('button', { name: 'Projects', exact: true }).click();
  for (const name of ['Project A', 'Project B']) {
    const section = mp.locator('section').filter({ has: mp.getByRole('heading', { name: 'Create project', exact: true }) });
    await section.getByLabel('Project name', { exact: true }).fill(name); await section.getByLabel('Project summary', { exact: true }).fill('Live local onboarding acceptance'); await section.getByRole('button', { name: 'Create project', exact: true }).click(); await expect(mp.getByRole('heading', { name, exact: true }).last()).toBeVisible();
  }
  await openProject(mp, 'Project A');
  for (const [key, role] of [['employee','Developer'],['lead','Lead'],['observer','Observer'],['manager','Lead']]) { const a = credentials.accounts[key]; await assign(mp, `${a.name} · ${a.email}`, role); }
  const projects = await (await mp.request.get(base + `/api/v1/organizations/${manager.organizationId}/projects`)).json();
  const projectA = projects.items.find(p => p.name === 'Project A'); const projectB = projects.items.find(p => p.name === 'Project B'); credentials.projects = { A: projectA.id, B: projectB.id }; save();
  await openProject(mp, 'Project B'); await assign(mp, `Alex · ${credentials.accounts.employee.email}`, 'Lead'); mark('Two projects, independent roles and two leads in A');
  const alex = employees.find(e => e.key === 'employee'); await alex.p.reload(); await openProject(alex.p, 'Project A'); await expect(alex.p.getByRole('button', { name: 'Save project', exact: true })).toHaveCount(0);
  let denied = await negative(alex.p, 'POST', `/api/v1/organizations/${manager.organizationId}/projects`, { name: 'Forbidden', summary: '' }); expect(denied.status).toBe(403);
  denied = await negative(alex.p, 'POST', `/api/v1/organizations/${manager.organizationId}/invitations`, { email:'forbidden@example.test', displayName:'Forbidden' }); expect(denied.status).toBe(403);
  const casey = employees.find(e => e.key === 'observer'); await casey.p.reload(); await openProject(casey.p, 'Project A'); await expect(casey.p.getByRole('heading', { name: 'Direct project assignments', exact: true })).toHaveCount(0);
  denied = await negative(casey.p, 'GET', `/api/v1/organizations/${manager.organizationId}/projects/${projectA.id}/members`); expect(denied.status).toBe(403); mark('Developer and Observer management is denied by UI and backend');
  // Promote a replacement, then exercise departure of every lead and manager recovery.
  const blair = employees.find(e => e.key === 'lead'); await blair.p.reload(); await openProject(blair.p, 'Project A');
  const alexRow = blair.p.locator('.company-rows > li').filter({ has: blair.p.getByText('Alex', { exact:true }) });
  await alexRow.getByLabel('Project role', {exact:true}).selectOption('Lead'); await alexRow.getByRole('button', {name:'Save role',exact:true}).click();
  await blair.p.getByRole('button', {name:'Leave project',exact:true}).click(); await blair.p.getByRole('button', {name:'Confirm leave project',exact:true}).click(); await expect(blair.p.getByRole('button',{name:'Project A',exact:true})).toHaveCount(0);
  await alex.p.reload(); await openProject(alex.p, 'Project A'); await alex.p.getByRole('button',{name:'Leave project',exact:true}).click(); await alex.p.getByRole('button',{name:'Confirm leave project',exact:true}).click(); await expect(alex.p.getByRole('button',{name:'Project A',exact:true})).toHaveCount(0);
  await mp.reload(); await openProject(mp, 'Project A'); await mp.getByRole('button',{name:'Leave project',exact:true}).click(); await mp.getByRole('button',{name:'Confirm leave project',exact:true}).click(); await expect(mp.getByRole('heading',{name:'Project details',exact:true})).toHaveCount(0);
  await openProject(mp, 'Project A'); await expect(mp.getByText('This project has no leads. The organization manager can appoint a lead.',{exact:true})).toBeVisible();
  await assign(mp, `Blair · ${credentials.accounts.lead.email}`, 'Lead'); mark('Lead replacement, last-lead departure and manager recovery');
  await assign(mp, `Alex · ${credentials.accounts.employee.email}`, 'Developer');
  await assign(mp, `Onboarding manager · ${credentials.accounts.manager.email}`, 'Lead');
  await ap.reload(); const secondName = `Isolation ${run}`; await createCompany(ap, secondName, `isolation-${run}@other.test`, 'Other manager');
  const companies = await (await ap.request.get(adminUrl + '/api/v1/admin/companies')).json(); const other = companies.find(c => c.name === secondName);
  denied = await negative(mp, 'GET', `/api/v1/organizations/${other.id}/projects`); expect(denied.status).toBe(404); mark('Company isolation against a second UI-created company');
  // Public request and genuine Admin review.
  const pc = await context(), pp = await page(pc); await pp.goto(base + '/company/request');
  for (const [label,value] of [['Company name',`Requested ${run}`],['Contact name','Request contact'],['Contact email',`request-${run}@request.test`],['Request details','Local acceptance request, no external domain ownership claim.']]) await pp.getByLabel(label,{exact:true}).fill(value);
  await pp.getByRole('button',{name:'Submit company request',exact:true}).click(); await expect(pp.getByRole('status')).toContainText('Request submitted');
  expect((await pp.request.get(base + '/api/v1/auth/me')).status()).toBe(401);
  await ap.reload(); const requestRow = ap.locator('.company-rows > li').filter({has:ap.getByRole('heading',{name:`Requested ${run}`,exact:true})});
  await requestRow.getByLabel('Review notes',{exact:true}).fill('Approved for local UI acceptance; no public domain approved.'); await requestRow.getByRole('button',{name:'Record review',exact:true}).click(); await expect(requestRow.getByText('Approved',{exact:true})).toBeVisible(); mark('Public company request grants no access; Admin review provisions manager');
  await mp.goto(base + '/work'); await mp.screenshot({path:path.join(local,'onboarding-work-desktop-en.png'),fullPage:true});
  await ap.screenshot({path:path.join(local,'onboarding-admin-desktop-en.png'),fullPage:true});
  await mp.setViewportSize({width:320,height:900}); await mp.evaluate(()=>{localStorage.setItem('sensei:locale:v1','ru')}); await mp.reload();
  await mp.screenshot({path:path.join(local,'onboarding-work-phone-ru.png'),fullPage:true}); expect(await mp.evaluate(()=>document.documentElement.scrollWidth <= window.innerWidth)).toBeTruthy();
  await ap.setViewportSize({width:320,height:900}); await ap.evaluate(()=>{localStorage.setItem('sensei:locale:v1','ru')}); await ap.reload(); await ap.screenshot({path:path.join(local,'onboarding-admin-phone-ru.png'),fullPage:true}); expect(await ap.evaluate(()=>document.documentElement.scrollWidth <= window.innerWidth)).toBeTruthy();
  mark('RU/EN desktop and 320px layout snapshots; no horizontal overflow');
  await manager.c.storageState({path:path.join(local,'onboarding-manager-state.json')}); await ac.storageState({path:path.join(local,'onboarding-admin-state.json')});
  expect(evidence.errors).toEqual([]); save(); await browser.close();
})().catch(async e => { evidence.failure = String(e.stack || e); evidence.pages=[]; for(const c of browser?.contexts() || []) for(const p of c.pages()) { evidence.pages.push({url:p.url().replace(/#.*$/,'#[redacted]'),text:(await p.locator('body').innerText().catch(()=>'' )).slice(-2500)}); await p.screenshot({path:path.join(local,`onboarding-failure-${evidence.pages.length}.png`),fullPage:true}).catch(()=>{}); } save(); console.error(evidence.failure); console.log(JSON.stringify(evidence.pages)); await browser?.close(); process.exitCode=1; });
