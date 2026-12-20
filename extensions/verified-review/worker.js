import { classify, aiSites, tools } from './classifier.mjs'

let current, revision = 0
function stop(session) {
  if (!session || current !== session) return
  clearTimeout(session.timeout)
  current = undefined
  revision++
  chrome.action.setBadgeText({ text: '' })
}
function renew(session) {
  clearTimeout(session.timeout)
  session.timeout = setTimeout(() => stop(session), 4500)
}
function emit(session, kind) {
  if (session !== current || kind === 'ignore') return
  try { session.port.postMessage({ segment: session.id, kind }) } catch { stop(session) }
}
async function sample() {
  const session = current
  if (!session) return
  const sampleId = ++revision
  try {
    const win = await chrome.windows.getLastFocused()
    if (session !== current) return
    if (!win.focused) { emit(session, 'away'); return }
    const [tab] = await chrome.tabs.query({ active: true, windowId: win.id })
    const check = await chrome.windows.getLastFocused()
    if (current !== session || sampleId !== revision || !check.focused || check.id !== win.id) return
    emit(session, classify(tab, win.id, session.tab, session.exceptions))
  } catch { emit(session, 'gap') }
}
chrome.tabs.onActivated.addListener(sample)
chrome.tabs.onUpdated.addListener((_id, change, tab) => {
  if (tab.active && ('url' in change || 'status' in change)) sample()
})
chrome.windows.onFocusChanged.addListener(sample)
chrome.permissions.onRemoved.addListener(() => { if (current) { emit(current, 'gap'); stop(current) } })
chrome.runtime.onConnect.addListener(port => {
  if (port.name !== 'review' || !port.sender.tab || port.sender.frameId !== 0 ||
      !port.sender.url.startsWith('http://127.0.0.1:')) return
  port.onDisconnect.addListener(() => { if (current?.port === port) stop(current) })
  port.onMessage.addListener(async ({ action, segment, exceptions }) => {
    if (action === 'probe' || action === 'start') {
      const ready = (await chrome.runtime.getPlatformInfo()).os === 'win' && !port.sender.tab.incognito && await chrome.permissions.contains({
        origins: [...aiSites, ...tools].map(origin => origin + '/*')
      })
      if (!ready || current && current.port !== port) {
        port.postMessage({ segment, kind: 'unavailable' })
        return
      }
      if (action === 'probe') { port.postMessage({ segment, kind: 'ready' }); return }
      stop(current)
      current = { port, id: segment, tab: port.sender.tab.id, exceptions: exceptions ?? [] }
      chrome.action.setBadgeText({ text: 'ON' })
      renew(current)
      sample()
    } else if (current?.port === port && current.id === segment) {
      if (action === 'stop') stop(current)
      else if (action === 'beat') { renew(current); sample() }
    }
  })
})
