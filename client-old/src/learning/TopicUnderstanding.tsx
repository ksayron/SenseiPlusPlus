import { useEffect, type ReactNode } from 'react'
import { useLocation } from 'react-router-dom'
import { request } from '../api'
import { Button } from '../components/ui/button'
import { number, t, useLocale } from '../i18n'
import { useLoad } from './useLoad'
import { UnderstandingContext, useUnderstanding, type TopicEstimate } from './understanding'

export function TopicUnderstandingProvider({ children }: { children: ReactNode }) {
  const location = useLocation()
  const state = useLoad(() => request<{ topics: TopicEstimate[] }>('/api/v1/profile', undefined, true), location.pathname)
  const reload = state.reload
  useEffect(() => {
    const refresh = () => { if (!document.hidden) reload() }
    window.addEventListener('focus', refresh)
    const timer = window.setInterval(refresh, 15000)
    return () => { window.removeEventListener('focus', refresh); window.clearInterval(timer) }
    // Reload uses a functional state update; the first closure remains valid.
  }, [])
  return <UnderstandingContext value={{ estimates: state.data?.topics, error: state.error, reload }}>{children}</UnderstandingContext>
}

export function UnderstandingStatus() {
  useLocale()
  const { error, reload } = useUnderstanding()
  return error ? <div className="reading-estimate-error" role="status">
    <span>{t('Topic estimates are unavailable.')}</span><Button variant="ghost" onClick={reload}>{t('Try again')}</Button>
  </div> : null
}

export function UnderstandingMeter({ topic, value }: { topic: string; value?: number }) {
  useLocale()
  const label = t('Understanding of {topic}', { topic })
  const percent = value === undefined ? '—' : number(value, { style: 'percent', maximumFractionDigits: 0 })
  return <div className="reading-understanding" aria-busy={value === undefined}>
    <span className="reading-understanding-value" aria-label={`${label}: ${percent}`}>{percent}</span>
    {value !== undefined ? <meter min={0} max={1} value={value} aria-label={label} aria-valuetext={percent} />
      : <span className="reading-understanding-track" aria-hidden="true" />}
  </div>
}
