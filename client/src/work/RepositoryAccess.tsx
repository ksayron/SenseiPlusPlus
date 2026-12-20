import { ConfirmRemoval } from '../components/ConfirmRemoval'
import { useProjectRows } from './useProjectRows'
import { LoadingState, PendingIndicator, Skeleton } from '../components/ui/loading'
import { ContextHelp } from '../components/ContextHelp'
import './project-v2.css'
import { Link } from 'react-router-dom'
import { enRu } from './ConsoleFeedbackV2'
import { useEffect, useRef, useState } from 'react'
import { t, useLocale, intlLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { roleLabels, type Project } from './company-api'

export type RepositoryLink = { id: string; name: string; providerManaged?: boolean }
export type RepositoryAccessRow = {
  providerManaged?: boolean; id: string; displayName: string; role: NonNullable<Project['role']>; active: boolean; assigned: boolean; effectiveAccess: boolean
  permission: { decision: 'Allowed' | 'Denied' | 'Unknown'; source: string; reason: string; checkedAt: string | null; expiresAt: string | null }
}
const reasons: Record<string, string> = {
  provider_not_configured: 'GitLab integration is not configured.', connection_required: 'GitLab connection required.',
  verification_required: 'GitLab check required.', verification_expired: 'GitLab check expired.',
  provider_unavailable: 'GitLab access could not be verified.', permission_denied: 'GitLab denied repository access.',
  unsupported_repository: 'This repository is outside the configured GitLab instance.', account_inactive: 'Work account is inactive.',
}

export function RepositoryAccess({ repositories, busy, checking, project, companyId, manager, change }: {
  repositories: RepositoryLink[]; busy: boolean; checking: boolean; project: Project; companyId: string; manager: boolean
  change: (path: string, body: unknown, method?: string, message?: string) => Promise<void>
}) {
  useLocale()
  const accessHeading = useRef<HTMLHeadingElement>(null)
  const [selected, setSelected] = useState('')
  const repository = repositories.find(value => value.id === selected)
  const access = useProjectRows<RepositoryAccessRow>(
    repository && !checking ? `/api/v1/organizations/${companyId}/projects/${project.id}/repositories/${repository.id}/access` : null,
    companyId, project, manager,
  )
  const providerManaged = !!(repository?.providerManaged || access.rows?.some(row => row.providerManaged))
  useEffect(() => {
    if (!access.rows || busy) return
    const now = Date.now()
    const expires = access.rows.reduce((next, row) => {
      const expiry = Date.parse(row.permission.expiresAt ?? '')
      return expiry > now ? Math.min(next, expiry) : next
    }, Infinity)
    // The parent handles focus and its regular 30s refresh; check earlier expiries here.
    if (expires - now > 30_000) return
    const timer = window.setTimeout(access.retry, expires - now + 1)
    return () => window.clearTimeout(timer)
  }, [access.rows, access.retry, busy])
  const formatTime = (time: string) => new Date(time).toLocaleString(intlLocale())
  return <section className="repository-access project-v2-repo-access" aria-labelledby="repository-access-title">
    <div className="context-help-heading"><h3 id="repository-access-title" ref={accessHeading} tabIndex={-1}>{t('Repository access')}</h3><ContextHelp subject={t('Repository access')}>{providerManaged ? enRu("GitLab controls access to this repository. No Sensei assignment is required.", "Доступ к этому репозиторию определяет GitLab. Назначение в Sensei не требуется.") : t('Sensei assignments apply to this project. GitLab permissions are managed in GitLab.')}</ContextHelp></div>
    {repositories.length ? <>
      <label className="field repository-picker"><span>{t('Linked repository')}</span><select value={repository?.id ?? ''} onChange={event => setSelected(event.target.value)}>
        <option value="">{enRu('Select a repository', 'Выберите репозиторий')}</option>
        {repositories.map(value => <option key={value.id} value={value.id}>{value.name}</option>)}
      </select></label>
      {repository && <>
      {providerManaged && <p><Link to="/settings?section=integrations&integration=gitlab">{enRu("Check my GitLab connection","Проверить моё подключение GitLab")}</Link></p>}
      {busy && access.rows && <PendingIndicator label={t('Checking project access…')} />}
      {access.failed ? <div>
        <p role="alert">{enRu('Could not load repository access.', 'Не удалось загрузить права доступа к репозиторию.')}</p>
        <Button variant="outline" size="sm" onClick={access.retry}>{t('Try again')}</Button>
      </div> : !access.rows ? <LoadingState label={t('Checking project access…')} />
      : access.rows.length ? <table className="repository-access-table">
        <caption>{repository.name}</caption>
        <thead><tr><th scope="col">{t('Project member')}</th>{!providerManaged && <th scope="col">{t('Sensei assignment')}</th>}<th scope="col">{t('GitLab permission')}</th><th scope="col">{t('Effective access')}</th>{!providerManaged && <th scope="col">{t('Actions')}</th>}</tr></thead>
        <tbody>{access.rows.map(member => {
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
            <td><span className="repository-cell-label" aria-hidden="true">{t('Effective access')}</span><span className={'project-v2-access-status' + (available ? ' repository-available' : '')}>{busy ? <Skeleton className="spp-access-skeleton" /> : t(available ? 'Available' : 'Unavailable')}</span></td>
            {!providerManaged && <td>{member.assigned ? <ConfirmRemoval target={JSON.stringify([companyId, project.id, project.versionToken, repository.id, member.id])}
              disabled={busy} fallback={accessHeading} label={t('Remove assignment for {name}', { name: member.displayName })}
              trigger={t('Remove assignment')} confirm={t('Remove assignment')}
              title={t('Remove assignment for {name} in {repository}?', { name: member.displayName, repository: repository.name })}
              description={t('Only the Sensei assignment is removed. GitLab permissions stay unchanged.')}
              onConfirm={() => change(`/repositories/${repository.id}/members/${member.id}`, undefined, 'DELETE', 'Repository assignment removed.')} /> :
              member.active && member.role !== 'Observer' ? <Button variant="secondary" disabled={busy} aria-label={t('Grant repository access to {name}', { name: member.displayName })}
                onClick={() => void change(`/repositories/${repository.id}/members/${member.id}`, {}, 'PUT', 'Repository access granted.')}>{t('Grant repository access')}</Button> : <span>{t('Repository assignment is unavailable for this member.')}</span>}</td>}
          </tr>
        })}</tbody>
      </table> : <p>{t('No project members.')}</p>}
      </>}
    </> : <p>{t('Link a registered repository to manage assignments.')}</p>}
  </section>
}
