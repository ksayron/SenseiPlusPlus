import { Switch } from '../components/ui/switch'
import { Button } from '../components/ui/button'
import type { Appearance } from '../theme/appearance'
import { enRu } from '../work/ConsoleFeedbackV2'
import { WorkSettingsHub } from './WorkSettingsHub'
import { useAccount } from '../auth/AccountContext'
import { useEffect, useRef } from 'react'
import { useLocation } from 'react-router-dom'
import { ConnectionsPage } from '../agent/AgentPages'
import { setLocale,t, useLocale } from '../i18n'
import { OfflinePage, OfflineStatus } from '../offline/OfflinePage'
import { AccountLinkPanel } from './AccountLinkPanel'
import { KnowledgeAuthorizationPanel } from './WorkKnowledgePanel'
import './settings.css'

export function SettingsPage({appearance,onToggleAppearance}:{appearance:Appearance;onToggleAppearance:()=>void}) {
  const locale=useLocale()
  const general=<section className="settings-general"><h2>{enRu('General','Общие')}</h2><label>{t('Night appearance')} <Switch checked={appearance==='coastal-night'} onCheckedChange={onToggleAppearance}/></label><div role="group" aria-label={t('Interface language')}><span>{t('Interface language')} </span>{(['en','ru'] as const).map(l=><Button key={l} type="button" size="sm" variant={locale===l?'secondary':'ghost'} aria-pressed={locale===l} onClick={()=>setLocale(l)}>{l.toUpperCase()}</Button>)}</div></section>
  const { hash } = useLocation()
  const isWork = useAccount().accountType === 'Work'
  const accessibility = useRef<HTMLElement>(null)
  useEffect(() => {
    if (hash === '#accessability') accessibility.current?.scrollIntoView()
  }, [hash])
  if(isWork)return <WorkSettingsHub general={general}/>
  return <div className="settings-page">{general}<h2>{enRu('Account','Учётная запись')}</h2>
    <AccountLinkPanel />
    <KnowledgeAuthorizationPanel />
    <ConnectionsPage embedded />
    <section id="accessability" ref={accessibility} className="learning settings-accessibility" aria-labelledby="accessability-title">
      <h2 id="accessability-title">{t('Accessability')}</h2>
      <OfflineStatus />
      <OfflinePage embedded />
    </section>
  </div>
}
