import { createContext, useContext } from 'react'

import type { Account as SharedAccount } from '@sensei/web-contracts'
export type Account = SharedAccount & { avatar?: 'robot' | 'mentor' }
export const AccountContext = createContext<Account | null>(null)
export function useAccount() {
  const value = useContext(AccountContext)
  if (!value) throw new Error('Account context is required')
  return value
}
