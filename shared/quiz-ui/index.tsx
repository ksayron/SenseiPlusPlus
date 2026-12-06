import type { ReactNode } from 'react'

export function QuizProgress({ count, current, label, className = 'quiz-progress', answered, onSelect, disabled = false }: {
  count: number; current: number; label: string; className?: string; answered?: boolean[]; onSelect?: (index: number) => void; disabled?: boolean
}) {
  return <div className={className} aria-label={label}>{Array.from({ length: count }, (_, i) => onSelect
    ? <button type="button" key={i} aria-current={i === current ? 'step' : undefined} aria-label={`${label} ${i + 1}`} data-answered={answered?.[i] || undefined} disabled={disabled} onClick={() => onSelect(i)}>{i + 1}</button>
    : <span key={i} className={i <= current ? 'is-reached' : ''} aria-current={i === current ? 'step' : undefined}>{i + 1}</span>)}</div>
}

export function SaveIndicator({ text, icon }: { text: string; icon?: ReactNode }) {
  return <span className="quiz-save-state" role="status">{icon}{text}</span>
}

export function FeedbackPanel({ children, className = 'quiz-feedback' }: { children: ReactNode; className?: string }) {
  return <section className={className} aria-live="polite">{children}</section>
}

export function QuizWorkspace({ context, children }: { context: ReactNode; children: ReactNode }) {
  return <div className="quiz-workspace"><section className="quiz-context">{context}</section><section className="quiz-answer">{children}</section></div>
}

export function AnswerField({ id, label, value, onChange, disabled, maxLength = 6000 }: {
  id: string; label: string; value: string; onChange: (value: string) => void; disabled?: boolean; maxLength?: number
}) {
  return <div className="quiz-answer-field"><label htmlFor={id}>{label}</label><textarea id={id} value={value} onChange={e => onChange(e.target.value)} disabled={disabled} maxLength={maxLength} rows={9} /></div>
}
