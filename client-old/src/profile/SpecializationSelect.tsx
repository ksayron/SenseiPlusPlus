import { useEffect, useId, useRef, useState } from 'react'
import { t } from '../i18n'
import { specializationLabel } from './specializations'

export function SpecializationSelect({ value, options, onChange }: { value: string; options: string[]; onChange: (value: string) => void }) {
  const id = useId()
  const list = useRef<HTMLUListElement>(null)
  const [query, setQuery] = useState('')
  const [open, setOpen] = useState(false)
  const [active, setActive] = useState(0)
  const filtered = ['', ...options].filter(option => `${specializationLabel(option)} ${option}`.toLocaleLowerCase().includes(query.toLocaleLowerCase()))
  useEffect(() => { if (open) list.current?.querySelector('[data-active=true]')?.scrollIntoView({ block: 'nearest' }) }, [active, open])
  function choose(option: string) { onChange(option); setOpen(false); setQuery(''); setActive(0) }
  return <div className="specialization-select" onBlur={event => { if (!event.currentTarget.contains(event.relatedTarget)) { setOpen(false); setQuery('') } }}>
    <label htmlFor={id}>{t('Specialization')}</label>
    <input id={id} role="combobox" aria-autocomplete="list" aria-expanded={open} aria-controls={`${id}-options`}
      aria-activedescendant={open && filtered.length ? `${id}-option-${active}` : undefined}
      value={open ? query : specializationLabel(value)} placeholder={t('Search specializations')}
      onClick={() => { setOpen(true); setActive(0) }}
      onFocus={() => { setOpen(true); setActive(0) }} onChange={event => { setQuery(event.target.value); setOpen(true); setActive(0) }}
      onKeyDown={event => {
        if (event.key === 'ArrowDown' || event.key === 'ArrowUp') { event.preventDefault(); setOpen(true); setActive(i => Math.max(0, Math.min(filtered.length - 1, i + (event.key === 'ArrowDown' ? 1 : -1)))) }
        if (event.key === 'Enter' && open) { event.preventDefault(); if (filtered[active] !== undefined) choose(filtered[active]) }
        if (event.key === 'Escape') { event.preventDefault(); event.stopPropagation(); setOpen(false); setQuery('') }
      }} />
    {open && <ul ref={list} id={`${id}-options`} role="listbox" aria-label={t('Specialization')}>
      {filtered.map((option, index) => <li key={option} id={`${id}-option-${index}`} role="option" aria-selected={value === option}
        data-active={active === index} onClick={() => choose(option)} onPointerDown={event => { event.preventDefault(); choose(option) }} onPointerMove={() => setActive(index)}>
        {option ? specializationLabel(option) : t('Not specified')}
      </li>)}
      {!filtered.length && <li role="presentation">{t('No specializations found')}</li>}
    </ul>}
  </div>
}
