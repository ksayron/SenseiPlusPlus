import { LoadingState } from '../components/ui/loading'
import { ContextHelp } from '../components/ContextHelp'
import { useEffect, useRef, useState } from 'react'
import { ArrowRight, BookOpen, CheckCheck, RefreshCw, Pencil } from 'lucide-react'
import { Link } from 'react-router-dom'
import { SectionBoundary } from '../SectionBoundary'
import { Button } from '../components/ui/button'
import { date, number, t, useLocale } from '../i18n'
import type { ShellResource } from '../useShellResource'
import { KnowledgeChangeList, type KnowledgeActivity } from '../learning/KnowledgeChanges'
import { ProfileAvatar } from './ProfileAvatar'
import { ProfileEditor } from './ProfileEditor'
import { specializationLabel } from './specializations'
import { ConceptKnowledgeList } from './ConceptKnowledge'
import './profile.css'
import { WorkKnowledgePanel } from '../settings/WorkKnowledgePanel'

export type ProfileConcept = { id: string; key: string; name: string; description?: string; isFolder?: boolean; estimate: number | null; practiceEstimate?: number | null; experienceEstimate?: number | null; practiceHelpCount?: number; codeChecks: number; learningFamilies: number }
export type DeveloperProfile = {
  account: { displayName: string; email: string; createdAt: string; avatar?: string; version?: number }
  focus: { specialization: string; stack: string }
  technologies?: { name: string; checkIds: string[] }[]
  retainedTechnologies?: { name: string; reportIds: string[] }[]
  specializations?: string[]
  statistics: { assessedTopics: number; totalTopics: number; codeChecks: number }
  topics: ProfileConcept[]
  recentChanges: KnowledgeActivity[]
  updatedAt: string
}
export function ProfilePage({ state }: { state: ShellResource<DeveloperProfile> }) {
  useLocale()
  const [editing, setEditing] = useState(false)
  const editButton = useRef<HTMLButtonElement>(null)
  const reload = state.reload
  useEffect(() => {
    const refresh = () => { if (!document.hidden && !editing) reload() }
    window.addEventListener('focus', refresh)
    const timer = window.setInterval(refresh, 15000)
    return () => { window.removeEventListener('focus', refresh); window.clearInterval(timer) }
    // Reload increments the resource revision without clearing the previous snapshot.
  }, [editing, reload])
  const data = state.data
  if (!data) return <section className="profile-feedback" aria-live="polite">
    {state.error ? <><h2 role="alert">{t('Could not load your profile')}</h2><Button onClick={state.reload}>{t('Try again')}</Button></>
      : <LoadingState label={t('Loading your knowledge profile…')} layout="detail" />}
  </section>
  return <div className="developer-profile">
    <section className="profile-identity" aria-label={t('Your developer profile')}>
      <div className="profile-portrait" aria-hidden="true"><ProfileAvatar avatar={data.account.avatar} /></div>
      <div className="profile-person"><h2>{data.account.displayName}</h2><p>{specializationLabel(data.focus.specialization) || t('Not specified')}</p><span>{data.account.email} · {t('Member since {date}', { date: date(data.account.createdAt, { month: 'long', year: 'numeric' }) })}</span></div>
      <Button ref={editButton} variant="secondary" aria-expanded={editing} onClick={() => { setEditing(true) }}><Pencil size={16} />{t('Edit profile')}</Button>
      <div className="profile-stack"><strong>{t('Technology stack')}</strong><span>{data.focus.stack || t('No technologies detected in work evidence yet.')}</span></div>
    </section>
    {editing && <ProfileEditor profile={data} onCancel={() => { setEditing(false); editButton.current?.focus() }} onSaved={() => { setEditing(false); editButton.current?.focus() }} />}
    <section className="profile-work-stack" aria-labelledby="work-stack-title">
      <div className="context-help-heading"><h2 id="work-stack-title">{t('Technologies from work evidence')}</h2><ContextHelp subject={t('Technologies from work evidence')}>{t('Detected from code snippets in active synced checks. This list describes technology use, not proficiency.')}</ContextHelp></div>
      
      {data.technologies?.length ? <ul>{data.technologies.map(technology => <li key={technology.name}><strong>{technology.name}</strong>
        <Link to={`/practice/code-checks?check=${technology.checkIds[0]}`}>{t('View source check')}</Link></li>)}</ul> : <Link to="/practice/code-checks">{t('Open work checks')}</Link>}
      {!!data.retainedTechnologies?.length && <ul>{data.retainedTechnologies.map(technology => <li key={technology.name}><strong>{technology.name}</strong><a href="#retained-work-knowledge">{t('View Work-derived results')}</a></li>)}</ul>}
    </section>
    {state.error && <p className="form-error" role="alert">{t('Your profile could not be refreshed. Showing the last loaded results.')} <Button variant="ghost" onClick={state.reload}>{t('Try again')}</Button></p>}
    <dl className="profile-activity" aria-label={t('Your activity')}>
      <div><dt><BookOpen size={18} />{t('Topics assessed')}</dt><dd>{number(data.statistics.assessedTopics)}<small> / {number(data.statistics.totalTopics)}</small></dd></div>
      <div><dt><CheckCheck size={18} />{t('Code checks')}</dt><dd><Link to="/practice/code-checks">{number(data.statistics.codeChecks)}</Link></dd></div>
    </dl>
    <div className="profile-layout">
      <section className="profile-knowledge" aria-labelledby="profile-knowledge-title">
        <header><h2 id="profile-knowledge-title">{t('Practice estimates')}</h2></header>
        <SectionBoundary resetKey={data.updatedAt}><ConceptKnowledgeList concepts={data.topics} /></SectionBoundary>
      </section>
      <aside className="profile-aside">
        <section className="profile-recent" aria-labelledby="profile-recent-title"><header><h2 id="profile-recent-title">{t('Recent knowledge changes')}</h2><Link to="/practice/code-checks">{t('All checks')}<ArrowRight size={15} /></Link></header>
          {data.recentChanges.length ? <KnowledgeChangeList activities={data.recentChanges} /> : <p>{t('Synced code checks and their effect on topic estimates appear here.')}</p>}
        </section>
      </aside>
    </div>
    <SectionBoundary resetKey={data.updatedAt}><WorkKnowledgePanel concepts={data.topics} /></SectionBoundary>
    <Button className="profile-refresh" variant="ghost" onClick={state.reload}><RefreshCw size={16} />{t('Refresh profile')}</Button>
    <p className="profile-updated">{t('Server snapshot · {time}', { time: date(data.updatedAt, { hour: '2-digit', minute: '2-digit' }) })}</p>
  </div>
}
