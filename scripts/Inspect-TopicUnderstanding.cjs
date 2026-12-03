// Real app navigation with isolated browser-response fixtures for non-zero scores.
// It never inserts assessments or changes the database.
const path = require('node:path');
const fs = require('node:fs');
const { randomUUID } = require('node:crypto');
const root = path.resolve(__dirname, '..');
const { chromium } = require(path.join(root, 'client/node_modules/@playwright/test'));
const baseURL = process.argv[2] || 'http://localhost:5173';
const output = path.join(root, 'docs/ui/topic-understanding-2026-12-03');
const assert = (value, message) => { if (!value) throw new Error(message); };

(async () => {
  fs.mkdirSync(output, { recursive: true });
  const browser = await chromium.launch({ channel: 'msedge' });
  try {
    // Browser-only fixtures use the current authored catalogue. No registration,
    // synthetic assessment or other write is performed in the live database.
    const nodes = JSON.parse(fs.readFileSync(path.join(root, 'backend/src/Modules/Learning/Sensei.Modules.Learning.Application/Content/Reading/catalog.json'), 'utf8'));
    const ids = new Map(nodes.map(node => [node.key, randomUUID()]));
    const topics = nodes.map(node => ({ concept: { ...node, id: ids.get(node.key) }, materialVersions: node.kind === 'concept' ? [randomUUID(), randomUUID()] : [], availableFamilies: 0, relations: [] }));
    for (const node of nodes) if (node.parent) {
      const relation = { sourceId: ids.get(node.key), targetId: ids.get(node.parent), kind: 'PartOf' };
      for (const topic of topics) if ([relation.sourceId, relation.targetId].includes(topic.concept.id)) topic.relations.push(relation);
    }
    const account = { id: randomUUID(), displayName: 'UI fixture', email: 'ui-fixture@example.test', uiLocale: 'en', answerLanguage: 'en', timeZone: 'UTC', createdAt: '2026-12-03T00:00:00Z' };
    const profile = { account, focus: { specialization: '', stack: '' }, statistics: { assessedTopics: 0, totalTopics: 40, codeChecks: 0 }, topics: topics.map(topic => ({ id: topic.concept.id, key: topic.concept.key, name: topic.concept.name, estimate: null, codeChecks: 0, learningFamilies: 0 })), recentChanges: [], updatedAt: '2026-12-03T00:00:00Z' };
    const routes = async context => context.route('**/api/v1/**', route => {
      const endpoint = new URL(route.request().url()).pathname;
      if (route.request().method() !== 'GET') return route.fulfill({ status: 409, json: { title: 'Read-only browser fixture' } });
      if (endpoint === '/api/v1/auth/me') return route.fulfill({ json: account });
      if (endpoint === '/api/v1/profile') return route.fulfill({ json: profile });
      if (endpoint === '/api/v1/learning/topics') return route.fulfill({ json: { items: topics, nextCursor: null } });
      if (endpoint.startsWith('/api/v1/learning/topics/')) return route.fulfill({ json: topics.find(topic => topic.concept.id === endpoint.split('/').at(-1)) });
      if (endpoint.startsWith('/api/v1/evidence/knowledge/')) return route.fulfill({ json: { conceptId: endpoint.split('/').at(-1), familyCount: 0, assistedCount: 0, selfReviewCount: 0, qualifyingFamilies: 0, qualifyingSessions: 0, correctness: null, observationIds: [], nextPositiveReviewAt: null } });
      return route.fulfill({ json: { items: [], nextCursor: null } });
    });
    const find = key => topics.find(topic => topic.concept.key === key);
    const section = find('csharp-02-basics');
    const variables = find('csharp-02-01-variables');
    const expressions = find('csharp-02-02-expressions');
    const conditions = find('csharp-02-03-conditions');
    const children = topics.filter(topic => topic.relations.some(r => r.kind === 'PartOf' && r.sourceId === topic.concept.id && r.targetId === section.concept.id));
    const scores = new Map([[variables.concept.id, .75], [expressions.concept.id, .25], [conditions.concept.id, 1]]);
    const fixture = { ...profile, topics: profile.topics.map(topic => ({ ...topic, estimate: scores.get(topic.id) ?? null })) };
    const expectedSection = 2 / children.length;
    const results = [];
    for (const width of [1440, 320]) for (const locale of ['ru', 'en']) for (const theme of ['coastal', 'coastal-night']) {
      const context = await browser.newContext({ baseURL, ignoreHTTPSErrors: true, viewport: { width, height: 1000 } });
      await routes(context);
      await context.addInitScript(({ locale, theme }) => {
        localStorage.setItem('sensei:locale:v1', locale); localStorage.setItem('sensei:appearance:v1', theme);
      }, { locale, theme });
      const page = await context.newPage(); const errors = [];
      page.on('pageerror', error => errors.push(error.message));
      await page.route('**/api/v1/profile', route => route.fulfill({ status: 200, json: fixture }));
      await page.goto('/learn/topics/'+section.concept.id);
      const meters = page.locator('.reading-list meter');
      await meters.first().waitFor();
      assert(await meters.count() === children.length, 'A topic is missing a percentage/bar');
      const mean = Number(await page.locator('.reading-topic-title meter').getAttribute('value'));
      assert(Math.abs(mean-expectedSection)<1e-8, 'Parent mean excludes zero-score children');
      const untouched = page.locator('.reading-list li').filter({ has: page.locator('a[href="/learn/topics/'+find('csharp-02-05-arrays').concept.id+'"]') });
      assert(Number(await untouched.locator('meter').getAttribute('value')) === 0, 'Unworked topic is not zero');
      assert((await untouched.locator('.reading-understanding-value').innerText()).includes('0'), 'Zero percentage is hidden');
      assert(!await page.evaluate(() => document.documentElement.scrollWidth > innerWidth+1), 'Section overflows viewport');
      await page.screenshot({ path: path.join(output, `section-${width}-${locale}-${theme}.png`), fullPage: true });
      await page.goto('/learn/topics?search=csharp-02-basics');
      await page.locator('.reading-list meter').waitFor();
      assert(await page.locator('.reading-list li').count() === 1, 'Search does not isolate the section');
      assert(Math.abs(Number(await page.locator('.reading-list meter').getAttribute('value'))-expectedSection)<1e-8, 'Search changed the aggregate');
      await page.locator('.reading-search input').fill('ссылочные');
      await page.locator('.reading-list a[href="/learn/topics/'+find('csharp-03-03-values').concept.id+'"]').waitFor();
      await page.goto('/profile');
      await page.locator('.profile-library-link').waitFor();
      assert(await page.locator('.profile-topic-list, .profile-next').count() === 0, 'Profile still duplicates topics or advice');
      assert(!await page.evaluate(() => document.documentElement.scrollWidth > innerWidth+1), 'Profile overflows viewport');
      if (width === 320 && locale === 'ru' && theme === 'coastal') await page.screenshot({ path: path.join(output, 'profile-320-ru.png'), fullPage: true });
      assert(errors.length === 0, errors.join('\n'));
      results.push({ width, locale, theme, mean: expectedSection, untouched: 0, searchStable: true });
      await context.close();
    }
    const failure = await browser.newContext({ baseURL, ignoreHTTPSErrors: true, viewport: { width: 320, height: 1000 } });
    await routes(failure);
    const page = await failure.newPage();
    await page.route('**/api/v1/profile', route => route.fulfill({ status: 503, json: { title: 'Temporarily unavailable', status: 503 } }));
    await page.goto('/learn/topics/'+section.concept.id);
    await page.locator('.reading-estimate-error').waitFor();
    assert(await page.locator('.reading-list li').count() === children.length, 'Estimate failure hid reading navigation');
    assert(await page.locator('.reading-list meter').count() === 0, 'Failed estimates are presented as real zeroes');
    await page.unroute('**/api/v1/profile');
    await page.locator('.reading-estimate-error button').click();
    await page.locator('.reading-list meter').first().waitFor();
    await failure.close();
    fs.writeFileSync(path.join(output, 'inspection.json'), JSON.stringify({ scoreSource: 'Browser-only fixtures matching the existing profile API contract', positiveScores: 'Synthetic responses; no registration or database changes', cases: results, errorRecovery: true }, null, 2)+'\n');
    console.log(`PASS: ${results.length} responsive/locale/theme cases; zero scores, parent means, bilingual search, profile navigation and error recovery`);
  } finally { await browser.close(); }
})().catch(error => { console.error(error.stack); process.exitCode = 1; });
