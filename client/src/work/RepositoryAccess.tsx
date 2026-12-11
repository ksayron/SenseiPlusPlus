import { ContextHelp } from '../components/ContextHelp'
import './project-v2.css'
import { Link } from 'react-router-dom'
import { enRu } from './ConsoleFeedbackV2'
import { useState } from 'react'
import { t, useLocale, intlLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { roleLabels, type Project } from './company-api'

export type RepositoryLink = { id: string; name: string; providerManaged?: boolean }
export type RepositoryAccessRow = {
  providerManaged?: boolean; id: string; displayName: string; role: NonNullable<Project['role']>; active: boolean; assigned: boolean; effectiveAccess: boolean
  permission: { decision: 'Allowed' | 'Denied' | 'Unknown'; source: string; reason: string; checkedAt: string | null; expiresAt: string | null }
}
export type RepositoryAccessData = { repository: RepositoryLink; members: RepositoryAccessRow[] }
const reasons: Record<string, string> = {
  provider_not_configured: 'GitLab integration is not configured.', connection_required: 'GitLab connection required.',
  verification_required: 'GitLab check required.', verification_expired: 'GitLab check expired.',
  provider_unavailable: 'GitLab access could not be verified.', permission_denied: 'GitLab denied repository access.',
  unsupported_repository: 'This repository is outside the configured GitLab instance.', account_inactive: 'Work account is inactive.',
}

export function RepositoryAccess({ repositories, busy, change }: {
  repositories: RepositoryAccessData[]; busy: boolean
  change: (path: string, body: unknown, method?: string, message?: string) => Promise<void>
}) {
  useLocale()
  const [selected, setSelected] = useState('')
  const current = repositories.find(value => value.repository.id === selected) ?? repositories[0]
  const providerManaged = !!(current?.repository.providerManaged || current?.members.some(row => row.providerManaged))
  const formatTime = (time: string) => new Date(time).toLocaleString(intlLocale())
  return <section className="repository-access project-v2-repo-access" aria-labelledby="repository-access-title">
    <div className="context-help-heading"><h3 id="repository-access-title">{t('Repository access')}</h3><ContextHelp subject={t('Repository access')}>{providerManaged ? enRu("GitLab controls access to this repository. No Sensei assignment is required.", "Доступ к этому репозиторию определяет GitLab. Назначение в Sensei не требуется.") : t('Sensei assignments apply to this project. GitLab permissions are managed in GitLab.')}</ContextHelp></div>
    {current ? <>
      <label className="field repository-picker"><span>{t('Linked repository')}</span><select value={current.repository.id} onChange={event => setSelected(event.target.value)}>
        {repositories.map(value => <option key={value.repository.id} value={value.repository.id}>{value.repository.name}</option>)}
      </select></label>
      {providerManaged && <p><Link to="/work?section=integrations&integration=gitlab">{enRu("Check my GitLab connection","Проверить моё подключение GitLab")}</Link></p>}
      {busy && <p role="status">{t('Checking project access…')}</p>}
      {current.members.length ? <table className="repository-access-table">
        <caption>{current.repository.name}</caption>
        <thead><tr><th scope="col">{t('Project member')}</th>{!providerManaged && <th scope="col">{t('Sensei assignment')}</th>}<th scope="col">{t('GitLab permission')}</th><th scope="col">{t('Effective access')}</th>{!providerManaged && <th scope="col">{t('Actions')}</th>}</tr></thead>
        <tbody>{current.members.map(member => {
          const { permission } = member
          const valid = permission.expiresAt !== null && new Date(permission.expiresAt).getTime() > Date.now()
          const available = !busy && valid && member.effectiveAccess
          const decision = permission.decision === 'Allowed' && !valid ? 'GitLab check expired.' :
            permission.decision === 'Allowed' ? 'Verified' : reasons[permission.reason] ?? 'GitLab access could not be verified.'
          return <tr key={member.id}>
            <th scope="row"><strong>{member.displayName}</strong><span>{t(roleLabels[member.role])}</span>{!member.active && <span>{t('Work account is inactive.')}</span>}</th>
            {!providerManaged && <td><span className="repository-cell-label" aria-hidden="true">{t('Sensei assignment')}</span>{t(member.assigned ? 'Assigned' : 'Not assigned')}</td>}
            <td><span className="repository-cell-label" aria-hidden="true">{t('GitLab permission')}</span><strong>{t(decision)}</strong><span>{t('Source: {source}', { source: permission.source })}</span>
              {permission.checkedAt && <span>{t('Checked: {time}', { time: formatTime(permission.checkedAt) })}</span>}
              {permission.expiresAt && <span>{t('Valid until {time}', { time: formatTime(permission.expiresAt) })}</span>}
            </td>
            <td><span className="repository-cell-label" aria-hidden="true">{t('Effective access')}</span><span className={'project-v2-access-status' + (available ? ' repository-available' : '')}>{t(busy ? 'Checking…' : available ? 'Available' : 'Unavailable')}</span></td>
            {!providerManaged && <td>{member.assigned ? <Button variant="outline" disabled={busy} aria-label={t('Remove assignment for {name}', { name: member.displayName })}
              onClick={() => void change(`/repositories/${current.repository.id}/members/${member.id}`, undefined, 'DELETE', 'Repository assignment removed.')}>{t('Remove assignment')}</Button> :
              member.active && member.role !== 'Observer' ? <Button variant="secondary" disabled={busy} aria-label={t('Grant repository access to {name}', { name: member.displayName })}
                onClick={() => void change(`/repositories/${current.repository.id}/members/${member.id}`, {}, 'PUT', 'Repository access granted.')}>{t('Grant repository access')}</Button> : <span>{t('Repository assignment is unavailable for this member.')}</span>}</td>}
          </tr>
        })}</tbody>
      </table> : <p>{t('No project members.')}</p>}
    </> : <p>{t('Link a registered repository to manage assignments.')}</p>}
  </section>
}
