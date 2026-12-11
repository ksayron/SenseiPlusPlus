import { createContext, useContext } from 'react'

import type { Account } from '@sensei/web-contracts'
export type { Account } from '@sensei/web-contracts'
export const AccountContext = createContext<Account | null>(null)
export function useAccount() {
  const value = useContext(AccountContext)
  if (!value) throw new Error('Account context is required')
  return value
}
