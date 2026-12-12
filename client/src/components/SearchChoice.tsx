import { lazy, Suspense, type ComponentProps } from 'react'
import { PendingIndicator, Skeleton } from './ui/loading'

const Picker = lazy(() => import('./SearchChoiceField'))

// The editor and Add member dialog are optional. Keep combobox internals out
// of the app shell and reserve the same row while its chunk loads.
export function SearchChoice(props: ComponentProps<typeof Picker>) {
  return <Suspense fallback={<div className={props.className}>
    <span>{props.label}</span>
    <span className="relative flex h-10 items-center">
      <Skeleton className="absolute inset-0" /><PendingIndicator label={props.label} />
    </span>
  </div>}>
    <Picker {...props} />
  </Suspense>
}
