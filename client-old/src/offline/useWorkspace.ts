import { useEffect, useState } from 'react'
import { getOwnerId } from '../api'
import { workspace } from './store'
import type { Workspace } from './types'

export function useWorkspace() {
  const owner = getOwnerId()
  const [value, setValue] = useState<Workspace>()
  useEffect(() => {
    let active = true
    const load = () => { void workspace(owner).then(next => { if (active) setValue(next) }).catch(() => undefined) }
    load(); window.addEventListener('sensei-offline-change', load)
    return () => { active = false; window.removeEventListener('sensei-offline-change', load) }
  }, [owner])
  return value
}
