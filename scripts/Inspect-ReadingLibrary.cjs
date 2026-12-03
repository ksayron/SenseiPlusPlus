// Bounded real-browser inspection. Run from the repository root after starting
// the app against the isolated preview database. No exercise/model calls occur.
const path = require('node:path');
const fs = require('node:fs');
const root = path.resolve(__dirname, '..');
const { chromium } = require(path.join(root, 'client/node_modules/@playwright/test'));
const baseURL = process.argv[2] || 'http://localhost:5173';
const output = path.join(root, 'docs/ui/reading-library-2026-12-02');
fs.mkdirSync(output, { recursive: true });

(async () => {
  const browser = await chromium.launch({ channel: 'msedge' });
  const auth = path.join(root, '.tmp/learning-refresh/preview-auth.json');
  const api = await browser.newContext({ baseURL, storageState: auth, ignoreHTTPSErrors: true });
  const response = await api.request.get('/api/v1/learning/topics?limit=100');
  if (!response.ok()) throw new Error('Could not load the authenticated topic catalogue');
  const topics = (await response.json()).items;
  const readings = topics.filter(t => t.materialVersions.length);
  if (readings.length !== 40 || topics.length !== 61 || topics.some(t => t.availableFamilies)) throw new Error('Unexpected replacement catalogue');
  const find = key => topics.find(t => t.concept.key === key);
  const values = find('csharp-03-03-values');
  const results = [];
  const errors = [];
  const assert = (value, message) => { if (!value) throw new Error(message); };
  // Verify every material and its links via the actual application API.
  for (const topic of readings) {
    const material = await api.request.get('/api/v1/learning/materials/' + topic.materialVersions[0]);
    assert(material.ok(), 'Material does not resolve: ' + topic.concept.key);
    const body = await material.json();
    assert(body.locale === 'en' && body.blocks.some(b => b.kind === 'code') && body.blocks.some(b => b.kind === 'link'), 'Incomplete material');
    assert(topic.relations.every(r => topics.some(t => t.concept.id === r.sourceId) && topics.some(t => t.concept.id === r.targetId)), 'Dangling topic relation');
  }
  for (const width of [1440, 768, 320]) for (const locale of ['en', 'ru']) for (const theme of ['coastal', 'coastal-night']) {
    const context = await browser.newContext({ baseURL, storageState: auth, ignoreHTTPSErrors: true, viewport: { width, height: width === 320 ? 900 : 1050 }, permissions: ['clipboard-read', 'clipboard-write'] });
    await context.addInitScript(({ locale, theme }) => { localStorage.setItem('sensei:locale:v1', locale); localStorage.setItem('sensei:appearance:v1', theme); }, { locale, theme });
    const page = await context.newPage();
    page.on('pageerror', error => errors.push(error.message));
    page.on('response', response => { if (response.url().includes('/api/') && response.status() >= 500) errors.push(response.status() + ' ' + new URL(response.url()).pathname); });
    const check = async route => {
      await page.goto(route); await page.locator('main').waitFor();
      await page.waitForTimeout(180);
      const overflow = await page.evaluate(() => document.documentElement.scrollWidth > innerWidth + 1);
      assert(!overflow, `Page overflow: ${width}/${locale}/${theme} ${route}`);
      results.push({ width, locale, theme, route, overflow });
    };
    await check('/learn/topics');
    await page.locator('.reading-list a').first().waitFor();
    assert(await page.locator('.reading-list > li').count() === 1, 'Library should open at language roots');
    await page.locator('.reading-list a').first().click();
    await page.getByRole('heading', { name: 'C#', exact: true }).waitFor();
    await page.locator('.reading-list a').first().click();
    await page.getByRole('heading', { name: 'Introduction to C#', exact: true }).waitFor();
    await page.locator('.reading-list a').first().click();
    await page.getByRole('heading', { name: 'Program structure and execution', exact: true }).waitFor();
    await page.locator('.material-blocks pre').waitFor();
    await check('/learn/topics/' + values.concept.id);
    await page.locator('.material-blocks pre').waitFor();
    assert(await page.getByRole('link', { name: locale === 'ru' ? 'Практика' : 'Practice', exact: true }).count() === 0, 'Reading-only UI offers practice');
    assert((await page.locator('.reading-links a').count()) > 0, 'Prerequisite/next links missing');
    const code = page.locator('pre').first();
    await code.focus();
    const scrollable = await code.evaluate(el => el.scrollWidth > el.clientWidth);
    if (scrollable) { await page.keyboard.press('ArrowRight'); await page.waitForTimeout(200); assert(await code.evaluate(el => el.scrollLeft) > 0, 'Code cannot be scrolled with keyboard'); }
    await code.evaluate(el => { el.scrollLeft = 0; });
    if (width === 1440 && theme === 'coastal') {
      await page.getByRole('button', { name: locale === 'ru' ? 'Скопировать код' : 'Copy code', exact: true }).first().click();
      await page.getByRole('status').filter({ hasText: locale === 'ru' ? 'Код скопирован' : 'Code copied' }).waitFor();
      const copied = await page.evaluate(() => navigator.clipboard.readText());
      assert(copied.replace(/\r\n/g, '\n') === (await code.locator('code').textContent()).replace(/\r\n/g, '\n'), 'Copied code differs from displayed example');
    }
    if (locale === 'ru' && theme === 'coastal' || locale === 'en' && theme === 'coastal-night') await page.screenshot({ path: path.join(output, `reading-${width}-${locale}-${theme}.png`), fullPage: true });
    await check('/');
    await page.getByRole('heading', { name: locale === 'ru' ? 'Главная' : 'Home', exact: true }).waitFor();
    await check('/profile');
    await page.locator('.profile-person').waitFor();
    if (width === 320 && locale === 'ru' && theme === 'coastal-night') await page.screenshot({ path: path.join(output, 'profile-320-ru-night.png'), fullPage: true });
    await check('/connections');
    await check('/learn/offline');
    if (width === 768 && locale === 'en' && theme === 'coastal') await page.screenshot({ path: path.join(output, 'offline-768-en.png'), fullPage: true });
    await context.close();
  }
  // One localized recovery state, with the normal application error component.
  const context = await browser.newContext({ baseURL, storageState: auth, viewport: { width: 320, height: 900 }, ignoreHTTPSErrors: true });
  await context.addInitScript(() => localStorage.setItem('sensei:locale:v1', 'ru'));
  const page = await context.newPage();
  await page.route('**/api/v1/learning/topics/' + values.concept.id, route => route.fulfill({ status: 503, contentType: 'application/problem+json', body: JSON.stringify({ title: 'The server is unavailable. Try again.', code: 'unavailable' }) }));
  await page.goto('/learn/topics/' + values.concept.id);
  await page.getByRole('heading', { name: 'Не удалось загрузить тему' }).waitFor();
  await page.screenshot({ path: path.join(output, 'topic-error-320-ru.png'), fullPage: true });
  await context.close();
  await api.close(); await browser.close();
  fs.writeFileSync(path.join(output, 'inspection.json'), JSON.stringify({ catalogueTopics: topics.length, materialsChecked: readings.length, results, errors }, null, 2));
  assert(errors.length === 0, 'Browser/API errors: ' + errors.join('; '));
  console.log(`Inspected ${results.length} route/viewport/locale/theme cases; ${readings.length} materials; no overflow or browser/API errors.`);
})().catch(error => { console.error(error.message); process.exit(1); });
