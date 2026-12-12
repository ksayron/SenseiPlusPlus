import { applyTheme } from './palettes'

export type Appearance = 'coastal' | 'coastal-night'
export const appearanceStorageKey = 'sensei:appearance:v1'

export function loadAppearance(): Appearance {
  try {
    return localStorage.getItem(appearanceStorageKey) === 'coastal' ? 'coastal' : 'coastal-night'
  } catch { return 'coastal-night' }
}

export function setAppearance(appearance: Appearance) {
  applyTheme(appearance)
  try { localStorage.setItem(appearanceStorageKey, appearance) } catch { /* Applied for this visit. */ }
}
