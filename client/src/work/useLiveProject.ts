import { useCallback, useEffect, useState } from 'react'

// Keep form drafts while revalidating; discard privileged data on any failed read.
export function useLiveProject<T>(loader: () => Promise<T>, key: string) {
  const [revision, setRevision] = useState(0)
  const [state, setState] = useState<{ key: string; data?: T; error?: string; checking: boolean }>({ key, checking: true })
  const reload = useCallback(() => {
    setState(value => ({ ...value, checking: true }))
    setRevision(value => value + 1)
  }, [])
  useEffect(() => {
    let alive = true
    loader().then(data => { if (alive) setState({ key, data, checking: false }) })
      .catch(() => { if (alive) setState({ key, error: 'Could not load project. Refresh the project to try again.', checking: false }) })
    return () => { alive = false }
  }, [loader, key, revision])
  useEffect(() => {
    const refresh = () => { if (!document.hidden) reload() }
    window.addEventListener('focus', refresh)
    document.addEventListener('visibilitychange', refresh)
    return () => { window.removeEventListener('focus', refresh); document.removeEventListener('visibilitychange', refresh) }
  }, [reload])
  return { data: state.key === key ? state.data : undefined, error: state.key === key ? state.error : undefined,
    checking: state.key !== key || state.checking, reload }
}
