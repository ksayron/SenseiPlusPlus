import { useEffect, useRef, type KeyboardEvent, type ReactNode } from 'react'
import { Button } from '../../client/src/components/ui/button'
import { useAdminText } from './i18n'
import type { Usage } from './contracts'
export { Button }
export function TabList({ label, children }: { label: string; children: ReactNode }) {
  function navigate(event: KeyboardEvent<HTMLDivElement>) {
    if (!['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(event.key)) return
    const tabs = Array.from(event.currentTarget.querySelectorAll<HTMLButtonElement>('[role=tab]'))
    const current = tabs.indexOf(document.activeElement as HTMLButtonElement)
    if (current < 0 || !tabs.length) return
    event.preventDefault()
    const index = event.key === 'Home' ? 0 : event.key === 'End' ? tabs.length - 1 : (current + (event.key === 'ArrowRight' ? 1 : -1) + tabs.length) % tabs.length
    tabs[index].focus(); tabs[index].click()
  }
  return <div className="admin-tabs" role="tablist" aria-label={label} onKeyDown={navigate}>{children}</div>
}
export function PageHeading({ title, children, action }: { title: string; children?: ReactNode; action?: ReactNode }) {
  const ref = useRef<HTMLHeadingElement>(null)
  useEffect(() => { document.title = `${title} · Sensei++` }, [title])
  useEffect(() => { ref.current?.focus({ preventScroll: true }) }, [])
  return <header className="admin-page-heading"><div><h1 ref={ref} tabIndex={-1}>{title}</h1>{children && <p>{children}</p>}</div>{action}</header>
}
export function Field({ label, children, hint }: { label: string; children: ReactNode; hint?: string }) {
  return <label className="field"><span>{label}</span>{children}{hint && <small>{hint}</small>}</label>
}
export function ErrorNotice({ message, retry }: { message: string; retry?: () => void }) {
  const t = useAdminText()
  return message ? <div className="admin-notice admin-error" role="alert"><p>{t(message)}</p>{retry && <Button variant="secondary" onClick={retry}>{t('Retry')}</Button>}</div> : null
}
export function Loading() { const t = useAdminText(); return <div className="admin-loading" role="status" aria-live="polite"><span>{t('Loading…')}</span><div /><div /><div /></div> }
export function Empty({ children }: { children: ReactNode }) { return <p className="admin-empty">{children}</p> }
export function UsagePanel({ usage }: { usage: Usage }) {
  const t = useAdminText()
  return <section className="admin-usage" aria-label={t('Content usage')}><h3>{t('Content usage')}</h3><dl className="admin-counts">
    <div><dt>{t('Topics')}</dt><dd>{usage.topics.map(x => x.name).join(', ')}</dd></div>
    <div><dt>{t('Materials')}</dt><dd>{usage.materials}</dd></div><div><dt>{t('Exercises')}</dt><dd>{usage.exercises}</dd></div><div><dt>{t('Sessions')}</dt><dd>{usage.sessions}</dd></div>
    {usage.relatedTopics.length > 0 && <div><dt>{t('Related topics')}</dt><dd>{usage.relatedTopics.map(x => x.name).join(', ')}</dd></div>}</dl></section>
}
