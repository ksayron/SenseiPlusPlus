import { useCallback, useEffect, useState } from 'react'

// Keep form drafts while revalidating; discard privileged data on any failed read.
export function useLiveProject<T>(loader: (signal: AbortSignal) => Promise<T>, key: string) {
  const [revision, setRevision] = useState(0)
  const [state, setState] = useState<{ key: string; data?: T; error?: string; checking: boolean; background?: boolean }>({ key, checking: true })
  const check = useCallback((background: boolean) => {
    setState(value => ({ ...value, checking: true, background: background && (!value.checking || value.background) }))
    setRevision(value => value + 1)
  }, [])
  useEffect(() => {
    let alive = true
    const controller = new AbortController()
    loader(controller.signal).then(data => { if (alive) setState({ key, data, checking: false }) })
      .catch(() => { if (alive) setState({ key, error: 'Could not load project. Refresh the project to try again.', checking: false }) })
    return () => { alive = false; controller.abort() }
  }, [loader, key, revision])
  useEffect(() => {
    const refresh = () => { if (!document.hidden) check(true) }
    window.addEventListener('focus', refresh)
    document.addEventListener('visibilitychange', refresh)
    return () => { window.removeEventListener('focus', refresh); document.removeEventListener('visibilitychange', refresh) }
  }, [check])
  const reload = useCallback(() => check(false), [check])
  return { data: state.key === key ? state.data : undefined, error: state.key === key ? state.error : undefined,
    checking: state.key !== key || state.checking, background: state.key === key && !!state.background, reload }
}
