import { Spinner } from '../components/ui/loading'
import { feedback } from '../work/ConsoleFeedbackV2'
import { useState } from 'react'
import { request } from '../api'
import { t } from '../i18n'
import { Button } from '../components/ui/button'
import { ProfileAvatar } from './ProfileAvatar'
import { SpecializationSelect } from './SpecializationSelect'
import type { DeveloperProfile } from './ProfilePage'

export function ProfileEditor({ profile, onSaved, onCancel }: { profile: DeveloperProfile; onSaved: () => void; onCancel: () => void }) {
  const [name, setName] = useState(profile.account.displayName)
  const [avatar, setAvatar] = useState(profile.account.avatar ?? 'robot')
  const [specialization, setSpecialization] = useState(profile.focus.specialization)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const options = profile.specializations ?? []
  const validSpecialization = !specialization || options.includes(specialization)
  async function save(event: React.SubmitEvent<HTMLFormElement>) {
    event.preventDefault(); setSaving(true); setError('')
    try {
      await request('/api/v1/profile', { method: 'PUT', body: JSON.stringify({ displayName: name.trim(), avatar, specialization, version: profile.account.version }) }, true)
      window.dispatchEvent(new Event('sensei-profile-updated'))
      feedback(t('Profile saved on the server.')); onSaved()
    } catch { const detail='Could not save your profile. Retry, or cancel and refresh the profile before editing again.';setError(detail) }
    finally { setSaving(false) }
  }
  return <form className="profile-editor" onSubmit={event => { void save(event) }} aria-labelledby="profile-edit-title" aria-busy={saving}>
    <h2 id="profile-edit-title">{t('Edit profile')}</h2>
    <fieldset disabled={saving}>
      <legend>{t('Avatar')}</legend>
      <div className="profile-avatar-options">{['robot', 'mentor'].map(option => <label key={option} data-selected={avatar === option}>
        <input type="radio" name="avatar" value={option} checked={avatar === option} onChange={() => setAvatar(option)} />
        <ProfileAvatar avatar={option} /><span>{t(option === 'robot' ? 'Robot' : 'Mentor')}</span>
      </label>)}</div>
      <label className="profile-name-field">{t('Display name')}<input autoFocus required maxLength={200} value={name} onChange={event => setName(event.target.value)} /></label>
      <SpecializationSelect disabled={saving} value={specialization} options={options} onChange={setSpecialization} />
      {!validSpecialization && <p>{t('Choose a specialization from the list to replace the previous text value.')}</p>}
    </fieldset>
    {error && <p role="alert">{t(error)}</p>}
    <div className="profile-editor-actions"><Button type="submit" aria-busy={saving} disabled={saving || !name.trim() || !validSpecialization}>{saving && <Spinner data-icon="inline-start" />}{t('Save profile')}</Button>
      <Button type="button" variant="secondary" disabled={saving} onClick={onCancel}>{t('Cancel')}</Button></div>
  </form>
}
