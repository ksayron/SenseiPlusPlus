import { LoadingState } from '../components/ui/loading'
import { feedback, feedbackError } from './ConsoleFeedbackV2'
import { request } from '../api'
import { Button } from '../components/ui/button'
import { useLoad } from '../learning/useLoad'
import { t, useLocale } from '../i18n'
import { useConfirmedAction } from '../settings/useConfirmedAction'

export function KnowledgeTransferPolicy({ company }: { company: string }) {
  useLocale()
  const path = `/api/v1/organizations/${company}/knowledge-transfer-policy`
  const state = useLoad(() => request<{ enabled: boolean; versionToken: string }>(path, undefined, true), company)
  const action = useConfirmedAction(feedbackError)
  return <section className="knowledge-policy"><h2>{t('Personal knowledge transfer')}</h2>
    <p>{t('Company permission applies to future saves across all projects. Employees still preview and confirm each report. Revoking permission does not remove previously saved Personal records.')}</p>
    {state.error ? <><p role="alert">{t('Could not load the transfer policy.')}</p><Button variant="secondary" onClick={state.reload}>{t('Try again')}</Button></> : !state.data ? <LoadingState label={t('Loading transfer policy…')} layout="form" /> : <>
      <p>{t(state.data.enabled ? 'Knowledge transfer is enabled.' : 'Knowledge transfer is disabled.')}</p>
      <Button variant="secondary" disabled={action.busy} onClick={() => void action.run(async () => {
        await request(path, { method: 'PUT', headers: { 'If-Match': `"${state.data!.versionToken}"` }, body: JSON.stringify({ enabled: !state.data!.enabled }) }, true)
        state.reload(); feedback(t('Transfer policy saved.'))
      })}>{t(state.data.enabled ? 'Disable future transfers' : 'Enable knowledge transfer')}</Button>
    </>}{action.error && <p role="alert">{action.error}</p>}{action.confirmation}
  </section>
}
