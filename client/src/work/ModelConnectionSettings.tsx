import { LoadingState, Spinner } from '../components/ui/loading'
import { Badge } from '../components/ui/badge'
import { TaskDialog, feedback, enRu, feedbackError } from './ConsoleFeedbackV2'
import { useRef, useState, type FormEvent } from 'react'
import { ApiError, request } from '../api'
import { useLoad } from '../learning/useLoad'
import { t, useLocale } from '../i18n'
import { Button } from '../components/ui/button'
import { CompanyNotice, CompanySection } from './CompanyControls'
import { companySend } from './company-api'

type Configuration = { endpoint: string; model: string; enabled: boolean; hasKey: boolean; keyAvailable: boolean; recipientRevision: number; credentialRevision: number; versionToken: string }

function failure(error: unknown) {
  if (error instanceof ApiError) {
    if (error.status === 412) return 'Connection settings changed. Reload settings before saving again.'
    if (error.status === 401) return 'Sign in again, then reload the connection settings.'
    if (error.status === 403) return 'Saving requires current manager access and a recent sign-in. Sign in again or contact the company manager.'
    if (error.code === 'model_connection_endpoint_invalid') return 'Enter an HTTPS endpoint without URL credentials, a query, or a fragment.'
    if (error.code === 'model_connection_model_invalid') return 'Enter a model ID of up to 160 characters without control characters.'
    if (error.code === 'model_connection_key_invalid') return 'Enter an API key without spaces or control characters, up to 4096 characters.'
    if (error.code === 'model_connection_key_required') return 'A readable API key is required to enable this connection. Replace the key or leave the connection disabled.'
  }
  return 'Could not save the model connection. Check the settings and try again.'
}

export function ModelConnectionSettings({ company }: { company: string }) {
  useLocale()
  const base = `/api/v1/organizations/${company}/model-connection`
  const state = useLoad(() => request<Configuration>(base, undefined, true), base)
  const secret = useRef<HTMLInputElement>(null)
  const [busy, setBusy] = useState(false), [error, setError] = useState(''), [open, setOpen] = useState(false)

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!state.data) return
    const form = event.currentTarget, fields = new FormData(form)
    const key = secret.current?.value || null
    // Do not retain the key in React state or leave it in the DOM after submission.
    if (secret.current) secret.current.value = ''
    setBusy(true); setError('')
    try {
      await companySend<Configuration>(base, { endpoint: fields.get('endpoint'), model: fields.get('model'), enabled: fields.has('enabled'), apiKey: key }, state.data.versionToken, 'PUT')
      state.reload(); setOpen(false); feedback(t('Company model connection saved.'))
    } catch (e) { const detail=failure(e); setError(detail); feedbackError(t(detail)) } finally { setBusy(false) }
  }

  return <CompanySection title="Company model connection">
    {state.error ? <><p role="alert">{t('Could not load the model connection.')}</p><Button onClick={state.reload}>{t('Try again')}</Button></> : !state.data ? <LoadingState label={t('Loading model connection…')} layout="form" /> : <>
      <div className="v2-org-state"><Badge variant="outline">{state.data.enabled?enRu('Enabled','Включено'):enRu('Disabled','Выключено')}</Badge><strong>{state.data.model||enRu('No model configured','Модель не настроена')}</strong></div>
      <p className="v2-org-url">{state.data.endpoint}</p><Button variant="outline" onClick={()=>{setError('');setOpen(true)}}>{enRu('Configure model','Настроить модель')}</Button>
      {state.data.hasKey&&!state.data.keyAvailable&&<p role="alert">{t('The stored API key cannot be decrypted. Replace it or contact the installation administrator.')}</p>}
      <TaskDialog open={open} onOpenChange={o=>{if(!busy)setOpen(o)}} title={t('Company model connection')}>
      <p>{t('All company projects use this endpoint and model. Model requests are sent directly from the employee’s device.')}</p>
      <form className="company-form model-connection-form" key={state.data.versionToken} onSubmit={e => void save(e)}>
        <fieldset disabled={busy}>
          <label className="field"><span>{t('Chat Completions endpoint')}</span><input name="endpoint" type="url" required maxLength={2048} defaultValue={state.data.endpoint} autoComplete="off" spellCheck={false} /></label>
          <p>{t('Use the full HTTPS request URL. A corporate address may require the employee’s VPN. Saving does not contact the model.')}</p>
          <label className="field"><span>{t('Model ID')}</span><input name="model" required maxLength={160} defaultValue={state.data.model} autoComplete="off" spellCheck={false} /></label>
          <label className="field"><span>{t('Replacement API key')}</span><input ref={secret} name="apiKey" type="password" maxLength={4096} autoComplete="new-password" spellCheck={false} /></label>
          <p>{t(state.data.hasKey ? 'An API key is stored on the server. Leave the field empty to keep it.' : 'No API key is stored. Add a key before enabling the connection.')}</p>
          {state.data.hasKey && !state.data.keyAvailable && <p role="alert">{t('The stored API key cannot be decrypted. Replace it or contact the installation administrator.')}</p>}
          <p>{t('Replacing the stored key does not revoke earlier copies. Revoke or rotate the key at the model provider.')}</p>
          <label className="company-checkbox"><input name="enabled" type="checkbox" defaultChecked={state.data.enabled} /><span>{t('Enable company model connection')}</span></label>
          <p>{t('Disabling stops new credential issuance. Requests already sent to the model may still complete.')}</p>
          <Button type="submit">{busy && <Spinner data-icon="inline-start" />}{t('Save model connection')}</Button>
        </fieldset>
      </form>
      <p>{t('Reloading settings discards unsaved connection changes.')}</p>
      <Button variant="secondary" disabled={busy} onClick={() => { if (secret.current) secret.current.value = ''; setError(''); state.reload() }}>{t('Reload settings')}</Button>
      <CompanyNotice error={error}/></TaskDialog>
    </>}
  </CompanySection>
}
