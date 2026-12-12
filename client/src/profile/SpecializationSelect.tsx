import { t, useLocale } from '../i18n'
import { SearchChoice } from '../components/SearchChoice'
import { specializationLabel } from './specializations'

export function SpecializationSelect({ value, options, onChange, disabled }: {
  value: string; options: string[]; onChange: (value: string) => void; disabled?: boolean
}) {
  useLocale()
  const choices = ['', ...options.filter(Boolean)].map(id => ({
    value: id, label: id ? specializationLabel(id) : t('Not specified'), search: id,
  }))
  return <SearchChoice className="specialization-select" label={t('Specialization')} disabled={disabled}
    options={choices} value={choices.find(option => option.value === value) ?? { label: specializationLabel(value), value }}
    onChange={onChange} placeholder={t('Search specializations')} empty={t('No specializations found')} />
}
