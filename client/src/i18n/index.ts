import { useSyncExternalStore } from 'react'
import ru from './ru.json'
import en from './en.json'

export type Locale = 'en' | 'ru'
export const localeStorageKey = 'sensei:locale:v1'
const translations: Record<string, string> = ru
const english: Record<string, string> = en
const sourceMessages = new Map(
  [...Object.entries(translations), ...Object.entries(english)].map(([source, translated]) => [translated, source]),
)
const listeners = new Set<() => void>()

export function resolveLocale(saved: string | null, languages: readonly string[]): Locale {
  if (saved === 'en' || saved === 'ru') return saved
  // English is the fallback for languages without an interface translation.
  return languages[0]?.toLowerCase().split('-')[0] === 'ru' ? 'ru' : 'en'
}

function loadLocale(): Locale {
  let saved: string | null = null
  try { saved = localStorage.getItem(localeStorageKey) } catch { /* Use browser preference. */ }
  return resolveLocale(saved, typeof navigator === 'undefined' ? [] : navigator.languages)
}

let locale = loadLocale()
export const getLocale = () => locale
export const intlLocale = () => locale === 'ru' ? 'ru-RU' : 'en-US'
function applyLocale(next: Locale) {
  locale = next
  if (typeof document !== 'undefined') document.documentElement.lang = next
  listeners.forEach(listener => listener())
}
applyLocale(locale)

export function setLocale(next: Locale) {
  try { localStorage.setItem(localeStorageKey, next) } catch { /* Keep the choice for this visit. */ }
  applyLocale(next)
}

if (typeof window !== 'undefined') window.addEventListener('storage', event => {
  if (event.key === localeStorageKey || event.key === null) applyLocale(loadLocale())
})

export function useLocale() {
  return useSyncExternalStore(listener => { listeners.add(listener); return () => { listeners.delete(listener) } }, getLocale, () => 'en' as const)
}

/** Translate authored interface copy only. Never pass user content or protocol values to this function before sending them. */
export function t(source: string | null | undefined, values?: Record<string, string | number | undefined>): string {
  if (!source) return ''
  const trimmed = source.trim()
  // A few existing asynchronous flows store displayed catalog messages in state.
  // Resolve those back to their source so switching languages also updates saved notices.
  const key = Object.hasOwn(translations, trimmed) ? trimmed : sourceMessages.get(trimmed) ?? trimmed
  const translated = locale === 'ru' ? translations[key] ?? english[key] ?? key : english[key] ?? key
  const message = source.replace(trimmed, () => translated)
  return values ? message.replace(/\{(\w+)\}/g, (token, name: string) => values[name] === undefined ? token : String(values[name])) : message
}

/** Keep existing message catalogs reactive, including nested assessment states. */
export function localized<T extends object>(catalog: T): T {
  return new Proxy(catalog, {
    get(target, key, receiver) {
      const value: unknown = Reflect.get(target, key, receiver)
      if (typeof value === 'string') return t(value)
      if (value && typeof value === 'object') return localized(value)
      return value
    },
  })
}

export function plural(count: number, one: string, few: string, many: string, english: string): string {
  if (locale !== 'ru') return english
  const rule = new Intl.PluralRules('ru').select(count)
  return `${count} ${rule === 'one' ? one : rule === 'few' ? few : many}`
}

export const dateTime = (value: string, options?: Intl.DateTimeFormatOptions) => new Date(value).toLocaleString(intlLocale(), options)
export const date = (value: string, options?: Intl.DateTimeFormatOptions) => new Date(value).toLocaleDateString(intlLocale(), options)
export const number = (value: number, options?: Intl.NumberFormatOptions) => new Intl.NumberFormat(intlLocale(), options).format(value)
