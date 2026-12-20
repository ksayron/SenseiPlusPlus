import { useCallback } from 'react'
import { ArrowRight, GitBranch, ListChecks, UsersRound } from 'lucide-react'
import { Link } from 'react-router-dom'
import { getOwnerId, request } from '../api'
import { t, useLocale } from '../i18n'
import type { PageEnvelope } from '../types'
import type { Company, Project } from './company-api'
import { useLiveProject } from './useLiveProject'
import { RecentWorkReports } from './WorkReports'
import { GitLabWorkDiscovery } from './GitLabWorkDiscovery'
import './project-v2.css'

function href(project: string, section: string, report?: string) {
  const query = new URLSearchParams({ project, section })
  if (report) query.set('report', report)
  return '/work?' + query
}

function SetupStatus({ company, project }: { company: string; project: string }) {
  const path = `/api/v1/organizations/${company}/projects/${project}/repository-links?limit=1`
  const load = useCallback(() => request<PageEnvelope<{ id: string }>>(path, undefined, true), [path])
  const status = useLiveProject(load, JSON.stringify([getOwnerId(), path]))
  if (status.checking || status.error || !Array.isArray(status.data?.items) || status.data.items.length) return null
  return <p className="project-v2-notice">
    <GitBranch size={18} aria-hidden="true" />
    <strong>{t('No linked repositories.')}</strong>
    <Link to={'/settings?'+new URLSearchParams({project,section:'repositories'})}>{t('Link repository')} <ArrowRight size={16} aria-hidden="true" /></Link>
  </p>
}

export default function ProjectOverviewV2({ company, project }: { company: Company; project: Project }) {
  useLocale()
  const manage = company.isManager || project.role === 'Lead'
  return <section className="project-v2-overview spp-enter" aria-labelledby="project-v2-overview-title">
    <header className="project-v2-section-header">
      <h2 id="project-v2-overview-title">{t('Overview')}</h2>
      {project.summary && <p className="company-user-text">{project.summary}</p>}
      {!project.role && <p>{t('You are not assigned to this project.')}</p>}
    </header>
    {manage && <SetupStatus key={'setup-' + project.id} company={company.id} project={project.id} />}
    <ul className="project-v2-actions">
      {project.role && <li><Link to={href(project.id, 'reviews')}><ListChecks size={19} aria-hidden="true" />{t('View reviews')}<ArrowRight size={16} aria-hidden="true" /></Link></li>}
      {manage && <li><Link to={href(project.id, 'team')}><UsersRound size={19} aria-hidden="true" />{t('Team')}<ArrowRight size={16} aria-hidden="true" /></Link></li>}
    </ul>
    <GitLabWorkDiscovery company={company.id} project={project.id}
      settingsUrl={manage ? '/settings?'+new URLSearchParams({project:project.id,section:'repositories'}) : undefined}/>
    {project.role && <RecentWorkReports key={'recent-' + project.id} company={company.id} project={project.id} toReport={id => href(project.id, 'reviews', id)} />}
  </section>
}
