import type { ReactNode } from 'react'
import { t, useLocale } from '../i18n'

export function CompanyField({ label, name, type = 'text', value, maxLength = 200, required = true }: { label: string; name: string; type?: string; value?: string; maxLength?: number; required?: boolean }) {
  useLocale()
  return <label className="field"><span>{t(label)}</span><input name={name} type={type} defaultValue={value} maxLength={maxLength} required={required} /></label>
}
export function CompanyNotice({ error, status }: { error?: string; status?: string }) {
  useLocale()
  return <>{error && <p role="alert" className="company-error">{t(error)}</p>}{status && <p role="status">{t(status)}</p>}</>
}
export function Delivery({ value }: { value: { deliveryState?: string | null; localActivationUrl?: string | null; requiresOwnerSignIn?: boolean } }) {
  const locale = useLocale()
  return <div className="company-delivery">
    {value.deliveryState === 'LocalAvailable' && <p>{t('Local development delivery. No email was sent.')}</p>}
    {value.deliveryState === 'Sent' && <p>{t('The mail server accepted the message. Inbox delivery is not confirmed.')}</p>}
    {value.deliveryState === 'NotConfigured' && <p role="alert">{t('Email delivery is not configured. Contact the installation administrator.')}</p>}
    {value.deliveryState === 'Failed' && <p role="alert">{t('Email delivery failed. Reissue the link after checking mail settings.')}</p>}
    {value.localActivationUrl && <a className="company-local-link" href={value.localActivationUrl} target="_blank" rel="noreferrer">{t('Open local activation link')}</a>}
    {!value.localActivationUrl && value.requiresOwnerSignIn && value.deliveryState === 'LocalAvailable' && <p>{locale === 'ru' ? 'Для действующего личного аккаунта нужна отправка ссылки по электронной почте.' : 'An existing Personal account requires an invitation link delivered by email.'}</p>}
  </div>
}
export function CompanySection({ title, children }: { title: string; children: ReactNode }) {
  useLocale()
  return <section className="company-section"><h2>{t(title)}</h2>{children}</section>
}
