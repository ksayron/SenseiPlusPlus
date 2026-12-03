import { useResource } from './resource'
import { useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { admin } from './api'
import { Empty, ErrorNotice, Field, Loading, PageHeading } from './common'
import { dateTime, useAdminText } from './i18n'

export function HistoryPage() {
  const t = useAdminText(), [search, setSearch] = useState(''), [parameters] = useSearchParams(), target = parameters.get('targetId') ?? ''
  const history = useResource(() => admin.audit(search, target), `${search}:${target}`)
  return <><PageHeading title={t('History')}>{t('Review recorded content and account changes.')}</PageHeading><div className="admin-toolbar"><Field label={t('Search actions, people, or content')}><input type="search" value={search} onChange={e => setSearch(e.target.value)} /></Field></div><ErrorNotice message={history.error} retry={history.reload} />
    {history.loading && !history.data ? <Loading /> : <div className="admin-table-wrap" tabIndex={0}><table><caption className="sr-only">{t('History')}</caption><thead><tr><th>{t('When')}</th><th>{t('Who')}</th><th>{t('Action')}</th><th>{t('Target')}</th><th>{t('Details')}</th></tr></thead><tbody>{history.data?.map(entry => <tr key={entry.id}><td>{dateTime(entry.recordedAt)}</td><td>{entry.actor}</td><td>{t(entry.action.replace(/([a-z])([A-Z])/g, '$1 $2'))}</td><td><strong>{entry.target}</strong><small>{t(entry.targetType)}</small></td><td>{entry.details && <details><summary>{t('Details')}</summary><p>{entry.details}</p></details>}</td></tr>)}</tbody></table>{history.data?.length === 0 && <Empty>{t('No recorded actions match this search.')}</Empty>}</div>}
  </>
}
