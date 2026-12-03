const coastal = {
  background: '#ffffff', foreground: '#33454e', card: '#ffffff', primary: '#1cb0f6',
  'primary-foreground': '#07364d', secondary: '#f1f4f5', 'secondary-foreground': '#465c67',
  muted: '#f7f9fa', 'muted-foreground': '#62747e', accent: '#ddf4ff', destructive: '#b52b36',
  border: '#e2e8eb', input: '#83949d', ring: '#007dab',
  sidebar: '#ffffff', 'sidebar-foreground': '#465c67', 'sidebar-muted': '#62747e', 'sidebar-accent': '#007dab',
  guidance: '#fff5cf', 'guidance-foreground': '#795000',
  'attention-surface': '#fff1dd', 'attention-foreground': '#8c4b08',
  'success-surface': '#e7f6d4', 'success-foreground': '#38631a',
  'error-surface': '#ffe5e6', 'error-foreground': '#b52b36',
}

const coastalNight = {
  ...coastal, background: '#14252e', foreground: '#edf5f7', card: '#1b303b', primary: '#35baf6',
  'primary-foreground': '#092f43', secondary: '#283e49', 'secondary-foreground': '#d5e7ee',
  muted: '#203641', 'muted-foreground': '#b2c6ce', accent: '#163f53', destructive: '#ffb1b9',
  border: '#3c535e', input: '#879fa9', ring: '#65ceff',
  sidebar: '#14252e', 'sidebar-foreground': '#edf5f7', 'sidebar-muted': '#b2c6ce', 'sidebar-accent': '#65ceff',
  guidance: '#463c1b', 'guidance-foreground': '#ffe18a',
  'attention-surface': '#49351f', 'attention-foreground': '#ffd29a',
  'success-surface': '#283e21', 'success-foreground': '#b5e582',
  'error-surface': '#482c34', 'error-foreground': '#ffc0c6',
}

export const themes = [
  { id: 'coastal', name: 'Sky', description: 'Bright sky blue, cheerful learning, and a white canvas.', dark: false, primaryHover: '#40bdf7', tokens: coastal },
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
  { id: 'coastal-night', name: 'Sky Night', description: 'Deep teal with bright sky blue and colorful feedback.', dark: true, primaryHover: '#65ceff', tokens: coastalNight },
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
  root.style.setProperty('--control-border', theme.dark ? theme.tokens.input : theme.tokens.ring)
  root.style.setProperty('--code-surface', '#142b3d')
  root.style.setProperty('--code-foreground', '#edf8ff')
  root.style.setProperty('--overlay', `color-mix(in srgb, ${theme.tokens.sidebar} 65%, transparent)`)
  root.style.setProperty('--shadow-overlay', `0 24px 80px color-mix(in srgb, ${theme.tokens.sidebar} 30%, transparent)`)
  document.querySelector('meta[name="theme-color"]')?.setAttribute('content', theme.tokens.sidebar)
}

export function persistTheme(id: ThemeId) {
  try { localStorage.setItem(storageKey, id) } catch { /* Theme still works for this visit. */ }
}
