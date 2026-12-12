import { useCallback, useEffect, useState } from 'react'

export type ShellResource<T> = {
  data?: T
  error: boolean
  loading: boolean
  reload: () => void
}

// Never share a response between account keys. Same-key background refresh
// retains the displayed snapshot (and any editor attached to it) on failure.
export function useShellResource<T>(key: string | null, load: () => Promise<T>): ShellResource<T> {
  const [revision, setRevision] = useState(0)
  const reload = useCallback(() => setRevision(value => value + 1), [])
  const [result, setResult] = useState<{ key: string; revision: number; data?: T; error: boolean }>()
  useEffect(() => {
    if (key === null) {
      setResult(undefined)
      return
    }
    const activeKey = key
    let current = true
    async function run() {
      // Skip a disposed effect before issuing any requests, including StrictMode's first mount.
      await Promise.resolve()
      if (!current) return
      try {
        const data = await load()
        if (current) setResult({ key: activeKey, revision, data, error: false })
      } catch {
        if (current) setResult(old => ({ key: activeKey, revision, data: old?.key === key ? old.data : undefined, error: true }))
      }
    }
    void run()
    return () => { current = false }
  }, [key, revision, load])
  const snapshot = result?.key === key ? result : undefined
  const loading = key !== null && snapshot?.revision !== revision
  return { data: snapshot?.data, loading, error: !loading && !!snapshot?.error, reload }
}
