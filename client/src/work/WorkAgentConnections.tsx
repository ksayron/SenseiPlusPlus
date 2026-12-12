import { LoadingState } from '../components/ui/loading'
import { request } from '../api'
import { t, intlLocale, useLocale } from '../i18n'
import { useLoad } from '../learning/useLoad'
import { useConfirmedAction } from '../settings/useConfirmedAction'
import { Button } from '../components/ui/button'

type Connection = { id: string; createdAt: string; expiresAt: string; revoked: boolean }
export function WorkAgentConnections() {
  useLocale()
  const state = useLoad(async () => {
    const connections = await request<Connection[]>('/api/v1/auth/connections', undefined, true)
    if (!Array.isArray(connections)) throw new Error('Invalid connections response')
    return connections
  }, '')
  const action = useConfirmedAction()
  const date = (value: string) => new Date(value).toLocaleString(intlLocale())
  return <section aria-labelledby="work-agent-connections"><h3 id="work-agent-connections">{t('Work agent connections')}</h3>
    {state.error ? <><p role="alert">{t('Could not load connections. Reconnect and retry.')}</p><Button onClick={state.reload}>{t('Try again')}</Button></> : !state.data ? <LoadingState label={t('Loading Work agent connections…')} /> : state.data.length === 0 ? <p>{t('No Work agent connections.')}</p> :
      <div className="agent-connection-list">{state.data.map(item => <article className="agent-panel" key={item.id}>
        <p>{t('Connected ')}{date(item.createdAt)}{t(' · Expires ')}{date(item.expiresAt)}</p>
        <p>{t(item.revoked ? 'Revoked' : new Date(item.expiresAt) <= new Date() ? 'Expired' : 'Connected')}</p>
        {!item.revoked && new Date(item.expiresAt) > new Date() && <Button variant="ghost" disabled={action.busy} onClick={() => void action.run(async () => { await request(`/api/v1/auth/connections/${item.id}/revoke`, { method: 'POST' }, true); state.reload() })}>{t('Revoke connection')}</Button>}
      </article>)}</div>}
    {action.error && <p role="alert">{action.error}</p>}{action.confirmation}
  </section>
}
