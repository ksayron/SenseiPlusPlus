import { Languages } from 'lucide-react'
import { setLocale, t, useLocale, type Locale } from './index'
import './language.css'

export function LanguagePicker() {
  const locale = useLocale()
  return <label className="language-picker">
    <Languages size={17} aria-hidden="true" />
    <span className="sr-only">{t('Interface language')}</span>
    <select value={locale} onChange={event => setLocale(event.target.value as Locale)}>
      <option value="en" lang="en">English</option>
      <option value="ru" lang="ru">Русский</option>
    </select>
  </label>
}
