import { useState } from 'react'
import { Button } from '../components/ui/button'
import { t } from '../i18n'

export function ReportBullet({ presentation, ownProject }: { presentation: { title: string; summary: string }; ownProject: boolean }) {
  const [copied, setCopied] = useState(false), [failed, setFailed] = useState(false)
  async function copy() {
    try { await navigator.clipboard.writeText(presentation.summary); setCopied(true); setFailed(false) }
    catch { setCopied(false); setFailed(true) }
  }
  return <div className="report-bullet"><h3>{presentation.title}</h3><p>{t(ownProject ? 'Own project check' : 'Linked Work check')}</p>
    <p className="report-prose">{presentation.summary}</p><Button variant="secondary" onClick={() => void copy()}>{t('Copy bullet')}</Button>
    {copied && <p role="status">{t('Bullet copied.')}</p>}{failed && <p role="alert">{t('Could not copy the bullet. Select and copy the text above.')}</p>}
  </div>
}
