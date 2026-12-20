import { Toast } from '@base-ui/react/toast'
import { useCallback } from 'react'

export function useClearNotice() {
  const { close } = Toast.useToastManager()
  return useCallback(() => close('operation-result'), [close])
}

export function useNotify() {
  const { add } = Toast.useToastManager()
  return useCallback((type: 'error' | 'success', title: string) => {
    // Replace stale results when an action is retried. The local error remains
    // readable at its control after the live notification has disappeared.
    add({ id: 'operation-result', type, title, priority: type === 'error' ? 'high' : 'low', timeout: type === 'error' ? 8500 : 3500 })
  }, [add])
}
