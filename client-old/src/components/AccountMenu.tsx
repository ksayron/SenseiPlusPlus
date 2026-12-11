import { useAccount } from '../auth/AccountContext'
import { useState } from 'react'
import { Popover } from '@base-ui/react/popover'
import { Languages, LogOut, Mail, Menu, Moon, Settings, UserRound } from 'lucide-react'
import { Link } from 'react-router-dom'
import { setLocale, t, useLocale } from '../i18n'
import { ProfileAvatar } from '../profile/ProfileAvatar'
import type { Appearance } from '../theme/appearance'
import { Switch } from './ui/switch'
import './account-menu.css'

export function AccountMenu({ displayName, email, avatar, appearance, onToggleAppearance }: {
  displayName: string
  email: string
  avatar?: string
  appearance: Appearance
  onToggleAppearance: () => void
}) {
  const locale = useLocale()
  const isWork = useAccount().accountType === 'Work'
  const [open, setOpen] = useState(false)
  return <Popover.Root open={open} onOpenChange={setOpen}>
    <Popover.Trigger className="account-menu-trigger" title={email} aria-label={t('Account menu for {name}', { name: displayName })}>
      <span className="account-menu-avatar"><ProfileAvatar avatar={avatar} /></span>
      <span className="account-menu-name">{displayName}</span>
      <Menu size={18} aria-hidden="true" />
    </Popover.Trigger>
    <Popover.Portal>
      <Popover.Positioner className="account-menu-positioner" side="bottom" align="end" sideOffset={8} collisionPadding={12}>
        <Popover.Popup className="account-menu-popup" aria-label={t('Account menu')}>
          {!isWork && <Link className="account-menu-item" to="/profile" onClick={() => setOpen(false)}>
            <UserRound size={19} aria-hidden="true" />{t('Profile')}
          </Link>}
          <label className="account-menu-row account-menu-theme">
            <Moon size={19} aria-hidden="true" /><span>{t('Night appearance')}</span>
            <Switch className="account-menu-switch" checked={appearance === 'coastal-night'} onCheckedChange={onToggleAppearance} />
          </label>
          <div className="account-menu-row">
            <Languages size={19} aria-hidden="true" /><span id="account-language-label">{t('Interface language')}</span>
            <div className="account-menu-languages" role="group" aria-labelledby="account-language-label">
              {(['ru', 'en'] as const).map(language => <button key={language} type="button" lang={language}
                aria-pressed={locale === language} onClick={() => setLocale(language)}>{language.toUpperCase()}</button>)}
            </div>
          </div>
          <Link className="account-menu-item" to="/settings" onClick={() => setOpen(false)}>
            <Settings size={19} aria-hidden="true" />{t('Settings')}
          </Link>
          <div className="account-menu-divider" />
          {!isWork && <Link className="account-menu-item" to="/company/invitations" onClick={() => setOpen(false)}>
            <Mail size={19} aria-hidden="true" />{t('Company invitations')}
          </Link>}
          <Link className="account-menu-item account-menu-signout" to="/sign-out" onClick={() => setOpen(false)}>
            <LogOut size={19} aria-hidden="true" />{t('Sign out')}
          </Link>
        </Popover.Popup>
      </Popover.Positioner>
    </Popover.Portal>
  </Popover.Root>
}
