import { LoaderCircle } from 'lucide-react'
import { useEffect, useRef, type ReactNode } from 'react'

export function Loading({ label, children, modal = false, shape = 'line' }: { label: string; children?: ReactNode; modal?: boolean; shape?: 'line' | 'panel' | 'workspace' }) {
  const ref = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    if (!modal) return
    const dialog = ref.current
    dialog?.showModal()
    return () => dialog?.close()
  }, [modal])
  if (!modal && shape !== 'line') return <div className="agent-skeleton-region" data-preview-shape={shape} role="status" aria-label={label}>
    <div className="agent-skeleton-heading" aria-hidden="true"><LoaderCircle size={19} /><span data-slot="skeleton" /></div>
    <div className="agent-skeleton-grid" aria-hidden="true">
      {shape === 'workspace' && <div className="agent-skeleton-card"><span data-slot="skeleton" /><span data-slot="skeleton" /><span data-slot="skeleton" /></div>}
      <div className="agent-skeleton-card"><span data-slot="skeleton" /><span data-slot="skeleton" /><span data-slot="skeleton" /></div>
    </div>
  </div>
  const body = <div className="agent-loading">
    <div role="status" aria-label={label}>
      <LoaderCircle aria-hidden size={19} />
      <span aria-hidden data-slot="skeleton" />
    </div>
    {children}
  </div>
  return modal ? <dialog ref={ref} aria-label={label} className="review-wait loading-dialog" onCancel={e => e.preventDefault()}>
    <div className="trace-card"><h2>{label}</h2>{body}</div>
  </dialog> : body
}
