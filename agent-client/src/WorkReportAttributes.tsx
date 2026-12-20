import { VerificationSummary, type VerificationResult } from '@sensei/quiz-ui'
import type { WorkTarget } from './api'
import en from './i18n/en.json'

type T = (key: keyof typeof en) => string
type Attributes = {
  verification?: VerificationResult | null
  mode?: string; organizationId?: string; projectId?: string; repositoryId?: string
  fingerprint?: string; checkRevision?: number; assisted?: boolean; answerAware?: boolean
  review?: { revision?: number; rulesRevision?: number; completedAt?: string; limitations: string[] } | null
}

// Read-only metadata is rendered from the frozen payload, independently of editable prose.
export function WorkReportAttributes({ payload, server, repository, t }: { payload: Attributes; server: string | undefined; repository?: WorkTarget['repository']; t: T }) {
  return <section className="report-attributes" aria-label={t('Submission attributes')}>
    <h4>{t('Submission attributes')}</h4>
    <dl className="report-metadata">
      <dt>{t('Server')}</dt><dd>{server}</dd>
      <dt>{t('Company ID')}</dt><dd>{payload.organizationId}</dd>
      <dt>{t('Project')}</dt><dd>{repository && repository.projectId === payload.projectId ? repository.projectName : payload.projectId}</dd>
      <dt>{t('Repository')}</dt><dd>{repository && repository.repositoryId === payload.repositoryId ? repository.name : payload.repositoryId}</dd>
      <dt>{t('Report mode')}</dt><dd><strong>{t(payload.mode === 'HOTFIX' ? 'HOTFIX / unchecked' : payload.mode === 'Reviewed' ? 'Code review and completed questionnaire' : 'Completed questionnaire')}</strong></dd>
      {payload.mode !== 'HOTFIX' && <><dt>{t('Assistance')}</dt><dd>{t(payload.assisted ? 'Assistance used' : 'No assistance reported')}{payload.answerAware && <> · {t('Answer previously reviewed')}</>}</dd></>}
      {payload.review && <><dt>{t('Review revision')}</dt><dd>{payload.review.revision}</dd><dt>{t('Project rules revision')}</dt><dd>{payload.review.rulesRevision}</dd></>}
      <dt>{t('Check revision')}</dt><dd>{payload.checkRevision}</dd>
      <dt>{t('Staged fingerprint')}</dt><dd><code>{payload.fingerprint}</code></dd>
    </dl>
    {payload.verification && <VerificationSummary result={payload.verification} t={t} />}
    <details><summary>{t('All submitted fields')}</summary><pre className="report-payload" tabIndex={0} aria-label={t('All submitted fields')}>{JSON.stringify(payload, null, 2)}</pre></details>
  </section>
}
