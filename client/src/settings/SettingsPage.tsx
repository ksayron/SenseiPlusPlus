import { useEffect, useRef } from 'react'
import { useLocation } from 'react-router-dom'
import { ConnectionsPage } from '../agent/AgentPages'
import { t, useLocale } from '../i18n'
import { OfflinePage, OfflineStatus } from '../offline/OfflinePage'
import './settings.css'

export function SettingsPage() {
  useLocale()
  const { hash } = useLocation()
  const accessibility = useRef<HTMLElement>(null)
  useEffect(() => {
    if (hash === '#accessability') accessibility.current?.scrollIntoView()
  }, [hash])
  return <div className="settings-page">
    <ConnectionsPage embedded />
    <section id="accessability" ref={accessibility} className="learning settings-accessibility" aria-labelledby="accessability-title">
      <h2 id="accessability-title">{t('Accessability')}</h2>
      <OfflineStatus />
      <OfflinePage embedded />
    </section>
  </div>
}
