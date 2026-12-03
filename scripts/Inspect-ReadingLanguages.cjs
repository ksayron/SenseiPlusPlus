// Bounded bilingual reading inspection against the isolated preview host.
const path = require('node:path');
const fs = require('node:fs');
const root = path.resolve(__dirname, '..');
const { chromium } = require(path.join(root, 'client/node_modules/@playwright/test'));
const output = path.join(root, 'docs/ui/reading-library-2026-12-02/bilingual');
const baseURL = 'http://localhost:5173';
const assert = (value, message) => { if (!value) throw new Error(message); };

(async () => {
  fs.mkdirSync(output, { recursive: true });
  const browser = await chromium.launch({ channel: 'msedge' });
  try {
    const storageState = path.join(root, '.tmp/learning-refresh/preview-auth.json');
    const api = await browser.newContext({ baseURL, storageState, ignoreHTTPSErrors: true });
    const response = await api.request.get('/api/v1/learning/topics?limit=100');
    assert(response.ok(), 'Preview catalogue unavailable');
    const topics = (await response.json()).items;
    const concepts = topics.filter(topic => topic.materialVersions.length);
    assert(concepts.length === 40, 'Expected 40 reading concepts');
    const materials = new Map();
    for (const topic of concepts) {
      assert(topic.materialVersions.length === 2, 'Expected one current material per language: '+topic.concept.key);
      const versions = [];
      for (const id of topic.materialVersions) {
        const response = await api.request.get('/api/v1/learning/materials/'+id);
        assert(response.ok(), 'Unresolvable material');
        const material = await response.json();
        assert(material.conceptId === topic.concept.id, 'Translation duplicated the concept');
        assert(material.blocks.some(block => block.kind === 'code') && material.blocks.some(block => block.kind === 'link'), 'Missing example/source');
        versions.push(material); materials.set(id, material);
      }
      assert(versions.some(material => material.locale === 'ru') && versions.some(material => material.locale === 'en'), 'Missing locale');
    }
    const topic = topics.find(topic => topic.concept.key === 'csharp-03-03-values');
    const results = [];
    for (const width of [1440, 320]) for (const locale of ['ru', 'en']) for (const theme of ['coastal', 'coastal-night']) {
      const context = await browser.newContext({ baseURL, storageState, ignoreHTTPSErrors: true, viewport: { width, height: 1000 } });
      await context.addInitScript(({ locale, theme }) => {
        localStorage.setItem('sensei:locale:v1', locale); localStorage.setItem('sensei:appearance:v1', theme);
      }, { locale, theme });
      const page = await context.newPage();
      const errors = []; const views = [];
      page.on('pageerror', error => errors.push(error.message));
      page.on('request', request => {
        if (request.method() === 'POST' && request.url().includes('/learning/material-views')) views.push(request.postDataJSON().materialVersionId);
      });
      await page.goto('/learn/topics/'+topic.concept.id);
      const selector = page.locator('.reading-language select');
      await selector.waitFor();
      await page.locator('.material-blocks pre').waitFor();
      assert(await selector.inputValue() === locale, 'Wrong default language');
      assert((await page.locator('.material-blocks').innerText()).includes(locale === 'ru' ? 'При присваивании типа значения' : 'Assignment copies'), 'Wrong material language');
      await page.waitForTimeout(200);
      assert(views.length > 0 && views.every(id => materials.get(id)?.locale === locale), 'Hidden language recorded a view');
      assert(!await page.evaluate(() => document.documentElement.scrollWidth > innerWidth+1), 'Page overflow');
      await page.screenshot({ path: path.join(output, `values-${width}-${locale}-${theme}.png`), fullPage: true });
      const other = locale === 'ru' ? 'en' : 'ru';
      await selector.selectOption(other);
      await page.getByText(other === 'ru' ? 'Ограничения и частые ошибки' : 'Limits and common mistakes', { exact: true }).waitFor();
      assert(await page.locator('.material-blocks').count() === 1, 'Both translations rendered together');
      assert(errors.length === 0, errors.join('\n'));
      results.push({ width, locale, theme, defaultLanguage: locale, switchedTo: other, overflow: false });
      await context.close();
    }
    await api.close();
    fs.writeFileSync(path.join(output, 'inspection.json'), JSON.stringify({ concepts: concepts.length, materials: materials.size, cases: results }, null, 2)+'\n');
    console.log(`PASS: ${concepts.length} shared concepts, ${materials.size} RU/EN materials, ${results.length} desktop/narrow language/theme cases`);
  } finally { await browser.close(); }
})().catch(error => { console.error(error.message); process.exitCode = 1; });
