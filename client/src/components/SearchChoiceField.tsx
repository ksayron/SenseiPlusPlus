import { useId, useState } from 'react'
import { t } from '../i18n'
import { Combobox, ComboboxContent, ComboboxEmpty, ComboboxInput, ComboboxItem, ComboboxList } from './ui/combobox'

type Choice = { label: string; value: string; search?: string }

export default function SearchChoiceField({ label, options, value, onChange, onSearch, placeholder, empty, disabled, className }: {
  label: string; options: Choice[]; value: Choice | null; onChange: (id: string) => void; onSearch?: () => void
  placeholder: string; empty: string; disabled?: boolean; className: string
}) {
  const id = useId()
  // The employee picker clears the previous id as soon as a new search starts.
  // Keep the typed query separate so clearing the selection never erases it.
  const [query, setQuery] = useState<string | null>(null)
  return <div className={className}>
    <label htmlFor={id}>{label}</label>
    <Combobox<Choice> autoHighlight items={options} value={value} disabled={disabled}
      isItemEqualToValue={(a,b) => a.value === b.value}
      filter={(item, query) => (item.label + ' ' + (item.search ?? '')).toLocaleLowerCase().includes(query.trim().toLocaleLowerCase())}
      inputValue={onSearch ? query ?? value?.label ?? '' : undefined}
      onOpenChange={open => { if (!open) setQuery(null) }}
      onInputValueChange={(text, details) => {
        if (onSearch && details.reason === 'input-change') { setQuery(text); onSearch() }
      }}
      onValueChange={option => { if (option) { setQuery(null); onChange(option.value) } }}>
      <ComboboxInput id={id}
        onKeyDown={event => {
          // A query is not consent to submit the enclosing form.
          if (event.key === 'Enter' && !event.nativeEvent.isComposing && !event.currentTarget.getAttribute('aria-activedescendant')) event.preventDefault()
        }}
        placeholder={placeholder} disabled={disabled} triggerLabel={t('Show options for {label}', { label })} />
      <ComboboxContent>
        <ComboboxEmpty>{empty}</ComboboxEmpty>
        <ComboboxList aria-label={label}>{(item: Choice) =>
          <ComboboxItem key={item.value} value={item}>{item.label}</ComboboxItem>}
        </ComboboxList>
      </ComboboxContent>
    </Combobox>
  </div>
}
