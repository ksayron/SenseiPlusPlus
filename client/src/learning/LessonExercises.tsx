import { useSearchParams } from 'react-router-dom'
import { useContext, useId, useRef, useState } from 'react'
import { CheckCircle2, CircleX, RotateCcw, Trophy } from 'lucide-react'
import { Button } from '../components/ui/button'
import { Card } from '../components/ui/card'
import { Input } from '../components/ui/input'
import { getOwnerId } from '../api'
import { PendingLessonAward, useLessonScore, percentOf, saveLessonScore } from './lessonScore'
import { matches, type Language, type LessonSet } from './lessonSets'

export const exerciseAnchor = 'lesson-exercises'
export const exerciseTitle = { en: 'Lesson exercises', ru: 'Задания по материалу' }

const labels = {
  en: { question: 'Question', check: 'Check answer', next: 'Next question', retry: 'Try again', right: 'Correct', wrong: 'Incorrect', answer: 'Answer', total: 'Correct in this attempt' },
  ru: { question: 'Вопрос', check: 'Проверить ответ', next: 'Следующий вопрос', retry: 'Пройти ещё раз', right: 'Верно', wrong: 'Неверно', answer: 'Ответ', total: 'Верно за эту попытку' },
}

// An optional, local self-check. No reading updates, Practice runs or knowledge scores.
export function LessonExercises({ set, locale }: { set: LessonSet; locale: Language }) {
  const [owner] = useState(getOwnerId)
  const [notSaved, setNotSaved] = useState(false)
  const best = useLessonScore(set)
  const pending = useContext(PendingLessonAward)
  const [query] = useSearchParams()
  const [earned, setEarned] = useState(false)
  const name = useId()
  const prompt = useRef<HTMLLegendElement>(null)
  const feedback = useRef<HTMLDivElement>(null)
  const [index, setIndex] = useState(0)
  const [value, setValue] = useState('')
  const [checked, setChecked] = useState(false)
  const [correct, setCorrect] = useState(0)
  const question = set.questions[index]
  const last = index === set.questions.length - 1
  const ok = checked && matches(question, value)
  const answer = 'options' in question ? question.options[question.correct][locale] : question.answer
  const copy = labels[locale]

  function advance() {
    setChecked(false)
    setValue('')
    setIndex(last ? 0 : index + 1)
    if (last) setCorrect(0)
    requestAnimationFrame(() => prompt.current?.focus())
  }

  return <section className="lesson-exercises" lang={locale} aria-labelledby={exerciseAnchor}>
    <h2 id={exerciseAnchor} tabIndex={-1}>{exerciseTitle[locale]}</h2>
    <p>{locale==='ru'?'Самопроверка сохраняется в этом браузере и не меняет оценку по теме.':'Self-check results stay in this browser and do not change the topic estimate.'}</p>
    {best !== null && <div className="lesson-best" data-gold={best === set.count} data-earned={earned}
      onAnimationEnd={() => setEarned(false)}>
      {best === set.count && <Trophy aria-hidden="true" size={19} />}
      <strong>{best === set.count ? (locale === 'ru' ? 'Всё верно' : 'All correct') : (locale === 'ru' ? 'Лучший результат' : 'Best result')} · {percentOf(best, set.count)}%</strong>
      <span>{locale === 'ru' ? 'В этом браузере' : 'In this browser'}</span>
    </div>}
    {notSaved && <p role="alert">{locale === 'ru' ? 'Не удалось сохранить результат в браузере.' : 'Could not save this result in the browser.'}</p>}
    <Card className="lesson-exercise-card">
      <form onSubmit={event => {
        event.preventDefault()
        if (checked || !value.trim()) return
        setChecked(true)
        requestAnimationFrame(() => feedback.current?.focus())
        const result = correct + Number(matches(question, value))
        setCorrect(result)
        const saved = saveLessonScore(owner, set, result)
        setNotSaved(!saved)
        if (saved === 'earned' && !window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
          setEarned(true)
          const course = query.get('course')
          if (course && pending) pending.current = { owner, course, bank: set }
        }
      }}>
        <fieldset key={index} disabled={checked}>
          <legend ref={prompt} tabIndex={-1}>
            <span>{copy.question} {index + 1} / {set.questions.length}</span>
            {question.prompt[locale]}
          </legend>
          {'options' in question ? question.options.map((option, i) =>
            <label className="lesson-choice" key={i}>
              <input type="radio" name={name} value={i} checked={value === String(i)} onChange={event => setValue(event.target.value)} />
              {option[locale]}
            </label>) : <Input autoComplete="off" spellCheck={false} autoCapitalize="none" maxLength={120}
              aria-label={copy.answer} value={value} onChange={event => setValue(event.target.value)} />}
        </fieldset>
        <div role="status" aria-atomic="true" ref={feedback} tabIndex={-1}>
          {checked && <div className="lesson-result" data-correct={ok}>
            <strong>{ok ? <CheckCircle2 size={16} /> : <CircleX size={16} />}{ok ? copy.right : copy.wrong}</strong>
            {!ok && <div>{copy.answer}: <b>{answer}</b></div>}
            <p>{question.why[locale]}</p>
            {!ok && question.block === undefined && <a className="lesson-review-link" href="#reading-block-0">{locale==='ru'?'Вернуться к материалу':'Return to the material'}</a>}
            {question.block !== undefined && <div><a className="lesson-review-link" href={'#reading-block-' + question.block}>{locale === 'ru' ? 'Проверить по материалу' : 'Review in the article'}</a></div>}
            {last && <b>{copy.total}: {correct} / {set.questions.length}</b>}
          </div>}
        </div>
        {checked
          ? <Button key="advance" type="button" variant="outline" onClick={advance}>{last ? <><RotateCcw size={16} />{copy.retry}</> : copy.next}</Button>
          : <Button key="check" type="submit" disabled={!value.trim()}>{copy.check}</Button>}
      </form>
    </Card>
  </section>
}
