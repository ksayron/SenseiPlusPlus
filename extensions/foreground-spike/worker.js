import { catalog } from './catalog.js';
import { snapshotForRequest } from './classifier.mjs';

let port = null, revision = 0, sequence = 0;
function badge(text, message) {
  chrome.action.setBadgeText({ text });
  chrome.action.setTitle({ title: chrome.i18n.getMessage(message) });
}
function changed() {
  revision++;
  try { port?.postMessage({ type: 'dirty' }); } catch { /* Disconnect handles availability. */ }
}
function connect() {
  if (port) { changed(); return; }
  const current = chrome.runtime.connectNative('com.sensei.foreground_spike');
  port = current; sequence = 0;
  badge('OFF', 'connected');
  current.onMessage.addListener(async request => {
    if (request.type !== 'sample' || typeof request.nonce !== 'string' || request.nonce.length !== 32 ||
      typeof request.epoch !== 'string' || request.epoch.length !== 32) return;
    try {
      // Stopped means no window/tab identity reads, even in memory. Only permission
      // readiness is checked until the visible native tool starts a segment.
      const snapshot = await snapshotForRequest(chrome, catalog, () => revision, request.active === true);
      if (port !== current) return;
      current.postMessage({ type: 'snapshot', epoch: request.epoch, nonce: request.nonce, sequence: ++sequence, ...snapshot });
      badge(request.active ? 'ON' : 'OFF', request.active ? 'running' : 'connected');
    } catch {
      // No guessed identity or last-focused-tab fallback after an async focus race.
      if (port === current) changed();
    }
  });
  current.onDisconnect.addListener(() => {
    void chrome.runtime.lastError;
    if (port === current) { port = null; badge('OFF', 'disconnected'); }
  });
}
chrome.tabs.onActivated.addListener(changed);
chrome.tabs.onUpdated.addListener((_id, change) => { if ('url' in change || 'status' in change) changed(); });
chrome.tabs.onRemoved.addListener(changed);
chrome.windows.onFocusChanged.addListener(changed);
chrome.permissions.onAdded.addListener(changed);
chrome.permissions.onRemoved.addListener(changed);
chrome.action.onClicked.addListener(connect);
chrome.runtime.onInstalled.addListener(connect);
chrome.runtime.onStartup.addListener(connect);
connect();
