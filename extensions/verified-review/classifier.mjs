export const aiSites = ['https://chatgpt.com', 'https://claude.ai', 'https://gemini.google.com', 'https://copilot.microsoft.com']
export const tools = ['https://teams.microsoft.com', 'https://teams.cloud.microsoft', 'https://app.slack.com', 'https://meet.google.com']

export function classify(tab, focusedWindow, owner, approved) {
  if (!tab || !tab.active || tab.windowId !== focusedWindow || focusedWindow < 0) return 'ignore'
  if (owner === tab.id) return 'review'
  if (tab.incognito || tab.pendingUrl || tab.status === 'loading') return 'gap'
  // Chrome withholds the URL outside declared host permissions. A different
  // focused tab is still identifiable, but its destination is never guessed.
  if (!tab.url) return 'switch'
  try {
    const url = new URL(tab.url)
    if (url.username || url.password) return 'gap'
    if (aiSites.includes(url.origin)) return 'ai'
    if (tools.includes(url.origin) && approved.includes(url.origin)) return 'allowed'
    return 'switch'
  } catch { return 'gap' }
}
