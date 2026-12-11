import type { ReactNode } from 'react'
import { Navigate } from 'react-router-dom'
import { useAccount } from './AccountContext'

export function PersonalRoute({ children }: { children: ReactNode }) {
  return useAccount().accountType === 'Work' ? <Navigate to="/learn" replace /> : children
}
