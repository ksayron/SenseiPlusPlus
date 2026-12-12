import { LoadingState } from '../components/ui/loading'
import { t, useLocale, intlLocale, number } from '../i18n'
import { useEffect, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { request } from '../api';
import { Button } from '../components/ui/button';
import { useLoad } from './useLoad';
import './code-checks.css';
import { isPreparedHistory } from './codeCheckPresentation';

type Impact = { conceptId: string; before: number | null; after: number | null; score: number | null; applied: boolean; observationId: string | null };
type Question = { id: string; conceptId: string; additionalConceptIds?: string[]; prompt: string; codeReference: string; rubric: string; answer: string; score: number | null; feedback: string };
type Check = { id: string; title: string; model: string; receivedAt: string; payload: { questions: Question[]; assisted: boolean }; impacts: Impact[] };
type Overview = {
  focus: { specialization: string; stack: string };
  checks: Check[];
  concepts: { conceptId: string; name: string; estimate: number | null; learningFamilies: number; codeChecks: number; available: boolean }[];
  recommendations: { id: string; name: string; reason: string }[];
};
const percent = (value: number | null) => value === null ? t('No estimate yet') : number(value, { style: "percent", maximumFractionDigits: 0 });

export function CodeChecks({ compact = false }: { compact?: boolean }) {
  useLocale();
  const [refresh, setRefresh] = useState(0);
  const [params] = useSearchParams();
  const selected = params.get('check');
  const state = useLoad(() => request<Overview>(`/api/v1/learning/code-checks${selected ? `?check=${encodeURIComponent(selected)}` : ''}`, undefined, true), `code-checks:${selected}:${refresh}`);
  useEffect(() => {
    const refreshWhenVisible = () => { if (!document.hidden) setRefresh(v => v + 1); };
    window.addEventListener('focus', refreshWhenVisible);
    const timer = window.setInterval(refreshWhenVisible, 15000);
    return () => { window.removeEventListener('focus', refreshWhenVisible); window.clearInterval(timer); };
  }, []);
  const data = state.data;
  const name = (id: string) => data?.concepts.find(c => c.conceptId === id)?.name ?? 'Concept';
  return <section className="learning-panel code-checks" aria-labelledby={compact ? 'recent-code-checks' : 'code-checks-title'}>
    <div className="code-checks-heading"><h2 id={compact ? 'recent-code-checks' : 'code-checks-title'}>{compact ? t("Recent code checks") : t("Code checks")}</h2>
      {compact ? <Link to="/practice/code-checks">{t("All checks")}</Link> : <Button variant="secondary" onClick={() => setRefresh(v => v + 1)}>{t("Refresh")}</Button>}</div>
    <p>{t("Synced code checks contribute to topic estimates. Review the saved questions, answers and feedback here.")}</p>
    {state.error && <p role="alert" className="learning-error">{t(state.error)}</p>}
    {!data && !state.error && <LoadingState label={t("Loading saved checks…")} layout="cards" />}
    {data && <>
      {data.checks.length === 0 && <p>{t("No code checks yet. In the Sensei++ sidebar in VS Code, choose the staged-code check, answer the questions, then sync your result.")}</p>}
      {(compact ? data.checks.slice(0, 3) : data.checks).map(check => <article className="code-check-entry" key={check.id}>
        {compact ? <><h3><Link to={`/practice/code-checks?check=${check.id}`}>{check.title}</Link></h3><p className="code-check-meta">{new Date(check.receivedAt).toLocaleString(intlLocale())} · {t(isPreparedHistory(check.model) ? "Saved code check" : "AI code check")}</p></> : <>
          <details open={selected === check.id}>
            <summary><strong>{check.title}</strong><span className="code-check-meta">{new Date(check.receivedAt).toLocaleString(intlLocale())}</span></summary>
            <p className="code-check-meta">{isPreparedHistory(check.model) ? t("Saved code check") : <>{t("AI code check · Client reported · ")}{check.model}</>}{check.payload.assisted ? t(" · Answered with assistance") : ''}</p>
            {check.payload.questions.map((q, index) => <section className="code-check-question" key={q.id}>
              <h4>{index + 1}. {q.prompt}</h4><p>{[q.conceptId, ...(q.additionalConceptIds ?? [])].map((id, index) => <span key={id}>{index > 0 && ' · '}<Link to={`/profile/concepts/${id}`}>{name(id)}</Link></span>)} · {q.score === null ? t("Insufficient context to assess") : t("Answer result: {v0}", { v0: percent(q.score) })}</p>
              <details><summary>{t("Code and assessment criteria")}</summary><pre><code>{q.codeReference}</code></pre><p>{q.rubric}</p></details>
              <h5>{t("Your answer")}</h5><p className="code-answer">{q.answer}</p><h5>{t("Feedback and next steps")}</h5><p>{q.feedback}</p>
            </section>)}
          </details>
        </>}
        <p className="code-check-meta">{t("Knowledge change when this check was synced")}</p><ul className="code-impact-list">{check.impacts.map(impact => <li key={impact.conceptId}>
          <Link to={`/profile/concepts/${impact.conceptId}`}>{name(impact.conceptId)}</Link><span>{percent(impact.before)} → {percent(impact.after)}</span>
          {!impact.applied && <small>{impact.score === null ? t("Insufficient context; knowledge unchanged.") : t("No new independent contribution from this stage.")}</small>}
        </li>)}</ul>
      </article>)}
    </>}
  </section>;
}
