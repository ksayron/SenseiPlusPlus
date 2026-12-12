import type { ComponentProps } from 'react'
import { LoaderCircle } from 'lucide-react'
import { cn } from 'cn'
import './loading.css'

export function Skeleton({ className, ...props }: ComponentProps<'span'>) {
  return <span data-slot="skeleton" className={cn('spp-skeleton', className)} {...props} aria-hidden="true" />
}

export function Spinner({ className, ...props }: ComponentProps<typeof LoaderCircle>) {
  return <LoaderCircle data-slot="spinner" className={cn('spp-spinner', className)} {...props} aria-hidden="true" />
}

export function PendingIndicator({ label }: { label: string }) {
  return <span className="spp-pending" role="status">
    <Spinner />
    <span className="sr-only">{label}</span>
  </span>
}

type Layout = 'rows' | 'cards' | 'detail' | 'form' | 'editor'

export function LoadingState({ label, layout = 'rows', className }: { label: string; layout?: Layout; className?: string }) {
  return <div className={cn('spp-loading', className)} data-slot="loading-state" data-layout={layout} role="status">
    <span className="sr-only">{label}</span>
    <div className="spp-loading-shapes" aria-hidden="true">
      {Array.from({ length: layout === 'detail' || layout === 'editor' ? 1 : 3 }, (_, index) =>
        <div className="spp-loading-group" key={index}>
          <Skeleton className="spp-loading-title" />
          <Skeleton className="spp-loading-line" />
          {layout === 'cards' || layout === 'detail' || layout === 'editor' ? <Skeleton className="spp-loading-line spp-loading-line-short" /> : null}
          {layout === 'detail' && <Skeleton className="spp-loading-block" />}
        </div>,
      )}
    </div>
    <span className="spp-loading-marker"><Spinner /></span>
  </div>
}
