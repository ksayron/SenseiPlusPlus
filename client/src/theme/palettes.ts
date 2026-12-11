// The preference keys are kept for compatibility with existing web sessions.
const coastal = {
  background: '#f9fafb', foreground: '#20242b', card: '#ffffff', primary: '#2952a3',
  'primary-foreground': '#ffffff', secondary: '#eceef1', 'secondary-foreground': '#363d47',
  muted: '#f3f4f6', 'muted-foreground': '#555e69', accent: '#e9edf5', destructive: '#a32835',
  border: '#d5d9df', input: '#808892', ring: '#2952a3',
  sidebar: '#f3f4f6', 'sidebar-foreground': '#30363d', 'sidebar-muted': '#555e69', 'sidebar-accent': '#2952a3',
  guidance: '#f0f1f3', 'guidance-foreground': '#424a55',
  'attention-surface': '#f9f2e5', 'attention-foreground': '#73500e',
  'success-surface': '#edf4ef', 'success-foreground': '#2b5e3b',
  'error-surface': '#fbefef', 'error-foreground': '#962935',
}
const coastalNight = {
  background: '#16181c', foreground: '#eceef1', card: '#202328', primary: '#a7bff2',
  'primary-foreground': '#15223c', secondary: '#30343b', 'secondary-foreground': '#e0e3e8',
  muted: '#292d33', 'muted-foreground': '#b1b8c2', accent: '#2d3545', destructive: '#f2a4ab',
  border: '#3c424a', input: '#78828f', ring: '#a7bff2',
  sidebar: '#1c1f23', 'sidebar-foreground': '#e4e6eb', 'sidebar-muted': '#b1b8c2', 'sidebar-accent': '#a7bff2',
  guidance: '#2b2e34', 'guidance-foreground': '#ced2d8',
  'attention-surface': '#382f22', 'attention-foreground': '#ebc78f',
  'success-surface': '#24332b', 'success-foreground': '#a4d2b2',
  'error-surface': '#392b2d', 'error-foreground': '#f8afb6',
}

export const themes = [
  { id: 'coastal', name: 'Graphite Light', description: 'Neutral surfaces and a restrained blue accent.', dark: false, primaryHover: '#203f7c', tokens: coastal },
  { id: 'daybreak', name: 'Daybreak', description: 'Warm ivory, navy, and soft coral.', dark: false, tokens: {
    ...coastal, background: '#f7f3ee', foreground: '#303c51', primary: '#ad493a',
    secondary: '#eee7df', 'secondary-foreground': '#4b5567', muted: '#f8f5f1', 'muted-foreground': '#666477',
    accent: '#f1ded6', border: '#e2dbd3', input: '#aaa0a0', ring: '#925446',
    sidebar: '#303c51', 'sidebar-muted': '#d0cccf', 'sidebar-accent': '#f1b4a1',
    guidance: '#fff0df', 'guidance-foreground': '#7a5c3e',
  } },
  { id: 'porcelain', name: 'Porcelain', description: 'Cool white, slate, and clear blue.', dark: false, tokens: {
    ...coastal, background: '#f3f5f8', foreground: '#303c50', primary: '#355faf',
    secondary: '#e7ecf5', 'secondary-foreground': '#405375', muted: '#f6f8fc', 'muted-foreground': '#57657c',
    accent: '#e0e9fa', border: '#dce2eb', input: '#9eaec6', ring: '#416fbf',
    sidebar: '#303c50', 'sidebar-muted': '#c2cfe3', 'sidebar-accent': '#a6c3fa',
    guidance: '#edf1fa', 'guidance-foreground': '#536486',
  } },
  { id: 'coastal-night', name: 'Graphite Dark', description: 'Charcoal surfaces and high-contrast text.', dark: true, primaryHover: '#bfd2fa', tokens: coastalNight },
  { id: 'ember-night', name: 'Ember Night', description: 'Warm charcoal with peach and coral.', dark: true, tokens: {
    ...coastalNight, background: '#242128', foreground: '#f2e8e5', card: '#302d36', primary: '#f0ac96',
    'primary-foreground': '#35251f', secondary: '#403b46', 'secondary-foreground': '#eee1dd',
    muted: '#39353f', 'muted-foreground': '#c6b9be', accent: '#514149', border: '#5b505b', input: '#998390', ring: '#e9b09e',
    sidebar: '#1b1920', 'sidebar-foreground': '#f9efed', 'sidebar-muted': '#cdbfc5', 'sidebar-accent': '#f0ac96',
    guidance: '#443830', 'guidance-foreground': '#edd0b4',
  } },
  { id: 'slate-night', name: 'Slate Night', description: 'Graphite, silver, and soft blue.', dark: true, tokens: {
    ...coastalNight, background: '#1a202a', foreground: '#e6edf7', card: '#252e3d', primary: '#a6c5fb',
    'primary-foreground': '#203047', secondary: '#333f53', 'secondary-foreground': '#dce7f8',
    muted: '#2d384a', 'muted-foreground': '#b8c5dc', accent: '#3c506e', border: '#485973', input: '#8295b2', ring: '#a6c5fb',
    sidebar: '#131923', 'sidebar-foreground': '#edf3ff', 'sidebar-muted': '#bac8de', 'sidebar-accent': '#a6c5fb',
    guidance: '#303e56', 'guidance-foreground': '#c3d5f3',
  } },
] as const

export type ThemeId = typeof themes[number]['id']
const storageKey = 'sensei-ui-demo:color-theme:v1'

export function resolveTheme(stored: string | null): ThemeId {
  if (stored === 'dusk') return 'coastal-night'
  return themes.find((theme) => theme.id === stored)?.id ?? 'coastal'
}

export function loadTheme(): ThemeId {
  try {
    // Preserve the old dark preference; retired light palettes use the new default.
    return resolveTheme(localStorage.getItem(storageKey))
  } catch { return 'coastal' }
}

export function applyTheme(id: ThemeId) {
  const theme = themes.find((entry) => entry.id === id)!
  const root = document.documentElement
  root.dataset.theme = id
  root.classList.toggle('dark', theme.dark)
  root.style.colorScheme = theme.dark ? 'dark' : 'light'
  for (const [role, color] of Object.entries(theme.tokens)) root.style.setProperty(`--${role}`, color)
  // Opaque Coastal hover colors preserve label contrast; other palettes keep the registry treatment.
  root.style.setProperty('--primary-hover', 'primaryHover' in theme ? theme.primaryHover : `color-mix(in oklab, ${theme.tokens.primary} 80%, transparent)`)
  for (const role of ['card-foreground', 'popover-foreground', 'accent-foreground']) root.style.setProperty(`--${role}`, theme.tokens.foreground)
  root.style.setProperty('--popover', theme.tokens.card)
  root.style.setProperty('--control-border', theme.tokens.input)
  root.style.setProperty('--code-surface', '#202328')
  root.style.setProperty('--code-foreground', '#eceef1')
  root.style.setProperty('--overlay', `color-mix(in srgb, ${theme.tokens.sidebar} 65%, transparent)`)
  root.style.setProperty('--shadow-overlay', `0 24px 80px color-mix(in srgb, ${theme.tokens.sidebar} 30%, transparent)`)
  document.querySelector('meta[name="theme-color"]')?.setAttribute('content', theme.tokens.sidebar)
}

export function persistTheme(id: ThemeId) {
  try { localStorage.setItem(storageKey, id) } catch { /* Theme still works for this visit. */ }
}
