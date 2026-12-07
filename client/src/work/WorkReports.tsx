import { useCallback, useEffect, useState } from 'react'
import { request } from '../api'
import { useLoad } from '../learning/useLoad'
import { all } from '../learning/api'
import { date, number, t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { CompanySection } from './CompanyControls'

type Summary = { id: string; title: string; summary: string; mode?: string }
type Detail = Summary & { organizationId?: string; projectId?: string; repositoryId?: string; checkRevision?: number; fingerprint?: string; authorName?: string; authorActive?: boolean; submittedAt?: string; detailsExpireAt?: string; detailsExpired?: boolean; model?: string; assisted?: boolean; answerAware?: boolean; review?: { revision?: number; rulesRevision?: number; limitations: string[]; findings: { id: string; path: string; sourceLine: number; severity: string; confidence: string; message: string; reason: string; suggestedAction: string; resolution: string; explanation: string; limitations: string[] }[] } | null; questions?: { id: string; prompt: string; answer: string; score: number | null; feedback: string; criterion: string }[] | null }

export function WorkReports({ company, project }: { company: string; project: string }) {
  useLocale()
  const root = `organizations/${company}/projects/${project}/reports`
  const [selected, setSelected] = useState(() => new URLSearchParams(location.search).get('report') ?? '')
  const [revision, setRevision] = useState(0)
  const reload = useCallback(() => setRevision(value => value + 1), [])
  const list = useLoad(() => all<Summary>(root), root + revision)
  const detail = useLoad(() => selected ? request<Detail>(`/api/v1/${root}/${selected}`, undefined, true) : Promise.resolve(null), root + selected + revision)
  useEffect(() => {
    const refresh = () => { if (document.visibilityState === 'visible') reload() }
    window.addEventListener('focus', refresh); document.addEventListener('visibilitychange', refresh)
    const timer = setInterval(refresh, 60_000)
    return () => { window.removeEventListener('focus', refresh); document.removeEventListener('visibilitychange', refresh); clearInterval(timer) }
  }, [reload])
  const report = !detail.error ? detail.data : null
  useEffect(() => {
    if (!report?.detailsExpireAt || report.detailsExpired) return
    const remaining = new Date(report.detailsExpireAt).getTime() - Date.now()
    if (remaining <= 0 || remaining > 2_147_000_000) return
    const timer = setTimeout(reload, remaining + 10)
    return () => clearTimeout(timer)
  }, [report, reload])
  return <CompanySection title="Check reports">
    <Button variant="ghost" onClick={reload}>{t('Refresh reports')}</Button>
    {list.error ? <p role="alert">{t('Could not load check reports. Refresh and try again.')}</p> : !list.data ? <p role="status">{t('Loading reports…')}</p> : !list.data.length ? <p>{t('No check reports in this project.')}</p> : <ul className="report-list">
      {list.data.map(row => <li key={row.id}><h3><button className="company-project-link" aria-expanded={selected === row.id} onClick={() => setSelected(selected === row.id ? '' : row.id)}>{row.title}</button></h3>{selected !== row.id && <>{row.mode === 'HOTFIX' && <strong>{t('HOTFIX / unchecked')}</strong>}<p>{row.summary}</p></>}</li>)}
    </ul>}
    {selected && (detail.error ? <p role="alert">{t('This report is unavailable. Refresh reports to check access.')}</p> : !report ? <p role="status">{t('Loading reports…')}</p> : <article className="report-detail" aria-label={report.title}>
      {!list.data?.some(x => x.id === report.id) && <h3>{report.title}</h3>}<p className="report-prose">{report.summary}</p>
      {report.mode === 'HOTFIX' && <p><strong>{t('HOTFIX / unchecked')}</strong> · {t('Code review and questionnaire were bypassed for this HOTFIX.')}</p>}
      {report.submittedAt && <>
        <p>{report.authorName} · {date(report.submittedAt)}{report.authorActive === false && <> · {t('Former Work account')}</>}</p>
        {report.mode === 'Reviewed' && <p>{t('Code review and completed questionnaire')}</p>}
        {report.fingerprint && <details><summary>{t('Submission attributes')}</summary><dl className="report-metadata">
          <dt>{t('Company ID')}</dt><dd>{report.organizationId}</dd><dt>{t('Project ID')}</dt><dd>{report.projectId}</dd><dt>{t('Repository ID')}</dt><dd>{report.repositoryId}</dd>
          <dt>{t('Check revision')}</dt><dd>{report.checkRevision}</dd><dt>{t('Staged fingerprint')}</dt><dd><code>{report.fingerprint}</code></dd>
          {report.review && <><dt>{t('Review revision')}</dt><dd>{report.review.revision}</dd><dt>{t('Project rules revision')}</dt><dd>{report.review.rulesRevision}</dd></>}
        </dl></details>}
        {report.mode !== 'HOTFIX' && <><p>{t('AI assessment reported by the agent. Limited to the questions in this check.')} {report.model}</p>
        <p>{t(report.assisted ? 'Assistance used' : 'No assistance reported')}{report.answerAware && <> · {t('Answer previously reviewed')}</>}</p></>}
        {report.detailsExpired ? <p>{t(report.mode === 'Reviewed' || report.mode === 'HOTFIX' ? 'The report details have expired. The summary remains available.' : 'The retention period for questions and answers has ended. The summary remains available.')}</p> : <>
          {report.mode !== 'HOTFIX' && report.detailsExpireAt && <p>{t(report.mode === 'Reviewed' ? 'Review details, questions and answers available until {time}' : 'Questions and answers available until {time}', { time: date(report.detailsExpireAt) })}</p>}
          {report.review && <section><h4>{t('Unresolved review findings')}</h4><p>{t('Review reported by the agent. Findings are model suggestions.')}</p>
            {!report.review.findings.length && <p>{t('No unresolved findings were submitted.')}</p>}
            {!!report.review.limitations.length && <details open><summary>{t('Review limitations')}</summary><ul>{report.review.limitations.map((x, i) => <li key={i}>{x}</li>)}</ul></details>}
            {report.review.findings.map(f => <section className="report-question" key={f.id}><h5>{f.message}</h5><p>{t(f.severity === 'High' ? 'High severity' : f.severity === 'Medium' ? 'Medium severity' : f.severity === 'Low' ? 'Low severity' : 'Information')} · {t(f.confidence === 'High' ? 'High confidence' : f.confidence === 'Medium' ? 'Medium confidence' : 'Low confidence')}</p><code>{f.path} · {t('Preview line')} {f.sourceLine}</code><p className="report-prose">{f.reason}</p><h5>{t('Suggested action')}</h5><p className="report-prose">{f.suggestedAction}</p>{!!f.limitations.length && <ul>{f.limitations.map((x, i) => <li key={i}>{x}</li>)}</ul>}<strong>{t(f.resolution === 'Disputed' ? 'Disputed' : 'Left unchanged')}</strong><h5>{t('Developer explanation')}</h5><p className="report-prose">{f.explanation}</p></section>)}
          </section>}
          {report.questions?.map(q => <section className="report-question" key={q.id}>
            <h4>{q.prompt}</h4><strong>{q.score === null ? t('Unassessed') : number(q.score, { style: 'percent', maximumFractionDigits: 0 })}</strong>
            <h5>{t('Final answer')}</h5><p className="report-prose">{q.answer}</p>
            <h5>{t('AI feedback')}</h5><p className="report-prose">{q.feedback}</p>
            <details><summary>{t('Assessment criterion')}</summary><p className="report-prose">{q.criterion}</p></details>
          </section>)}
        </>}
      </>}
    </article>)}
  </CompanySection>
}
