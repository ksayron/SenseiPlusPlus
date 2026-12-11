import { Link } from 'react-router-dom'
import { t, useLocale } from '../i18n'
import './work.css'
import { AccountLinkPanel } from '../settings/AccountLinkPanel'
import { WorkAuthenticatorSettings } from './WorkAuthenticatorSettings'
import { WorkAgentConnections } from './WorkAgentConnections'

export function WorkAccountSettings() {
  useLocale()
  return <section className="work-account-settings">
    <h2>{t('Work account')}</h2><Link to="/profile">{t('Profile')}</Link>
    <WorkAuthenticatorSettings />
    <WorkAgentConnections />
    <AccountLinkPanel />
  </section>
}
