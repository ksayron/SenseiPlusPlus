import { useCallback, useEffect, useRef, useState } from 'react'
export function useResource<T>(load: () => Promise<T>, key = '') {
  const loader = useRef(load)
  useEffect(() => { loader.current = load })
  const [revision, setRevision] = useState(0)
  const [state, setState] = useState<{ data?: T; error: string; loading: boolean }>({ error: '', loading: true })
  const reload = useCallback(() => setRevision(x => x + 1), [])
  useEffect(() => {
    let live = true
    setState(current => ({ ...current, loading: true, error: '' }))
    loader.current().then(data => { if (live) setState({ data, error: '', loading: false }) }).catch(error => {
      if (live) setState(current => ({ ...current, loading: false, error: error instanceof Error ? error.message : 'Could not load this page.' }))
    })
    return () => { live = false }
  }, [key, revision])
  return { ...state, reload }
}
