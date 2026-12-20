import test from 'node:test'
import assert from 'node:assert/strict'
import { aiSites, tools, classify } from './classifier.mjs'
const make = (url, props = {}) => ({ windowId: 1, active: true, id: 2, url, ...props })
const read = t => classify(t, 1, 3, tools)
test('background agents never flag, including hidden tabs, unfocused windows and updates', () => {
  for (const url of [...aiSites, ...tools, undefined, 'about:blank']) {
    for (const status of ['loading', 'complete']) {
      assert.equal(read(make(url, { active: false, status })), 'ignore')
      assert.equal(read(make(url, { windowId: 2, status })), 'ignore')
      assert.equal(classify(make(url, {status}), -1, 3, tools), 'ignore')
    }
  }
})
test('same window distinguishes bound review, AI, corporate call and other tabs', () => {
  assert.equal(read(make(undefined, {id: 3})), 'review')
  for (const origin of tools) {
    assert.equal(read(make(origin + '/call?meeting=123')), 'allowed')
    assert.equal(classify(make(origin), 1, 3, []), 'switch')
    assert.equal(read(make(origin + '.invalid')), 'switch')
  }
  for (const origin of aiSites) {
    assert.equal(read(make(origin)), 'ai')
    assert.equal(read(make(origin + '.invalid')), 'switch')
    assert.equal(read(make('http:' + origin.slice(6))), 'switch')
    assert.equal(read(make(origin + ':8000')), 'switch')
    assert.equal(read(make(origin, {status:'loading'})), 'gap')
  }
})
test('unknown, insecure and stale identities do not count as AI', () => {
  for (const url of ['https://help.test/?next=https://chatgpt.com','http://user@chatgpt.com', 'chrome://settings', undefined, 'not a URL'])
    assert.notEqual(read(make(url)), 'ai')
  assert.equal(read(make(aiSites[0], {incognito: true})), 'gap')
  assert.equal(read(make(aiSites[0], {pendingUrl: tools[0]})), 'gap')
})
