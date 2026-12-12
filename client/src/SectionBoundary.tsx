import { Component, type ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { t, useLocale } from './i18n'
import { Alert, AlertTitle } from './components/ui/alert'
import { Button } from './components/ui/button'

function RecoveryActions({ onRetry }: { onRetry?: () => void }) {
  const ru = useLocale() === 'ru'
  return <Alert variant="destructive">
    <AlertTitle>{ru ? 'Не удалось открыть раздел.' : 'Could not open this section.'}</AlertTitle>
    <div className="flex flex-wrap items-center gap-2">
      {onRetry && <Button variant="outline" onClick={onRetry}>{t('Try again')}</Button>}
      <Button variant="outline" onClick={() => window.location.reload()}>{ru ? 'Перезагрузить страницу' : 'Reload page'}</Button>
    </div>
  </Alert>
}

// A failed dynamic import may stay rejected in both React.lazy and the browser's
// module map. Never reload automatically: unrelated sections may contain drafts.
export class SectionBoundary extends Component<{ children: ReactNode; resetKey: string }> {
  state = { failed: false, chunk: false, resetKey: this.props.resetKey }
  static getDerivedStateFromProps(props: { resetKey: string }, state: { resetKey: string }) {
    return props.resetKey === state.resetKey ? null : { failed: false, resetKey: props.resetKey }
  }
  static getDerivedStateFromError(error: unknown) {
    const chunk = error instanceof Error && /dynamically imported module|module script|loading chunk|importing a module|chunkloaderror/i.test(error.name + ' ' + error.message)
    return { failed: true, chunk }
  }
  render() {
    if (!this.state.failed) return this.props.children
    return <RecoveryActions onRetry={this.state.chunk ? undefined : () => this.setState({ failed: false })} />
  }
}

// For routes outside the signed-in shell, including company and interview links.
export function RouteRecovery() {
  useLocale()
  return <main className="auth-shell"><section className="auth-form-panel">
    <RecoveryActions />
    <Link to="/">{t('Home')}</Link>
  </section></main>
}
