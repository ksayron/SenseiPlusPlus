// Isolated content script. Only accept messages from this loopback document.
let port
window.addEventListener('message', e => {
  if (e.source !== window || e.origin !== location.origin || e.data?.scope !== 'sensei-review-v1' ||
      !document.querySelector('[data-sensei-review]')) return
  const { action, segment, exceptions } = e.data
  if (!['probe', 'start', 'beat', 'stop'].includes(action) || typeof segment !== 'string') return
  if (!port) {
    port = chrome.runtime.connect({ name: 'review' })
    port.onMessage.addListener(data => window.postMessage({ scope: 'sensei-observation-v1', ...data }, location.origin))
    port.onDisconnect.addListener(() => { port = undefined })
  }
  port.postMessage({ action, segment, exceptions })
})
