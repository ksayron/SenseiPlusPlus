import { useState } from 'react'
import { Popover } from '@base-ui/react/popover'
import { Button } from '../components/ui/button'
import '../components/context-help.css'
import { Bot, CalendarClock, FileCode2, Info, MessageSquareText, ScanSearch, UserRound, Zap } from 'lucide-react'
import { dateTime, number, t } from '../i18n'
import { Accordion, AccordionContent, AccordionItem, AccordionTrigger } from '../components/ui/accordion'
import { Badge } from '../components/ui/badge'
import { Card, CardContent, CardHeader } from '../components/ui/card'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '../components/ui/tabs'

export type Summary = { id: string; title: string; summary: string; mode?: string; contextAccess?: string }
import { VerificationSummary, type VerificationResult } from '@sensei/quiz-ui'
export type Detail = Summary & { verification?: VerificationResult | null; fileChanges?: FileChange[] | null; contextWarningAccepted?: boolean; externalContext?: { approvedAt: string; sources: { url: string; title: string; author: string; revision: string; fetchedAt: string; text: string; limitations: string[] }[] } | null; organizationId?: string; projectId?: string; repositoryId?: string; checkRevision?: number; fingerprint?: string; authorName?: string; authorActive?: boolean; submittedAt?: string; completedAt?: string | null; sendingConfirmedAt?: string | null; detailsExpireAt?: string; detailsExpired?: boolean; model?: string; assisted?: boolean; answerAware?: boolean; review?: { revision?: number; rulesRevision?: number; limitations: string[]; findings: { id: string; path: string; sourceLine: number; severity: string; confidence: string; message: string; reason: string; suggestedAction: string; resolution: string; explanation: string; limitations: string[] }[] } | null; questions?: { id: string; prompt: string; answer: string; score: number | null; feedback: string; criterion: string }[] | null }



// Store interaction state only. A refresh must discard and reauthorize all report content.
export type ReadingState = { tab?: string; findings?: string[]; questions?: string[]; sources?: string[] }
type Change = (next: ReadingState) => void
const when = (value: string) => dateTime(value, {dateStyle:'medium', timeStyle:'short'})

type FileChange = { path: string; added: number; removed: number; summary?: string | null }

function ChangedFile({file}: {file: FileChange}) {
  const [open, setOpen] = useState(false)
  return <Popover.Root open={open} onOpenChange={setOpen}>
    <Popover.Trigger openOnHover delay={120} onFocus={event => {
      if (event.currentTarget.matches(':focus-visible')) setOpen(true)
    }} onBlur={() => setOpen(false)} render={<Button type="button" variant="outline" size="sm" className="max-w-full"/>}>
      <FileCode2 aria-hidden="true"/><span dir="auto" className="truncate">{file.path}</span>
    </Popover.Trigger>
    <Popover.Portal>
      <Popover.Positioner className="context-help-position" side="bottom" sideOffset={6} collisionPadding={12}>
        <Popover.Popup initialFocus={false} finalFocus={false} className="context-help-popup wrap-anywhere" aria-label={file.path}>
          <div className="font-mono text-xs">{file.path} (+{file.added} / -{file.removed})</div>
          {file.summary && <div className="mt-1">{file.summary}</div>}
        </Popover.Popup>
      </Popover.Positioner>
    </Popover.Portal>
  </Popover.Root>
}

function Submission({report: r, view, change}: {report:Detail; view: ReadingState; change: Change}) {
  return <div className="review-submission">
    <h4>{t('Submission timeline')}</h4>
    <dl className="report-metadata">
      <dt>{t('Developer-reported completion')}</dt><dd>{r.completedAt ? when(r.completedAt) : t('Not recorded')}</dd>
      <dt>{t('Developer-reported sending confirmation')}</dt><dd>{r.sendingConfirmedAt ? when(r.sendingConfirmedAt) : t('Not recorded')}</dd>
      <dt>{t('Received by server')}</dt><dd>{when(r.submittedAt!)}</dd>
    </dl>
    {r.fingerprint && <>
      <h4>{t('Submission attributes')}</h4>
      <dl className="report-metadata">
        <dt>{t('Company ID')}</dt><dd>{r.organizationId}</dd><dt>{t('Project ID')}</dt><dd>{r.projectId}</dd>
        <dt>{t('Repository ID')}</dt><dd>{r.repositoryId}</dd><dt>{t('Check revision')}</dt><dd>{r.checkRevision}</dd>
        <dt>{t('Staged fingerprint')}</dt><dd><code>{r.fingerprint}</code></dd>
        {r.review && <><dt>{t('Review revision')}</dt><dd>{r.review.revision}</dd>
          <dt>{t('Project rules revision')}</dt><dd>{r.review.rulesRevision}</dd></>}
      </dl>
    </>}
    {r.externalContext && <section className="report-context">
      <h4>{t('Approved task context')}</h4>
      <p>{t('The report preserves the approved source text. GitLab may now contain a newer version.')}</p>
      {r.externalContext.approvedAt && <p>{t('Context approved')}: {when(r.externalContext.approvedAt)}</p>}
      {r.contextWarningAccepted && <p>{t('Sending was confirmed for this historical snapshot.')}</p>}
      <Accordion multiple value={view.sources ?? []} onValueChange={values=>change({sources:values as string[]})}>
        {r.externalContext.sources.map((source,i)=><AccordionItem key={i} value={String(i)}>
          <AccordionTrigger><span>{source.title}</span></AccordionTrigger>
          <AccordionContent>
            <a href={source.url} target="_blank" rel="noreferrer">{t('Open source in GitLab')}</a>
            <p>{source.author || t('Author unavailable')} · {t('Source version')}: {source.revision}</p>
            <p>{t('Fetched at')}: {when(source.fetchedAt)}</p>
            <pre className="report-context-text">{source.text}</pre>
            {!!source.limitations.length && <><p>{t('Source coverage is limited. Only selected text is included.')}</p><ul>{source.limitations.map((x,n)=><li key={n}>{x}</li>)}</ul></>}
          </AccordionContent>
        </AccordionItem>)}
      </Accordion>
    </section>}
  </div>
}

function Findings({review, view, change}: {review:NonNullable<Detail['review']>; view:ReadingState; change:Change}) {
  const {findings, limitations}=review
  return <>
    <h4 className="sr-only">{t('Unresolved review findings')}</h4>
    <div className="review-scope">
      <Info size={16} aria-hidden="true"/>
      <div><p>{t('Review reported by the agent. Findings are model suggestions.')}</p>
        {!!limitations.length && <><strong>{t('Review limitations')}</strong><ul>{limitations.map((x,i)=><li key={i}>{x}</li>)}</ul></>}
      </div>
    </div>
    {!findings.length ? <p>{t('No unresolved findings were submitted.')}</p> :
      <Accordion multiple value={view.findings ?? [findings[0].id]} onValueChange={values=>change({findings:values as string[]})}>
        {findings.map(f=><AccordionItem key={f.id} value={f.id}>
          <AccordionTrigger>
            <span className="review-topic">
              <span className="review-flags">
                <Badge variant="outline" data-severity={f.severity}>{t(f.severity==='High'?'High severity':f.severity==='Medium'?'Medium severity':f.severity==='Low'?'Low severity':'Information')}</Badge>
                <span>{t(f.confidence==='High'?'High confidence':f.confidence==='Medium'?'Medium confidence':'Low confidence')}</span>
                <Badge variant="secondary">{t(f.resolution==='Disputed'?'Disputed':'Left unchanged')}</Badge>
              </span>
              <strong>{f.message}</strong>
              <span className="review-location"><FileCode2 aria-hidden="true"/><code>{f.path}</code><span>{t('Preview line')} {f.sourceLine}</span></span>
            </span>
          </AccordionTrigger>
          <AccordionContent>
            <p className="report-prose">{f.reason}</p>
            <h5>{t('Suggested action')}</h5><p className="report-prose">{f.suggestedAction}</p>
            {!!f.limitations.length && <ul>{f.limitations.map((x,i)=><li key={i}>{x}</li>)}</ul>}
            <h5>{t('Developer explanation')}</h5><p className="report-prose">{f.explanation}</p>
          </AccordionContent>
        </AccordionItem>)}
      </Accordion>}
  </>
}

function Questions({report:r,view,change}:{report:Detail;view:ReadingState;change:Change}) {

  return <>
    <div className="review-scope"><Info size={16} aria-hidden="true"/><div>
      <p>{t('AI assessment reported by the agent. Limited to the questions in this check.')}</p>
      <p>{t(r.assisted?'Assistance used':'No assistance reported')}{r.answerAware && <> · {t('Answer previously reviewed')}</>}</p>
      {!r.detailsExpired && r.verification && <VerificationSummary result={r.verification} t={t} />}
      {!r.detailsExpired && r.detailsExpireAt && <p>{t('Questions and answers available until {time}', {time:when(r.detailsExpireAt)})}</p>}
    </div></div>
    {r.detailsExpired ? <p role="status">{t(r.mode==='Reviewed'?'The report details have expired. The summary remains available.':'The retention period for questions and answers has ended. The summary remains available.')}</p> : !r.questions?.length ? <p>{t('No questions were submitted.')}</p> :
      <Accordion multiple value={view.questions ?? [r.questions[0].id]} onValueChange={values=>change({questions:values as string[]})}>
        {r.questions.map((q,i)=><AccordionItem key={q.id} value={q.id}>
          <AccordionTrigger>
            <span className="review-question-number">{i+1}</span><strong>{q.prompt}</strong>
            <Badge variant="secondary">{q.score===null?t('Unassessed'):number(q.score,{style:'percent',maximumFractionDigits:0})}</Badge>
          </AccordionTrigger>
          <AccordionContent>
            <h5>{t('Final answer')}</h5><p className="report-prose">{q.answer}</p>
            <h5>{t('AI feedback')}</h5><p className="report-prose">{q.feedback}</p>
            <h5>{t('Assessment criterion')}</h5><p className="report-prose">{q.criterion}</p>
          </AccordionContent>
        </AccordionItem>)}
      </Accordion>}
  </>
}

export function ReportReader({report:r,view,change}:{report:Detail;view:ReadingState;change:Change}) {
  if(r.contextAccess) return <article className="report-detail" aria-label={t('GitLab context unavailable')}>
    <h3>{t('GitLab context unavailable')}</h3>
    <p role="status">{t(r.contextAccess==='Unavailable'?'Could not verify GitLab source access. Try refreshing reports again.':'This report uses restricted GitLab context. Connect GitLab and check source access, then refresh reports.')}</p>
  </article>
  const hotfix=r.mode==='HOTFIX'
  const tab=view.tab==='details' ? 'details' : r.review && view.tab!=='questions' ? 'findings' : hotfix ? 'details' : 'questions'
  const details=<Submission report={r} view={view} change={change}/>
  return <article className="report-detail" aria-label={r.title}>
    <Card>
      <CardHeader className="review-head">
        <h3>{r.title}</h3>
        {r.submittedAt && <div className="review-byline">
          {r.authorName && <span><UserRound/>{r.authorName}{r.authorActive===false && <> · {t('Former Work account')}</>}</span>}
          <span><CalendarClock/><time dateTime={r.submittedAt} title={t('Received by server')}>{when(r.submittedAt)}</time></span>
          {!hotfix && r.model && <span><Bot/>{r.model}</span>}
        </div>}
        <p className="report-prose">{r.summary}</p>
        {!!r.fileChanges?.length && !r.detailsExpired && !hotfix && <section className="min-w-0">
          <h4 className="mb-2 text-sm font-medium">{t('Changed files')} <Badge variant="secondary">{r.fileChanges.length}</Badge></h4>
          <div className="flex flex-wrap gap-2">{r.fileChanges.map(file => <ChangedFile key={file.path} file={file}/>)}</div>
        </section>}
        {hotfix && <div className="review-scope"><Zap size={16}/><div><strong>{t('HOTFIX / unchecked')}</strong><p>{t('Code review and questionnaire were bypassed for this HOTFIX.')}</p></div></div>}
      </CardHeader>
      {r.submittedAt && <CardContent>
        {hotfix ? details : <Tabs value={tab} onValueChange={value=>change({tab:String(value)})}>
          <TabsList variant="line" aria-label={t('Report sections')}>
            {r.review && <TabsTrigger value="findings"><ScanSearch/>{t('Findings')}<Badge variant="secondary">{r.review.findings.length}</Badge></TabsTrigger>}
            <TabsTrigger value="questions"><MessageSquareText/>{t('Questions')}{!r.detailsExpired && <Badge variant="secondary">{r.questions?.length ?? 0}</Badge>}</TabsTrigger>
            <TabsTrigger value="details"><Info/>{t('Details')}</TabsTrigger>
          </TabsList>
          {r.review && <TabsContent value="findings"><Findings review={r.review} view={view} change={change}/></TabsContent>}
          <TabsContent value="questions"><Questions report={r} view={view} change={change}/></TabsContent>
          <TabsContent value="details">{details}</TabsContent>
        </Tabs>}
      </CardContent>}
    </Card>
  </article>
}
