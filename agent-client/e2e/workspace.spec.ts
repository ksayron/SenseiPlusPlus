import { expect, test, type Page } from '@playwright/test'
import type { Quiz, ReviewRun, HotfixDraft, ExternalContextSnapshot, ExternalContextSource } from '../src/api'
import { readFileSync } from 'node:fs'
const ruMessages: Record<string, string> = JSON.parse(readFileSync(new URL('../src/i18n/ru.json', import.meta.url), 'utf8'))

const root = 'D:\\Projects\\Orders'
const source = 'diff --git a/Batch.cs b/Batch.cs\n--- a/Batch.cs\n+++ b/Batch.cs\n@@ -1,3 +1,7 @@\n+public async Task ProcessBatch(CancellationToken token)\n+{\n+    await using var scope = services.CreateAsyncScope();\n+    var worker = scope.ServiceProvider.GetRequiredService<BatchWorker>();\n+    await worker.Run(token);\n+}'
function quiz(): Quiz { return { id: '5b4cbab5-a79f-4645-9024-09059893c057', title: 'Batch processing scope', fingerprint: 'a'.repeat(64), model: 'Codex CLI', assisted: false, revision: 1, createdAt: '2026-12-06T09:00:00Z', completedAt: null, receipt: null, sourcePreview: { root, fingerprint: 'a'.repeat(64), files: ['Batch.cs'], sourceText: source }, questions: ['Why is a scope created for each batch?', 'When is the worker disposed?', 'What happens when processing is cancelled?', 'What changes if the worker becomes a singleton?'].map((prompt, i) => ({ id: String(i + 1), conceptId: 'topic', prompt, codeReference: '+    await using var scope = services.CreateAsyncScope();', answer: '', score: null, rubric: null, feedback: null })) } }
async function fixture(page: Page, options: { lostReply?: { method: string; ids: string[] }; noTargets?: boolean; previewGate?: Promise<void>; failOnce?: boolean; failureCode?: string; partialError?: string; reviewGate?: Promise<void>; questionsGate?: Promise<void>; failQuestions?: boolean; questionFailureCode?: string; staleContext?: boolean; multiFile?: boolean; conflict?: boolean; failGrade?: boolean; initial?: boolean; work?: boolean; failSecondPreview?: boolean; modelEnabled?: boolean; signedIn?: boolean; legacyRemotes?: boolean; review?: boolean; staleGeneration?: boolean; failKnowledge?: boolean; linkedKnowledge?: string[]; findings?: boolean; questionCount?: number; cliEnabled?: boolean; cliCheckErrors?: string[]; checkCliParams?: (method: string, params: Record<string, unknown>) => void; followup?: boolean; queued?: boolean; queueError?:string; grade?:number; context?: boolean } = {}) {
  let current = quiz(), generated = !!options.initial, previews = 0
  let signedIn = options.signedIn ?? true
  let preferredWorkModel: 'gateway' | 'codex_cli' = 'gateway'
  const state = () => ({ activeAccount: signedIn ? (options.work ? 'Work' : 'Personal') : null, workSupported: true,
    workProfile: { signedIn, displayName: 'Work Alex', issuer: 'http://127.0.0.1:5062/', preferredWorkModel },
    profile: { signedIn, displayName: 'Alex', ownerId: 'fixture', issuer: 'http://127.0.0.1:5062/' } })
  if (options.questionCount) current.questions = current.questions.slice(0, options.questionCount)
  const recipient = { repository: { organizationId: 'company', projectId: 'project', projectName: 'Orders team', repositoryId: 'repository', name: 'Orders', remote: 'https://gitlab.com/company/orders.git' }, model: { endpoint: 'https://model.example/v1/chat/completions', model: 'Company model', recipientRevision: 1, enabled: true }, rulesRevision: 3, matchedRemotes: ['upstream'], ...(options.cliEnabled ? { cliModel: { endpoint: 'cli://codex', model: 'Codex CLI', recipientRevision: 7, enabled: true } } : {}) }
  if (options.work) current = { ...current, work: recipient, sourcePreview: { ...current.sourcePreview!, workTargets: options.noTargets ? [] : [recipient], workRemotes: options.legacyRemotes ? undefined : [{ name: 'origin', identities: ['gitlab.com/fork/orders'], hasUnsupportedAddress: false }, { name: 'upstream', identities: ['gitlab.com/company/orders'], hasUnsupportedAddress: false }] } }
  if (options.review) current.sourcePreview = { ...current.sourcePreview!, complete: false, payloadDigest: 'safe-digest',
    review: { stageRevision: 'stage-one', selectedFiles: null, approvedOccurrences: [] },
    sourceText: source + '\n+token=***\n+token=***',
    entries: [{ path: 'Batch.cs', included: true, reason: null, occurrences: [{ id: 'first', line: 11, kind: 'sensitive_value', approved: false }, { id: 'second', line: 12, kind: 'sensitive_value', approved: false }] }, { path: 'logo.png', included: false, reason: 'binary', occurrences: [] }] }
  if (options.multiFile) current.sourcePreview = { ...current.sourcePreview!, files: ['Batch.cs', 'Helpers.cs'],
    sourceText: source + '\n' + ' first line\n'.repeat(100) + source.replaceAll('Batch.cs', 'Helpers.cs') }
  let reviewRun: ReviewRun | null = null, hotfix: HotfixDraft | null = null
  const contextSource: ExternalContextSource = { reference: { provider: 'gitlab', instanceId: '00000000-0000-0000-0000-000000000000', containerId: '700', kind: 'issue', resourceId: '1' }, url: 'https://gitlab.company.test/gitlab/company/orders/-/issues/1', title: 'Order batch requirements', author: 'project-lead', revision: 'revision-one', fetchedAt: '2026-12-08T10:00:00Z', text: 'Use a new scope for every batch.\nPreserve cancellation and authorization.', hash: 'a'.repeat(64), limitations: [] }
  const secondSource = { ...contextSource, reference: { ...contextSource.reference, resourceId: '2' }, title: 'Handle cancellation', url: contextSource.url.replace(/1$/, '2'), hash: 'b'.repeat(64) }
  let contextSnapshot: ExternalContextSnapshot | null = null
  const operations = new Map<string, unknown>()
  let reports = { delivery: null as null | { state: string; confirmedAt: string; error: string | null }, draft: null as null | { version: number; work: { title: string; summary: string }; personal: { title: string; summary: string }; workAttempted: boolean; personalAttempted: boolean; workReceipt: { path: string } | null }, personalImport: null as Quiz['receipt'], personalUpdates: [{ conceptId: 'topic', previousValue: .4, newValue: .5, feedback: 'Scope ownership is identified.', assistance: 'None', answerAware: false, state: 'Changed' }], authorized: false, authorizationUrl: null as string | null, authorizationExpiresAt: null as string | null, linkedPreview: false, privateReport: null as null | object, privateDigest: null as null | string, privateReceipt: null as null | { id: string; state: string } }
  await page.route('**/api/v1/**', async route => {
    const path = new URL(route.request().url()).pathname
    const body = route.request().postDataJSON() ?? {}
    if (body.method?.startsWith('work.')) { expect(options.work).toBe(true); body.method = body.method.slice(5) } else if (options.work && body.method && !['state', 'auth.login.auto', 'auth.logout.active'].includes(body.method)) throw new Error('Personal operation used by Work UI: ' + body.method)
    let value: unknown = {}
    if (path.endsWith('/bootstrap')) value = { token: 'fixture-browser-capability' }
    else {
      expect(route.request().headers()['x-sensei-session']).toBe('fixture-browser-capability')
      if (path.endsWith('/session')) value = { root, state: state() }
      else if (path.endsWith('/query')) {
        if (body.method === 'state') value = state()
        if (body.method === 'review.list') value = reviewRun ? [reviewRun] : []
        if (body.method === 'hotfix.list') value = hotfix ? [hotfix] : []
        if (body.method === 'review.get') value = reviewRun
        if (body.method === 'review.progress' && reviewRun) {
          const { id, revision, state, stage, progress } = reviewRun
          value = { id, revision, state, stage, progress }
        }
        if (body.method === 'hotfix.get') value = hotfix
        if (body.method === 'quiz.list') value = generated ? [current] : []
        if (body.method === 'quiz.get') value = current
        if (body.method === 'context.issues') value = options.context && !body.params.mine ? [{iid:4,title:'Watchlist task',locator:contextSource.url,instanceId:contextSource.reference.instanceId},{iid:2,title:secondSource.title,locator:secondSource.url,instanceId:contextSource.reference.instanceId}] : []
        if (body.method === 'context.saved') value = []
        if (body.method === 'context.providers') value = options.context ? [{ provider: 'gitlab', instanceId: contextSource.reference.instanceId, instance: 'https://gitlab.company.test/gitlab', kinds: ['issue', 'discussion', 'wiki', 'document'] }] : []
        if (body.method === 'report.get') value = reports
        if (body.method === 'quiz.inspect') {
          expect(body.params.occurrenceId).toBe('first')
          expect(body.params.review.approvedOccurrences).toEqual([])
          value = { sourceText: source + '\n+token=fixture-local-value\n+token=***' }
        }
        if (body.method === 'model.status') {
          options.checkCliParams?.(body.method, body.params)
          const error = options.cliCheckErrors?.shift()
          if (error) { await route.fulfill({ status: 409, json: { error } }); return }
          value = { ready: true }
        }
        if (body.method === 'quiz.preview') {
          if (options.previewGate) await options.previewGate
          if (options.review && body.params.review) {
            const review = body.params.review
            current.sourcePreview = { ...current.sourcePreview!, review,
              sourceText: review.selectedFiles && !review.selectedFiles.includes('Batch.cs') ? '' : source + (review.approvedOccurrences.includes('first') ? '\n+token=fixture-local-value\n+token=***' : '\n+token=***\n+token=***'),
              entries: current.sourcePreview!.entries!.map(f => f.path === 'logo.png' ? f : { ...f, included: (!review.selectedFiles || review.selectedFiles.includes('Batch.cs')), reason: review.selectedFiles && !review.selectedFiles.includes('Batch.cs') ? 'not_selected' : null,
                occurrences: f.occurrences.map(o => ({ ...o, approved: review.approvedOccurrences.includes(o.id) })) }) }
          }
          recipient.model.enabled = options.modelEnabled ?? true
          previews++
          if (options.failSecondPreview && previews > 1) { await route.fulfill({ status: 503, json: { error: 'service_connection_failed' } }); return }
          value = current.sourcePreview
        }
      } else if (path.endsWith('/operations')) {
        let error: string | null = null
        let result: unknown = null
        if (body.method === 'auth.login.auto') { signedIn = true; result = state() }
        if (body.method === 'auth.logout.active') { signedIn = false; result = { revoked: true } }
        if (body.method === 'context.resolve') result = body.params.resolve.locator === secondSource.url ? [secondSource] : [contextSource]
        if (body.method === 'context.capture') {
          if (options.staleContext) error = 'external_context_changed_during_capture'
          const selected = body.params.capture.sources.map((s: ExternalContextSource & { expectedHash: string }) => {
            const src = s.reference.resourceId === '2' ? secondSource : contextSource
            expect(s).toEqual({ reference: src.reference, expectedHash: src.hash })
            return src
          })
          contextSnapshot = { id: 'approved-context', ownerId: 'owner', organizationId: 'company', projectId: 'project', repositoryId: 'repository', approvedAt: '2026-12-08T10:01:00Z', sources: selected }; result = contextSnapshot
        }
        if (body.method === 'model.preference') { preferredWorkModel = body.params.provider; result = { preferredWorkModel } }
        if (body.method === 'model.test') { options.checkCliParams?.(body.method, body.params); result = { ready: true } }
        if (body.method === 'review.start') {
          options.checkCliParams?.(body.method, body.params)
          const model = body.params.selection?.provider === 'codex_cli' ? recipient.cliModel! : recipient.model
          if (contextSnapshot) expect(body.params.contextId).toBe(contextSnapshot.id)
          reviewRun = { id: 'review-fixture', root, source: current.sourcePreview!, binding: { ...recipient, model, contextNote: body.params.contextNote, externalContext: contextSnapshot, rules: { requests: [], limitations: [] } }, state: 'Prepared', revision: 1, createdAt: new Date().toISOString(), completedAt: null, error: null, findings: null, resolutions: null, limitations: null, quizId: null, frozen: false }; result = reviewRun
        }
        if (body.method === 'review.run') {
          expect(body.params.prepareQuestions).toBe(true)
          if (options.reviewGate) {
            reviewRun = { ...reviewRun!, state: 'Reviewing', stage: 'Analyze', progress: 25, revision: reviewRun!.revision + 1 }
            await options.reviewGate
          }
          reviewRun = { ...reviewRun!, state: 'Completed', stage: 'Done', error: null, progress: 100, completedAt: new Date().toISOString(), revision: reviewRun!.revision + 1, findings: options.findings ? [{ id: 'f1', path: 'Batch.cs', sourceLine: 7, severity: 'Low', kind: 'Clarity', confidence: 'Medium', message: 'Clarify the worker name', reason: 'The local name is ambiguous.', suggestedAction: 'Keep the project convention or clarify the name.', limitations: [], patch: { title: 'Minor naming edits', edits: [{ path: 'Batch.cs', sourceLine: 7, before: 'worker', after: 'batchWorker' }, { path: 'Helpers.cs', sourceLine: 12, before: 'worker', after: 'batchWorker' }] } }] : [], resolutions: [], limitations: options.review ? ['logo.png:binary'] : [] }; result = reviewRun
          if (options.questionsGate || options.failQuestions !== undefined) {
            reviewRun = { ...reviewRun, stage: 'Questions', progress: 80 }
            await options.questionsGate
            reviewRun = { ...reviewRun, stage: options.failQuestions ? 'QuestionsFailed' : 'Done',
              progress: options.failQuestions ? 80 : 100, quizId: options.failQuestions ? null : current.id,
              error: options.failQuestions ? (options.questionFailureCode ?? 'work_model_response_timeout') : null, revision: reviewRun.revision + 1 }
            options.failQuestions = false
            result = reviewRun
          }
        }
        if (body.method === 'review.run' && options.failOnce) {
          options.failOnce = false
          reviewRun = {...reviewRun!, state:'Failed', stage:'Analyze', progress:25, completedAt:null, error: options.failureCode ?? 'work_model_connection_refused', findings:null}
          error = options.failureCode === 'work_model_invalid_output' ? 'agent_operation_failed' : reviewRun.error
          result = null
        }
        if (body.method === 'review.run' && options.partialError) {
          reviewRun = { ...reviewRun!, state: 'Partial', stage: 'Context', progress: 50, error: options.partialError, completedAt: null }
          result = reviewRun
        }
        if (body.method === 'review.resolve') { reviewRun = { ...reviewRun!, resolutions: body.params.resolutions, revision: reviewRun!.revision + 1 }; result = reviewRun }
        if (body.method === 'review.questions') { generated = true; current = { ...current, reviewRunId: reviewRun!.id }; reviewRun = { ...reviewRun!, quizId: current.id }; result = current }
        if (body.method === 'hotfix.start') { if (contextSnapshot) expect(body.params.contextId).toBe(contextSnapshot.id); hotfix = { id: 'hotfix-fixture', root, source: current.sourcePreview!, binding: { repository: recipient.repository }, presentation: { title: '', summary: '' }, revision: 1, createdAt: new Date().toISOString(), attempted: false, receipt: null }; result = hotfix }
        if (body.method === 'hotfix.update') { hotfix = { ...hotfix!, presentation: body.params.presentation, revision: hotfix!.revision + 1 }; result = hotfix }
        if (body.method === 'hotfix.preview') result = { digest: 'hotfix-digest', payload: { schemaVersion: 2, mode: 'HOTFIX', externalContext: contextSnapshot, organizationId: 'company', projectId: 'project', repositoryId: 'repository', checkRevision: hotfix!.revision, fingerprint: current.fingerprint, presentation: hotfix!.presentation, questions: [] } }
        if (body.method === 'hotfix.send') { expect(body.params.confirmedUnchecked).toBe(true); hotfix = { ...hotfix!, attempted: true, receipt: { path: '/work?project=project&report=hotfix-fixture' } }; result = hotfix }
        if (body.method === 'quiz.generate') { if (options.staleGeneration) error = 'stage_changed_preview_again'; else generated = true }
        if (body.method === 'quiz.answers') {
          if (options.conflict) { error = 'code_check_revision_changed'; options.conflict = false }
          else current = { ...current, revision: current.revision + 1, assisted: body.params.assisted ?? current.assisted, questions: current.questions.map(q => ({ ...q, answer: body.params.answers[q.id] })) }
        }
        if (body.method === 'quiz.retake') { expect(body.params.id).toBe(current.id); current = { ...current, id:'fresh-attempt', revision:1, completedAt:null, questions:current.questions.map(q=>({...q,answer:'',feedback:null,score:null})) } }
        if (body.method === 'quiz.grade') {
          if (options.failGrade) error = 'codex_cli_failed'
          else {
            const firstHelpedPass = options.followup && !current.questions.some(q => q.followsUpQuestionId)
            current = { ...current, revision: current.revision + 1, pendingAssisted: false, completedAt: firstHelpedPass ? null : new Date().toISOString(), questions: current.questions.map(q => ({ ...q, score: options.grade ?? .75, rubric: 'A scoped worker is disposed after its batch.', feedback: 'The scope lifetime is identified. Explain asynchronous disposal too.' })) }
            if (firstHelpedPass) current.questions.push({ ...quiz().questions[0], id: 'fresh-case', followsUpQuestionId: current.questions[0].id, prompt: 'What happens if the second batch reuses a disposed worker?', assistanceUsed: false, answerAware: false })
          }
        }
        if (body.method === 'quiz.sync') current = { ...current, receipt: { id: current.id, digest: 'fixture', path: '/learn/code-checks/' + current.id } }
        if (options.linkedKnowledge && typeof body.method === 'string') options.linkedKnowledge.push(body.method)
        if (body.method === 'report.generate') { reports = { ...reports, ...(options.linkedKnowledge && { authorizationUrl: 'https://localhost/settings?knowledgeRequest=old', authorizationExpiresAt: '2020-01-01T00:00:00Z' }), draft: { version: 1, work: { title: 'Batch scope', summary: 'Added a separate scope and asynchronous disposal for each batch.' }, personal: { title: 'Batch scope', summary: 'Added a separate scope and asynchronous disposal for each batch.' }, workAttempted: false, personalAttempted: false, workReceipt: null } }; result = reports }
        if (body.method === 'report.update') { reports = { ...reports, draft: { ...reports.draft!, work: body.params.work, personal: body.params.personal, version: reports.draft!.version + 1 } }; result = reports }
        if (body.method === 'report.preview') result = { contextFreshness: contextSnapshot ? { changed: true } : null, digest: 'preview-digest', payload: { externalContext: body.params.destination === 'Work' ? contextSnapshot : null, presentation: body.params.destination === 'Work' ? reports.draft!.work : reports.draft!.personal, model: current.model, completedAt: current.completedAt, assisted: current.assisted,
          questions: current.questions.map(q => body.params.destination === 'Work' ? { id: q.id, prompt: q.prompt, answer: q.answer, score: q.score, feedback: q.feedback, criterion: q.rubric, conceptIds: [q.conceptId] } : q),
          ...(body.params.destination === 'Personal' ? { experienceUpdates: reports.personalUpdates } : { schemaVersion: current.reviewRunId ? 2 : 1, organizationId: 'company', projectId: 'project', repositoryId: 'repository', checkRevision: current.revision, fingerprint: current.fingerprint, answerAware: true,
            ...(reviewRun ? { mode: 'Reviewed', review: { id: reviewRun.id, revision: reviewRun.revision, rulesRevision: 3, limitations: reviewRun.limitations, findings: reviewRun.findings!.filter(f => reviewRun!.resolutions!.find(r => r.findingId === f.id)?.state !== 'Fixed').map(f => { const r = reviewRun!.resolutions!.find(r => r.findingId === f.id)!; const { patch: _patch, kind: _kind, ...finding } = f; return { ...finding, resolution: r.state, explanation: r.explanation } }) } } : {}) }) } }
        if (body.method === 'report.send') {
          if (body.params.destination === 'Work') reports = { ...reports, draft: { ...reports.draft!, workAttempted: true, workReceipt: options.queued ? null : { path: '/work?project=project&report=' + current.id } }, delivery: options.queued ? { state: 'Waiting', confirmedAt: '2026-12-07T09:00:00Z', error: options.queueError ?? 'work_report_send_failed' } : null }
          else { current = { ...current, receipt: { id: current.id, digest: 'fixture', path: '/learn/code-checks/' + current.id } }; reports = { ...reports, personalImport: current.receipt } }
          result = reports
        }
        if (body.method === 'report.knowledge.prepare') {
          if (options.failKnowledge) error = 'account_link_required'
          else {
            expect(body.params).toEqual({id:current.id,version:reports.draft?.version})
            reports = { ...reports, linkedPreview:true, privateDigest:'exact-linked', privateReport:{presentation:{title:'Knowledge assessment',summary:'Concepts assessed during a code review.'},model:'Work model',concepts:[{...reports.personalUpdates[0],previousValue:null,newValue:.7,feedback:'Independent assessment.'}]}}
            result = reports
          }
        }
        if (body.method === 'report.knowledge.send') {
          if (options.failKnowledge) error = 'account_link_required'
          else {
            expect(body.params).toEqual({id:current.id,version:reports.draft?.version,digest:'exact-linked'})
            reports = { ...reports, privateReceipt: {id:'private-staged',state:'Pending'} }
            result = reports
          }
        }
        value = { id: body.id, method: body.method, state: error ? 'failed' : 'completed', result: result ?? current, error }
        operations.set(body.id, value)
        if (options.lostReply && body.method === options.lostReply.method) {
          options.lostReply.ids.push(body.id)
          await route.abort()
          return
        }
      } else value = operations.get(path.split('/').at(-1)!)
    }
    await route.fulfill({ json: value })
  })
  await page.goto('/#launch=fixture')
  await expect(page.getByText(root, { exact: true })).toBeVisible()
  expect(page.url()).not.toContain('launch=')
}

for (const locale of ['en', 'ru']) for (const theme of ['light', 'dark']) {
  test('header fits ' + locale + ' ' + theme, async ({ page }, info) => {
    await page.addInitScript(({ locale, theme }) => {
      localStorage.setItem('sensei-agent:locale', locale)
      localStorage.setItem('sensei-agent:dark', String(theme === 'dark'))
    }, { locale, theme })
    await fixture(page, { work: true })
    const header = page.getByRole('banner')
    await expect(page.locator('html')).toHaveAttribute('data-theme', theme)
    for (const width of [1440, 640, 551, 390, 320]) {
      await page.setViewportSize({ width, height: 760 })
      await header.screenshot({ path: info.outputPath(width + '.png') })
      const controls = await header.locator('select, button').evaluateAll(elements => elements.map(element => {
        const box = element.getBoundingClientRect()
        const style = getComputedStyle(element)
        let fits = true
        if (element instanceof HTMLSelectElement) {
          const probe = element.cloneNode(true) as HTMLSelectElement
          probe.style.cssText = 'position:absolute;visibility:hidden;width:max-content;max-width:none;min-width:0'
          // Native selects may compute line-height as "normal"; measure a real text line.
          const label = document.createElement('span')
          label.style.cssText = 'position:absolute;visibility:hidden;white-space:nowrap'
          label.style.font = style.font
          label.style.lineHeight = style.lineHeight
          label.textContent = element.selectedOptions[0].text
          element.after(probe, label)
          fits = element.clientWidth >= probe.clientWidth &&
            element.clientHeight - parseFloat(style.paddingBlockStart) - parseFloat(style.paddingBlockEnd) >= label.offsetHeight
          probe.remove()
          label.remove()
        }
        return { fits, left: box.left, right: box.right, top: box.top, height: box.height, width: box.width }
      }))
      expect(controls).toHaveLength(3)
      for (const [i, control] of controls.entries()) {
        expect.soft(control.fits, width + ': select ' + i).toBe(true)
        expect.soft(Math.min(control.width, control.height)).toBeGreaterThanOrEqual(width <= 640 ? 44 : 36)
        expect.soft(control.top).toBe(controls[0].top)
        expect.soft(control.left).toBeGreaterThanOrEqual(i ? controls[i - 1].right + 5 : 0)
        expect.soft(control.right).toBeLessThanOrEqual(width)
      }
    }
    await expect(header.locator('#account-type')).toHaveCount(0)
    await header.locator('#locale').focus()
    await page.keyboard.press('Tab')
    await expect(header.getByRole('button').first()).toBeFocused()
    await header.locator('#locale').selectOption(locale === 'en' ? 'ru' : 'en')
    await expect(page.locator('html')).toHaveAttribute('lang', locale === 'en' ? 'ru' : 'en')
    await header.getByRole('button').first().click()
    await expect(page.locator('html')).toHaveAttribute('data-theme', theme === 'light' ? 'dark' : 'light')
    await header.getByRole('button').last().click()
    await expect(page.getByRole('dialog')).toBeVisible()
    await expect(page.locator('header.app-header [aria-expanded=true]')).toHaveCount(1)
  })
}

test('complete staged quiz, save answers across navigation, grade and explicitly sync', async ({ page }) => {
  await fixture(page)
  await page.getByRole('button', { name: 'Preview staged code', exact: true }).click()
  await expect(page.locator('.diff-reader')).toBeVisible()
  await page.getByRole('button', { name: 'Generate questions', exact: true }).click()
  for (let i = 1; i <= 4; i++) {
    await page.getByRole('button', { name: 'Choose a question ' + i, exact: true }).click()
    await page.getByLabel('Your answer', { exact: true }).fill('The batch owns the scoped worker and awaits disposal. Answer ' + i)
  }
  await page.getByRole('button', { name: 'Get AI feedback', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'AI feedback', exact: true })).toBeVisible()
  await expect(page.getByText('Not synced', { exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Prepare reports', exact: true }).click()
  await page.getByRole('button', { name: 'Review report data', exact: true }).click()
  await expect(page.getByText('40% → 50%')).toBeVisible()
  await page.getByRole('button', { name: 'Save to Personal', exact: true }).click()
  await expect(page.getByRole('link', { name: 'Open result on Sensei++' })).toHaveAttribute('href', /\/learn\/code-checks\//)
  await page.reload()
  await expect(page.getByLabel('Your answer', { exact: true })).toContainText('Answer 1')
  await expect(page.getByText('Synced', { exact: true })).toBeVisible()
})

for (const locale of ['en', 'ru'] as const) {
  test(`lost report response survives offline resume without re-posting in ${locale}`, async ({ page }, testInfo) => {
    const label = (key: string) => locale === 'ru' ? ruMessages[key] : key
    const click = (key: string) => page.getByRole('button', { name: label(key), exact: true }).click()
    const lostReply = { method: 'report.send', ids: [] as string[] }
    await page.setViewportSize({ width: locale === 'ru' ? 320 : 1440, height: 900 })
    await page.addInitScript(value => localStorage.setItem('sensei-agent:locale', value), locale)
    await fixture(page, { initial: true, questionCount: 1, lostReply })
    await page.getByRole('button', { name: /Batch processing scope/ }).click()
    await page.getByLabel(label('Your answer'), { exact: true }).fill('Keep the saved batch answer.')
    await click('Get AI feedback')
    await click('Prepare reports')
    await click('Review report data')
    let offline = true
    await page.route('**/api/v1/operations/**', route => offline && lostReply.ids.length ? route.abort() : route.fallback())
    await click('Save to Personal')
    const check = page.getByRole('button', { name: label('Check previous action'), exact: true })
    await expect(check).toBeVisible()
    const pending = () => page.evaluate(() => sessionStorage.getItem('sensei-agent:operation'))
    expect(lostReply.ids).toHaveLength(1)
    expect(await pending()).toBe(lostReply.ids[0])
    await page.route('**/api/v1/session', route => route.abort(), { times: 1 })
    await page.reload()
    await expect(page.locator('#agent-startup [role=alert]')).toContainText('host_unavailable')
    expect(await pending()).toBe(lostReply.ids[0])
    await click('Check previous action')
    await expect(page.getByText(root, { exact: true })).toBeVisible()
    await expect(check).toBeVisible()
    expect(await pending()).toBe(lostReply.ids[0])
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: testInfo.outputPath('pending.png'), animations: 'disabled' })
    offline = false
    await click('Check previous action')
    // The result link may already be rendered from saved history while GET is in flight.
    await expect(page.locator('#locale')).toBeEnabled()
    await expect(check).toHaveCount(0)
    await expect(page.getByRole('link', { name: label('Open result on Sensei++') })).toHaveAttribute('href', /\/learn\/code-checks\//)
    await expect(page.getByLabel(label('Your answer'), { exact: true })).toContainText('Keep the saved batch answer.')
    expect(await pending()).toBeNull()
    expect(lostReply.ids).toHaveLength(1)
  })
}

test('unknown operation does not issue a second mutation even when an answer changes', async ({ page }) => {
  const lostReply = { method: 'quiz.answers', ids: [] as string[] }
  await fixture(page, { initial: true, lostReply })
  await page.getByRole('button', { name: /Batch processing scope/ }).click()
  await page.route('**/api/v1/operations/**', route => route.fulfill({ status: 404 }), { times: 1 })
  const answer = page.getByLabel('Your answer', { exact: true })
  await answer.fill('First saved text')
  await expect(page.getByRole('alert')).toContainText('operation_unknown')
  await answer.fill('A newer draft')
  await page.getByRole('button', { name: 'Save answers', exact: true }).click()
  expect(lostReply.ids).toHaveLength(1)
  await expect(answer).toHaveValue('A newer draft')
  expect(await page.evaluate(() => sessionStorage.getItem('sensei-agent:operation'))).toBe(lostReply.ids[0])
  await page.getByRole('button', { name: 'Check previous action' }).click()
  await expect(answer).toHaveValue('A newer draft')
  await expect(page.getByRole('status').filter({ hasText: 'Saved locally' })).toBeVisible()
  expect(lostReply.ids).toHaveLength(2)
  expect(lostReply.ids[0]).not.toBe(lostReply.ids[1])
})

test('expired autosave requires acknowledgement and protects subsequent typing', async ({ page }) => {
  const lostReply = { method: 'quiz.answers', ids: [] as string[] }
  await fixture(page, { initial: true, lostReply })
  await page.getByRole('button', { name: /Batch processing scope/ }).click()
  await page.route('**/api/v1/operations/**', route => route.fulfill({ status: 410, json: { error: 'operation_expired' } }))
  const answer = page.getByLabel('Your answer', { exact: true })
  await answer.fill('Initial draft')
  const stop = page.getByRole('button', { name: 'Stop checking' })
  await expect(stop).toBeVisible()
  await answer.fill('Keep this newer draft')
  const cancellations: string[] = []
  page.on('request', request => { if (request.url().endsWith('/cancel')) cancellations.push(request.url()) })
  await stop.click()
  const dialog = page.getByRole('alertdialog')
  await expect(dialog).toContainText('does not cancel the action')
  await dialog.getByRole('button', { name: 'Cancel' }).click()
  expect(await page.evaluate(() => sessionStorage.getItem('sensei-agent:operation'))).toBe(lostReply.ids[0])
  await stop.click()
  await dialog.getByRole('button', { name: 'Stop checking' }).click()
  await expect(dialog).toHaveCount(0)
  expect(cancellations).toEqual([])
  await expect(page.getByRole('button', { name: 'Copy answers' })).toBeVisible()
  await expect(answer).toHaveValue('Keep this newer draft')
  expect(lostReply.ids).toHaveLength(1)
  await expect(page.getByRole('button', { name: 'Save answers' })).toBeDisabled()
})

test('status polling stops at its deadline without resending, then recovers the same save', async ({ page }) => {
  const lostReply = { method: 'quiz.answers', ids: [] as string[] }
  await fixture(page, { initial: true, lostReply })
  await page.getByRole('button', { name: /Batch processing scope/ }).click()
  await page.route('**/api/v1/operations/**', async route => {
    await page.evaluate(() => { const now = Date.now(); Date.now = () => now + 200_000 })
    await route.fulfill({ json: { method: 'quiz.answers', id: lostReply.ids[0], state: 'running', result: null, error: null } })
  }, { times: 1 })
  const answer = page.getByLabel('Your answer', { exact: true })
  await answer.fill('A draft that reached the agent')
  await expect(page.getByRole('alert')).toContainText('operation_wait_timeout')
  await page.getByRole('button', { name: 'Check previous action' }).click()
  await expect(page.getByRole('status').filter({ hasText: 'Saved locally' })).toBeVisible()
  await expect(answer).toHaveValue('A draft that reached the agent')
  expect(lostReply.ids).toHaveLength(1)
})

test('stale saves preserve the typed answer and require explicit recovery', async ({ page }) => {
  await fixture(page, { conflict: true, initial: true })
  await page.getByRole('button', { name: /Batch processing scope/ }).click()
  await page.getByLabel('Your answer', { exact: true }).fill('Keep this unsaved explanation.')
  await expect(page.getByRole('alert')).toContainText('This check changed in another window.')
  await expect(page.getByLabel('Your answer', { exact: true })).toHaveValue('Keep this unsaved explanation.')
  await expect(page.getByRole('button', { name: 'Copy answers', exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Get AI feedback', exact: true })).toBeDisabled()
  const answer = page.getByLabel('Your answer', { exact: true })
  const load = page.getByRole('button', { name: 'Load saved answers' })
  const dialog = page.getByRole('alertdialog')
  await load.click()
  await dialog.getByRole('button', { name: 'Cancel' }).click()
  await expect(answer).toHaveValue('Keep this unsaved explanation.')
  let reads = 0
  await page.route('**/api/v1/query', route => {
    if (route.request().postDataJSON().method !== 'quiz.get') return route.fallback()
    reads++
    return reads === 1 ? route.fulfill({ json: { ...quiz(), id: 'other' } }) : route.fallback()
  })
  await load.click()
  await dialog.getByRole('button', { name: 'Replace answers' }).click()
  await expect(dialog.getByRole('alert')).toContainText('account or check changed')
  await dialog.getByRole('button', { name: 'Close' }).click()
  await expect(answer).toHaveValue('Keep this unsaved explanation.')
  await load.click()
  await dialog.getByRole('button', { name: 'Replace answers' }).click()
  await expect(answer).toHaveValue('')
  await expect(dialog).toHaveCount(0)
  expect(reads).toBe(2)
})

for (const locale of ['en', 'ru'] as const) for (const width of [1440, 320]) {
  test(`${locale} ${width}px workspace light and night`, async ({ page }) => {
    await page.setViewportSize({ width, height: 950 })
    await page.addInitScript(locale => localStorage.setItem('sensei-agent:locale', locale), locale)
    await fixture(page, { initial: true })
    await page.getByRole('button', { name: /Batch processing scope/ }).click()
    const answer = page.getByLabel(locale === 'ru' ? 'Ваш ответ' : 'Your answer', { exact: true })
    await answer.fill('A saved answer with enough text to inspect line wrapping and local persistence.')
    await expect(page.getByRole('status').filter({ hasText: locale === 'ru' ? 'Сохранено на устройстве' : 'Saved locally' })).toBeVisible()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: `test-results/workspace-${locale}-${width}-light.png`, fullPage: true, animations: 'disabled' })
    await page.getByRole('button', { name: locale === 'ru' ? 'Оформление' : 'Appearance', exact: true }).click()
    await expect(answer).toHaveValue('A saved answer with enough text to inspect line wrapping and local persistence.')
    await page.screenshot({ path: `test-results/workspace-${locale}-${width}-dark.png`, fullPage: true, animations: 'disabled' })
  })
}

for (const locale of ['en', 'ru'] as const) for (const width of [1440, 320]) {
  test(`Work ${locale} ${width}px company recipient and local grading`, async ({ page }) => {
    await page.setViewportSize({ width, height: 950 })
    await page.addInitScript(locale => { localStorage.setItem('sensei-agent:locale', locale); localStorage.setItem('sensei-agent:mode', 'Work') }, locale)
    let finishReview!: () => void
    const reviewGate = new Promise<void>(resolve => { finishReview = resolve })
    await fixture(page, { work: true, reviewGate })
    await expect(page.getByLabel(locale === 'ru' ? 'Тип аккаунта' : 'Account type')).toHaveCount(0)
    await expect(page.locator('.account')).toContainText(locale === 'ru' ? ruMessages['Work account'] : 'Work account')
    await page.getByRole('button', { name: locale === 'ru' ? 'Посмотреть подготовленный код' : 'Preview staged code', exact: true }).click()
    const picker = page.getByLabel(locale === 'ru' ? 'Проект и репозиторий' : 'Project and repository')
    await expect(picker).toHaveValue('')
    await expect(page.getByRole('button', { name: locale === 'ru' ? 'Выполнить код-ревью' : 'Run code review', exact: true })).toBeDisabled()
    await expect(page.getByText('gitlab.com/fork/orders', {exact:true})).toHaveCount(0)
    await picker.selectOption('project:repository')
    await expect(page.getByText('https://model.example/v1/chat/completions', { exact: true })).toBeVisible()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: `test-results/work-preview-${locale}-${width}.png`, fullPage: true, animations: 'disabled' })
    const progress = page.getByRole("progressbar", { name: locale === "en" ? /Review stages/ : /\u042d\u0442\u0430\u043f\u044b/ })
    await page.getByRole('button', { name: locale === 'ru' ? 'Выполнить код-ревью' : 'Run code review', exact: true }).click()
    await expect(page.getByRole("dialog")).toBeVisible()
      await expect(progress).toBeVisible()
    // A native scrollbar belongs to the browser, not to the page. Check every
    // edge of the layout viewport and hit-test its four corners in the top layer.
    await expect.poll(() => page.getByRole('dialog').evaluate(dialog => {
      const { clientWidth: w, clientHeight: h } = document.documentElement
      const r = dialog.getBoundingClientRect()
      const gaps = { left: r.left, top: r.top, right: w - r.right, bottom: h - r.bottom }
      const corners = [[0, 0], [w - 1, 0], [0, h - 1], [w - 1, h - 1]]
      const uncovered = corners.filter(([x, y]) => !dialog.contains(document.elementFromPoint(x, y)))
      return { modal: dialog.matches(':modal'), gaps: Object.entries(gaps).filter(([, gap]) => gap > 0.5), uncovered }
    })).toEqual({ modal: true, gaps: [], uncovered: [] })
    await expect(progress).not.toHaveAttribute("value", /.+/)
    const trace = page.getByRole('dialog').locator('.review-trace')
    await expect(trace.locator('[data-step=Analyze]')).toContainText(locale === 'ru' ? ruMessages['Waiting for the company model'] : 'Waiting for the company model')
    await expect(trace.locator('[data-step=Analyze] small')).toHaveText(locale === 'ru' ? 'Выполняется' : 'Running')
    await expect(trace.locator('[data-step=Validate]')).toHaveAttribute('data-status', 'done')
    await expect(trace.locator('[data-step=task]')).toHaveAttribute('data-status', 'skipped')
    await expect(trace.locator('[data-step=Context]')).toHaveCount(0)
    await expect(trace.locator('[data-step=Verify]')).toHaveAttribute('data-status', 'pending')
    await expect(page.getByRole('timer')).not.toHaveText('0:00')
    await expect(page.getByRole('dialog')).not.toContainText('%')
    expect(await trace.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
    await page.screenshot({ path: `test-results/review-wait-${locale}-${width}.png`, animations: 'disabled' })
    finishReview()
    await expect(page.getByRole('dialog')).toHaveCount(0)
    await page.locator('.trace-history summary').click()
    await expect(page.locator('[data-step=Done]')).toHaveAttribute('data-status', 'done')
    await expect(page.locator('[data-step=Verify]')).toHaveAttribute('data-status', 'done')
    await page.getByRole('button', { name: locale === 'ru' ? 'Начать опрос' : 'Start questionnaire', exact: true }).click()
    for (let i = 1; i <= 4; i++) {
      await page.getByRole('button', { name: (locale === 'ru' ? 'Выбрать вопрос ' : 'Choose a question ') + i, exact: true }).click()
      await page.getByLabel(locale === 'ru' ? 'Ваш ответ' : 'Your answer', { exact: true }).fill('Company answer ' + i)
    }
    await page.getByRole('button', { name: locale === 'ru' ? 'Получить разбор ИИ' : 'Get AI feedback', exact: true }).click()
    await expect(page.getByRole('heading', { name: locale === 'ru' ? 'Разбор ИИ' : 'AI feedback', exact: true })).toBeVisible()
    await expect(page.getByRole('button', { name: locale === 'ru' ? 'Синхронизировать результат' : 'Sync result', exact: true })).toHaveCount(0)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: `test-results/work-result-${locale}-${width}.png`, fullPage: true, animations: 'disabled' })
  })
}

test('failed Work refresh removes a previously selected repository', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('sensei-agent:mode', 'Work'))
  await fixture(page, { work: true, failSecondPreview: true })
  const preview = page.getByRole('button', { name: 'Preview staged code', exact: true })
  await preview.click()
  await page.getByLabel('Project and repository').selectOption('project:repository')
  await expect(page.getByRole('button', { name: 'Run code review', exact: true })).toBeEnabled()
  await preview.click()
  await expect(page.getByLabel('Project and repository')).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Run code review', exact: true })).toHaveCount(0)
  await expect(page.getByRole('alert')).toBeVisible()
})

for (const locale of ['en', 'ru'] as const) for (const width of [1440, 320]) {
  test(`unavailable company model explains disabled generation and recovers ${locale} ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 950 })
    await page.addInitScript(locale => { localStorage.setItem('sensei-agent:locale', locale); localStorage.setItem('sensei-agent:mode', 'Work') }, locale)
    const options = { work: true, modelEnabled: false, legacyRemotes: true }
    await fixture(page, options)
    const preview = page.getByRole('button', { name: locale === 'ru' ? 'Посмотреть подготовленный код' : 'Preview staged code', exact: true })
    const generate = page.getByRole('button', { name: locale === 'ru' ? 'Выполнить код-ревью' : 'Run code review', exact: true })
    const picker = page.getByLabel(locale === 'ru' ? 'Проект и репозиторий' : 'Project and repository')
    await preview.click()
    await expect(generate).toHaveAccessibleDescription(locale === 'ru' ? 'Выберите проект и репозиторий для код-ревью.' : 'Select a project and repository to review code.')
    await expect(page.getByRole('heading', { name: locale === 'ru' ? 'Локальные remote' : 'Local remotes', exact: true })).toHaveCount(0)
    await picker.selectOption('project:repository')
    const reason = locale === 'ru'
      ? 'Модель компании недоступна. Попросите руководителя компании проверить подключение модели, затем обновите просмотр кода.'
      : 'The company model is unavailable. Ask the company manager to check the model connection, then preview the code again.'
    await expect(generate).toBeDisabled()
    await expect(page.getByText(reason, { exact: true })).toBeVisible()
    await expect(generate).toHaveAccessibleDescription(reason)
    for (const dark of [false, true]) {
      if (dark) await page.getByRole('button', { name: locale === 'ru' ? 'Оформление' : 'Appearance', exact: true }).click()
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
      await page.screenshot({ path: `test-results/disabled-model-${locale}-${width}-${dark ? 'dark' : 'light'}.png`, fullPage: true, animations: 'disabled' })
    }
    options.modelEnabled = true
    await preview.click()
    await expect(generate).toBeDisabled()
    await picker.selectOption('project:repository')
    await expect(generate).toBeEnabled()
    await expect(page.getByText(reason, { exact: true })).toHaveCount(0)
    await expect(generate).not.toHaveAttribute('aria-describedby')
  })
}

for (const work of [true, false]) test('generic sign-in routes verified ' + (work ? 'Work' : 'Personal') + ' account and logout returns to sign-in', async ({ page }) => {
  await page.addInitScript(mode => localStorage.setItem('sensei-agent:mode', mode), work ? 'Personal' : 'Work')
  await fixture(page, { signedIn: false, work })
  const signIn = page.getByRole('button', { name: 'Sign in', exact: true })
  await expect(page.getByRole('button', { name: 'Preview staged code', exact: true })).toHaveCount(0)
  await expect(page.locator('#account-type')).toHaveCount(0)
  await signIn.click()
  await expect(page.locator('.account')).toContainText(work ? 'Work account' : 'Personal account')
  await expect(page.getByRole('button', { name: 'Preview staged code', exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Settings', exact: true }).click()
  await page.getByRole('button', { name: 'Sign out', exact: true }).click()
  await expect(signIn).toBeVisible()
  await expect(page.getByRole('button', { name: 'Preview staged code', exact: true })).toHaveCount(0)
})

for (const locale of ['en', 'ru'] as const) for (const width of [1440, 320]) {
  test(`review exclusions and scoped exception ${locale} ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 950 })
    await page.addInitScript(locale => localStorage.setItem('sensei-agent:locale', locale), locale)
    await fixture(page, { work: true, review: true })
    const text = (en: string, ru?: string) => locale === 'ru' ? ruMessages[en] ?? ru ?? en : en
    await page.getByRole('button', { name: text('Preview staged code', 'Посмотреть подготовленный код'), exact: true }).click()
    await expect(page.getByText(text('Binary file', 'Двоичный файл'), { exact: true })).toBeVisible()
    await expect(page.getByRole('checkbox', { name: 'logo.png' })).toBeDisabled()
    await expect(page.getByText('fixture-local-value')).toHaveCount(0)
    await page.getByText(text('Sensitive values', 'Чувствительные значения'), { exact: false }).click()
    await page.getByRole('button', { name: text('Inspect locally', 'Посмотреть локально'), exact: true }).first().click()
    const dialog = page.getByRole('dialog')
    await expect(dialog.getByText(/fixture-local-value/)).toBeVisible()
    await page.screenshot({ path: `test-results/review-inspect-${locale}-${width}.png`, fullPage: true })
    await dialog.getByRole('button', { name: text('Allow this occurrence', 'Разрешить это вхождение'), exact: true }).click()
    await expect(dialog).not.toBeVisible()
    await page.getByText(text('Sensitive values', 'Чувствительные значения'), { exact: false }).click()
    await expect(page.getByText(text('Allowed for this preview', 'Разрешено для этого просмотра'), { exact: false })).toHaveCount(1)
    await expect(page.getByRole('button', { name: text('Inspect locally', 'Посмотреть локально'), exact: true })).toHaveCount(1)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: `test-results/review-preview-${locale}-${width}.png`, fullPage: true })
    await page.getByRole('checkbox', { name: 'Batch.cs' }).uncheck()
    await expect(page.getByRole('button', { name: text('Run code review', 'Выполнить код-ревью'), exact: true })).toBeDisabled()
    await expect(page.getByText(text('No permitted content. Adjust the file selection or stage supported source files.', 'Допустимого содержимого нет. Измените выбор файлов или подготовьте исходные файлы поддерживаемого формата.'), { exact: true })).toBeVisible()
    await page.getByRole('checkbox', { name: 'Batch.cs' }).check()
    await page.getByLabel(text('Project and repository', 'Проект и репозиторий')).selectOption('project:repository')
    await page.getByRole('button', { name: text('Run code review', 'Выполнить код-ревью'), exact: true }).click()
    await expect(page.locator('.diff-reader')).toHaveCount(0)
    await expect(page.locator('.review-limits')).toContainText('logo.png')
    await expect(page.getByRole('checkbox', { name: 'Batch.cs' })).toHaveCount(0)
  })
}

test('a stale generation clears the outgoing preview and requires fresh consent', async ({ page }) => {
  await fixture(page, { review: true, staleGeneration: true })
  await page.getByRole('button', { name: 'Preview staged code', exact: true }).click()
  await page.getByRole('button', { name: 'Generate questions', exact: true }).click()
  await expect(page.getByRole('alert')).toContainText('The staged code changed.')
  await expect(page.getByRole('heading', { name: 'Source preview', exact: true })).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Generate questions', exact: true })).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Preview staged code', exact: true })).toBeVisible()
})

for (const work of [false, true]) for (const locale of ['en', 'ru'] as const) for (const width of [1440, 320]) {
  test(`report ${work ? 'Work' : 'Personal'} ${locale} ${width}px preview and independent sending`, async ({ page }) => {
    await page.setViewportSize({ width, height: 950 })
    await page.addInitScript(({ locale, work }) => { localStorage.setItem('sensei-agent:locale', locale); localStorage.setItem('sensei-agent:mode', work ? 'Work' : 'Personal') }, { locale, work })
    await fixture(page, { initial: true, work, failKnowledge: true })
    await page.getByRole('button', { name: /Batch processing scope/ }).click()
    for (let i = 1; i <= 4; i++) {
      await page.getByRole('button', { name: (locale === 'ru' ? 'Выбрать вопрос ' : 'Choose a question ') + i, exact: true }).click()
      await page.getByLabel(locale === 'ru' ? 'Ваш ответ' : 'Your answer', { exact: true }).fill('The batch awaits the worker and disposes its scope.')
    }
    await page.getByRole('button', { name: locale === 'ru' ? 'Получить разбор ИИ' : 'Get AI feedback', exact: true }).click()
    await page.getByRole('button', { name: locale === 'ru' ? 'Подготовить отчёты' : 'Prepare reports', exact: true }).click()
    const summary = page.getByLabel(locale === 'ru' ? 'Технический пункт' : 'Technical bullet', { exact: true })
    if (work) await expect(summary).toHaveCount(0)
    else await expect(summary).toHaveValue('Added a separate scope and asynchronous disposal for each batch.')
    await page.getByRole('button', { name: locale === 'ru' ? ruMessages['Review report data'] : 'Review report data', exact: true }).click()
    const panel = page.locator('.report-panel')
    if (work) {
      await expect(panel.locator('.report-exact-preview')).not.toContainText('40% → 50%')
      const attributes = panel.getByRole('region', { name: locale === 'ru' ? 'Атрибуты отправки' : 'Submission attributes' })
      await expect(attributes).toContainText('Orders team')
      await expect(attributes).toContainText(locale === 'ru' ? 'Ответ ранее просмотрен' : 'Answer previously reviewed')
      await attributes.getByText(locale === 'ru' ? 'Все передаваемые поля' : 'All submitted fields', { exact: true }).click()
      await expect(attributes.locator('pre')).toContainText('"repositoryId": "repository"')
      await expect(attributes.locator('pre')).not.toContainText('codeReference')
    }
    await expect(panel.getByRole('heading', { name: locale === 'ru' ? work ? 'Рабочий предпросмотр' : 'Личный предпросмотр' : work ? 'Work preview' : 'Personal preview', exact: true })).toBeVisible()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await panel.screenshot({ path: `test-results/report-${work ? 'work' : 'personal'}-${locale}-${width}-light.png`, animations: 'disabled' })
    await page.getByRole('button', { name: locale === 'ru' ? 'Оформление' : 'Appearance', exact: true }).click()
    await panel.screenshot({ path: `test-results/report-${work ? 'work' : 'personal'}-${locale}-${width}-dark.png`, animations: 'disabled' })
    await page.getByRole('button', { name: locale === 'ru' ? ruMessages[work ? 'Send to Work' : 'Save to Personal'] : work ? 'Send to Work' : 'Save to Personal', exact: true }).click()
    await expect(panel.getByRole('status').filter({ hasText: locale === 'ru' ? work ? 'Рабочий отчёт сохранён на сервере.' : 'Личный отчёт сохранён на сервере.' : work ? 'Work report saved on the server.' : 'Personal report saved on the server.' })).toBeVisible()
    if (work) {
      await page.getByRole('button', { name: locale === 'ru' ? ruMessages['Preview Personal report'] : 'Preview Personal report', exact: true }).click()
      await expect(panel.getByRole('alert')).toContainText(locale === 'ru' ? ruMessages['Link a Personal account in Work settings first.'] : 'Link a Personal account in Work settings first.')
      await expect(panel.getByRole('link', { name: locale === 'ru' ? 'Открыть рабочий отчёт' : 'Open Work report', exact: true })).toBeVisible()
    }
  })
}

test('report draft editing invalidates the preview and saved summaries survive reload', async ({ page }) => {
  await fixture(page, { initial: true })
  await page.getByRole('button', { name: /Batch processing scope/ }).click()
  for (let i = 1; i <= 4; i++) {
    await page.getByRole('button', { name: 'Choose a question ' + i, exact: true }).click()
    await page.getByLabel('Your answer', { exact: true }).fill('The operation owns the scope until processing finishes.')
  }
  await page.getByRole('button', { name: 'Get AI feedback', exact: true }).click()
  await page.getByRole('button', { name: 'Prepare reports', exact: true }).click()
  await page.getByRole('button', { name: 'Review report data', exact: true }).click()
  await page.getByLabel('Technical bullet', { exact: true }).fill('Added a per-operation scope with asynchronous disposal.')
  await expect(page.locator('.report-exact-preview')).toHaveCount(0)
  const fresh = page.getByRole('button', { name: 'New check', exact: true })
  await fresh.click()
  const dialog = page.getByRole('alertdialog', { name: 'New check' })
  await expect(dialog.getByRole('button', {name:'Cancel'})).toBeFocused()
  await page.keyboard.press('Escape')
  await expect(dialog).toHaveCount(0)
  await expect(fresh).toBeFocused()
  await expect(page.getByLabel('Technical bullet', { exact: true })).toHaveValue('Added a per-operation scope with asynchronous disposal.')
  await page.getByRole('button', { name: 'Save report drafts', exact: true }).click()
  await expect(page.getByText('Report drafts saved on this device.', { exact: true })).toBeVisible()
  await page.reload()
  await expect(page.getByLabel('Technical bullet', { exact: true })).toHaveValue('Added a per-operation scope with asynchronous disposal.')
})

for (const locale of ['en', 'ru'] as const) for (const width of [1440, 320]) {
  test(`technical findings optional multifile patch and retained questionnaire ${locale} ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 950 })
    await page.addInitScript(locale => { localStorage.setItem('sensei-agent:mode', 'Work'); localStorage.setItem('sensei-agent:locale', locale) }, locale)
    await fixture(page, { work: true, findings: true })
    const text = (en: string, ru?: string) => locale === 'ru' ? ruMessages[en] ?? ru ?? en : en
    await page.getByRole('button', { name: text('Preview staged code', 'Посмотреть подготовленный код'), exact: true }).click()
    await page.getByLabel(text('Project and repository', 'Проект и репозиторий')).selectOption('project:repository')
    await page.getByRole('button', { name: text('Run code review', 'Выполнить код-ревью'), exact: true }).click()
    await expect(page.getByRole('heading', { name: 'Clarify the worker name' })).toBeVisible()
    await expect(page.getByRole('button', { name: text('Start questionnaire', 'Начать опрос'), exact: true })).toBeDisabled()
    await page.getByText(text('Optional patch suggestion', 'Необязательное предложение патча'), { exact: false }).click()
    await expect(page.getByText('Helpers.cs', { exact: true })).toBeVisible()
    await page.getByLabel(text('Finding resolution', 'Решение по замечанию'), { exact: true }).selectOption('Left')
    await page.getByLabel(text('Explanation', 'Пояснение'), { exact: true }).fill('The project convention is retained for now.')
    await page.getByRole('button', { name: text('Save finding resolutions', 'Сохранить решения по замечаниям'), exact: true }).click()
    await page.reload()
    const resolution = page.getByRole('button',{name:text('Show resolution','Показать решение'),exact:true})
    await expect(resolution).toHaveAttribute('aria-expanded','false')
    await resolution.click()
    await expect(page.getByLabel(text('Explanation', 'Пояснение'), { exact: true })).toHaveValue('The project convention is retained for now.')
    if (width === 320) await page.getByRole('button', { name: text('Appearance', 'Оформление'), exact: true }).click()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: `test-results/technical-review-${locale}-${width}.png`, fullPage: true, animations: 'disabled' })
    await page.getByRole('button', { name: text('Start questionnaire', 'Начать опрос'), exact: true }).click()
    const block = page.locator('.quiz-context [data-slot=code-block]')
    await expect(block.locator('[data-focus=true]')).toHaveAttribute('data-line', '7')
    await expect(block).toContainText('CreateAsyncScope')
    await block.getByRole('button',{name:text('Wrap lines')}).click()
    await expect(block.locator('pre')).toHaveAttribute('data-wrap','false')
    await expect(page.getByRole('button', { name: text('Choose a question 4', 'Выбрать вопрос 4'), exact: true })).toBeVisible()
    await expect(page.getByLabel(text('Your answer', 'Ваш ответ'), { exact: true })).toBeVisible()
    for (let i = 1; i <= 4; i++) {
      await page.getByRole('button', { name: text('Choose a question ', 'Выбрать вопрос ') + i, exact: true }).click()
      await page.getByLabel(text('Your answer', 'Ваш ответ'), { exact: true }).fill('The worker scope is disposed after the batch completes.')
    }
    await page.getByRole('button', { name: text('Get AI feedback'), exact: true }).click()
    await page.getByRole('button', { name: text('Prepare reports'), exact: true }).click()
    await page.getByRole('button', { name: text('Review report data', 'Предпросмотр рабочего отчёта'), exact: true }).click()
    const finalPreview = page.locator('.report-exact-preview')
    await expect(finalPreview).toContainText('The project convention is retained for now.')
    await expect(finalPreview).toContainText(text('Code review and completed questionnaire', 'Код-ревью и завершённый опрос'))
    await finalPreview.getByText(text('All submitted fields', 'Все передаваемые поля'), { exact: true }).click()
    await expect(finalPreview.locator('.report-payload')).not.toContainText('"patch"')
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await finalPreview.screenshot({ path: `test-results/final-review-preview-${locale}-${width}.png`, animations: 'disabled' })
  })
  test(`unchecked HOTFIX without company model ${locale} ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 950 })
    await page.addInitScript(locale => { localStorage.setItem('sensei-agent:mode', 'Work'); localStorage.setItem('sensei-agent:locale', locale) }, locale)
    await fixture(page, { work: true, modelEnabled: false })
    const text = (en: string, ru?: string) => locale === 'ru' ? ruMessages[en] ?? ru ?? en : en
    await page.getByRole('button', { name: text('Preview staged code', 'Посмотреть подготовленный код'), exact: true }).click()
    await page.getByLabel(text('Project and repository', 'Проект и репозиторий')).selectOption('project:repository')
    await expect(page.getByRole('button', { name: text('Run code review', 'Выполнить код-ревью'), exact: true })).toBeDisabled()
    await page.getByRole('button', { name: text('Prepare unchecked HOTFIX', 'Подготовить HOTFIX без проверки'), exact: true }).click()
    await page.getByLabel(text('Report title', 'Название отчёта'), { exact: true }).fill('Urgent rollback')
    await page.getByLabel(text('Implementation summary', 'Саммари реализации'), { exact: true }).fill('Restored the previous processing behavior.')
    await page.getByRole('button', { name: text('Preview unchecked report', 'Предпросмотр отчёта без проверки'), exact: true }).click()
    await expect(page.getByRole('button', { name: text('Send unchecked HOTFIX', 'Отправить HOTFIX без проверки'), exact: true })).toBeDisabled()
    await expect(page.getByRole('region', { name: text('Submission attributes', 'Атрибуты отправки'), exact: true })).toContainText('Orders team')
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: `test-results/hotfix-${locale}-${width}.png`, fullPage: true, animations: 'disabled' })
    await page.getByRole('checkbox', { name: text('Send this report without code review or questionnaire results.', 'Отправить этот отчёт без код-ревью и результатов опроса.'), exact: true }).check()
    await page.getByRole('button', { name: text('Send unchecked HOTFIX', 'Отправить HOTFIX без проверки'), exact: true }).click()
    await expect(page.getByRole('link', { name: text('Open Work card', 'Открыть отчёт Work'), exact: true })).toHaveAttribute('href', /report=hotfix-fixture/)
    await page.reload()
    await expect(page.getByRole('heading', { name: text('HOTFIX / unchecked', 'HOTFIX / без проверки'), exact: true })).toBeVisible()
  })
}

for (const locale of ['en', 'ru'] as const) {
  for (const width of [1440, 390]) test(`one-question change asks a fresh case after answer help (${locale}, ${width})`, async ({ page }, info) => {
    await page.addInitScript(value => localStorage.setItem('sensei-agent:locale', value), locale)
    const text = (key: string) => locale === 'en' ? key : ruMessages[key]
    await page.setViewportSize({ width, height: 960 })
    await fixture(page, { initial: true, questionCount: 1, followup: true })
    await page.getByRole('button', { name: 'Batch processing scope', exact: false }).click()
    await page.getByLabel(text('Your answer'), { exact: true }).fill('The caller creates and disposes the batch scope.')
    await expect(page.getByLabel(text('I used hints or AI when answering'))).toHaveCount(0)
    await page.getByRole('button', { name: text('Get AI feedback'), exact: true }).click()
    await expect(page.getByText(text('Fresh case after answer help'))).toBeVisible()
    await expect(page.getByLabel(text('Your answer'), { exact: true })).toBeEditable()
    await expect(page.getByLabel(text('I used hints or AI when answering'))).toHaveCount(0)
    await page.screenshot({ path: info.outputPath(`fresh-case-${locale}.png`), fullPage: true, animations: 'disabled' })
    await page.getByLabel(text('Your answer'), { exact: true }).fill('The second batch cannot use a worker after its scope was disposed.')
    await page.getByRole('button', { name: text('Get AI feedback'), exact: true }).click()
    await expect(page.getByRole('button', { name: text('Prepare reports'), exact: true })).toBeVisible()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  })
}

for (const locale of ['en', 'ru'] as const) for (const width of [1440, 390]) {
  test(`confirmed lead report waits locally with recorded date (${locale}, ${width})`, async ({ page }, info) => {
    await page.setViewportSize({ width, height: 960 })
    await page.addInitScript(value => localStorage.setItem('sensei-agent:locale', value), locale)
    const text = (key: string) => locale === 'en' ? key : ruMessages[key]
    await fixture(page, { work: true, initial: true, questionCount: 1, queued: true })
    await page.getByRole('button', { name: 'Batch processing scope', exact: false }).click()
    await page.getByLabel(text('Your answer'), { exact: true }).fill('The caller owns the scope until the batch finishes.')
    await page.getByRole('button', { name: text('Get AI feedback'), exact: true }).click()
    await page.getByRole('button', { name: text('Prepare reports'), exact: true }).click()
    await page.getByRole('button', { name: text('Review report data'), exact: true }).click()
    await page.getByRole('button', { name: text('Send to Work'), exact: true }).click()
    await expect(page.getByRole('status').filter({ hasText: text('Report saved on this device. Delivery retries while the agent is running.') })).toBeVisible()
    await expect(page.getByRole('status').filter({ hasText: text('Sending confirmed on this device') })).toBeVisible()
    await expect(page.locator('#work-report-title')).toBeDisabled()
    await page.screenshot({ path: info.outputPath(`lead-queue-${locale}.png`), fullPage: true, animations: 'disabled' })
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  })
}

for (const locale of ['en', 'ru'] as const) for (const width of [1440, 320]) {
  test(`GitLab context selection ${locale} ${width}px`, async ({ page }) => {
    await page.addInitScript(({ locale }) => { localStorage.setItem('sensei-agent:locale', locale); localStorage.setItem('sensei-agent:mode', 'Work') }, { locale })
    await page.setViewportSize({ width, height: 1000 })
    await fixture(page, { work: true, context: true })
    const label = (en: string) => locale === 'ru' ? ruMessages[en] : en
    await page.getByRole('button', { name: label('Preview staged code'), exact: true }).click()
    await page.getByLabel(label('Project and repository')).selectOption('project:repository')
    await page.getByRole('button',{name:label('Show all open issues')}).click()
    await page.getByRole('button',{name:'#4 Watchlist task'}).click()
    await expect(page.getByRole('button',{name:label('Approve selected context')})).toHaveCount(0)
    await expect(page.locator('.external-context-source a')).toHaveAttribute('href', /\/-\/issues\/1$/)
    await expect(page.getByText(label('Saved task snapshots'), {exact:true})).toHaveCount(0)
    await expect(page.getByText(label('Local remotes'), {exact:true})).toHaveCount(0)
    await page.getByRole('button', { name: '#2 Handle cancellation' }).click()
    await expect(page.locator('.selected-source')).toHaveCount(2)
    await expect(page.getByLabel(label('Note for the reviewer (optional)'))).toHaveCount(0)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    await page.screenshot({ path: `test-results/gitlab-context-selection-${locale}-${width}.png`, fullPage: true, animations: 'disabled' })
    await page.getByRole('button', { name: label('Run code review'), exact: true }).click()
    await expect(page.locator('.technical-review .external-context details')).toHaveCount(2)
    await expect(page.getByRole('button', { name: label('Start questionnaire'), exact: true })).toBeVisible()
    await expect(page.locator('[data-step=task]')).toHaveAttribute('data-status', 'done')
  })
}

for (const locale of ['en', 'ru'] as const) for (const width of [1440, 320]) {
  test(`HOTFIX retains selected GitLab context ${locale} ${width}px`, async ({ page }) => {
    await page.addInitScript(({ locale }) => { localStorage.setItem('sensei-agent:locale', locale); localStorage.setItem('sensei-agent:mode', 'Work') }, { locale })
    await page.setViewportSize({ width, height: 1000 }); await fixture(page, { work: true, context: true, modelEnabled: false })
    const label = (en: string) => locale === 'ru' ? ruMessages[en] : en
    await page.getByRole('button', { name: label('Preview staged code'), exact: true }).click()
    await page.getByLabel(label('Project and repository')).selectOption('project:repository')
    await page.getByRole('button', { name: label('Use a GitLab URL instead'), exact: true }).click()
    const dialog=page.getByRole('dialog')
    await expect(dialog).toBeVisible()
    await dialog.getByLabel(label('Source URL')).fill('https://gitlab.company.test/gitlab/company/orders/-/issues/1')
    await dialog.getByRole('button', { name: label('Load source'), exact: true }).click()
    await expect(dialog).toHaveCount(0)
    await expect(page.locator('.selected-source')).toHaveCount(1)
    await page.getByRole('button', { name: label('Prepare unchecked HOTFIX'), exact: true }).click()
    await page.getByLabel(label('Report title'), { exact: true }).fill('Emergency batch fix')
    await page.getByLabel(label('Implementation summary'), { exact: true }).fill('Corrected cancellation handling.')
    await page.getByRole('button', { name: label('Preview unchecked report'), exact: true }).click()
    await expect(page.getByRole('heading', { name: label('Approved task context'), exact: true })).toBeVisible()
    await page.getByRole('checkbox', { name: label('Send this report without code review or questionnaire results.'), exact: true }).check()
    await page.getByRole('button', { name: label('Send unchecked HOTFIX'), exact: true }).click()
    await expect(page.getByRole('link', { name: label('Open Work card'), exact: true })).toBeVisible()
  })
}

for (const locale of ['en', 'ru'] as const) {
  test(`Partial review recovery survives reload in ${locale}`, async ({ page }) => {
    await page.addInitScript(locale => { localStorage.setItem('sensei-agent:locale', locale); localStorage.setItem('sensei-agent:mode', 'Work') }, locale)
    const ru = locale === 'ru'
    await fixture(page, { work: true, findings: true, partialError: 'work_model_outcome_unknown_explicit_retry_required' })
    await page.getByRole('button', { name: ru ? 'Посмотреть подготовленный код' : 'Preview staged code', exact: true }).click()
    await page.getByLabel(ru ? 'Проект и репозиторий' : 'Project and repository').selectOption('project:repository')
    await page.getByRole('button', { name: ru ? 'Выполнить код-ревью' : 'Run code review', exact: true }).click()
    const warning = page.getByText(ru ? /Возможно, модель получила запрос/ : /The model may have received the request/)
    await expect(warning).toBeVisible()
    await page.reload()
    await expect(warning).toBeVisible()
    await expect(page.locator('[data-step=Context]')).toHaveAttribute('data-status', 'unknown')
    await expect(page.locator('[data-step=Verify]')).toHaveAttribute('data-status', 'stopped')
    await expect(page.getByRole('progressbar')).toHaveCount(0)
    await expect(page.getByText('Clarify the worker name', { exact: true })).toBeVisible()
    await expect(page.getByRole('button', { name: ru ? 'Начать опрос' : 'Start questionnaire', exact: true })).toHaveCount(0)
    await expect(page.getByText('work_model_outcome_unknown_explicit_retry_required')).toHaveCount(0)
  })
}

test('graphite workflow jumps only to available sections and survives narrow screens', async ({page},info)=>{
  await fixture(page,{work:true})
  const nav=page.getByRole('navigation',{name:'Review workflow'})
  const source=nav.getByRole('button',{name:'Staged changes'})
  await expect(source).toHaveAttribute('aria-current','step')
  await expect(nav.getByRole('button',{name:'Technical review'})).toBeDisabled()
  await source.press('Enter')
  await expect(page.locator('#agent-source')).toBeFocused()
  await page.getByRole('button',{name:'Preview staged code',exact:true}).click()
  await page.getByLabel('Project and repository').selectOption('project:repository')
  await nav.getByRole('button',{name:'Task context (optional)'}).press('Enter')
  await expect(page.locator('#agent-context')).toBeFocused()
  await expect(page.locator('.brand-symbol')).toHaveCSS('mask-image',/sensei-icon\.svg/)
  for(const width of [1440,320]){
    await page.setViewportSize({width,height:width===320?800:900})
    for(const theme of ['light','dark']){
      if(await page.locator('html').getAttribute('data-theme')!==theme) await page.getByRole('button',{name:'Appearance',exact:true}).click()
      await expect(page.locator('html')).toHaveAttribute('data-theme',theme)
      await page.evaluate(()=>window.scrollTo(0,0))
      const ratios=await page.evaluate(()=>{
        function lum(color:string){const c=(color.match(/[\d.]+/g)??[]).slice(0,3).map(x=>{const n=Number(x)/255;return n<=.04045?n/12.92:((n+.055)/1.055)**2.4});return .2126*c[0]+.7152*c[1]+.0722*c[2]}
        const button=document.querySelector('.stage-rail [aria-current=step]')!
        return [button,...document.querySelectorAll('.header-controls button:enabled svg')].map(el=>{
          const fg=lum(getComputedStyle(el).color),bg=lum(getComputedStyle(el.closest('button')!).backgroundColor)
          return (Math.max(fg,bg)+.05)/(Math.min(fg,bg)+.05)
        })
      })
      expect(ratios).toHaveLength(3); expect(ratios[0]).toBeGreaterThanOrEqual(4.5)
      for(const icon of ratios.slice(1)) expect(icon).toBeGreaterThanOrEqual(3)
      expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true)
      console.log('Computed contrast',width,theme,ratios.map(r=>r.toFixed(2)))
      await page.screenshot({path:info.outputPath('agent-'+width+'-'+theme+'.png')})
    }
  }
})

for(const locale of ['en','ru'] as const) test('no GitLab target gives verification steps '+locale,async({page})=>{
  await page.addInitScript(l=>localStorage.setItem('sensei-agent:locale',l),locale)
  await fixture(page,{work:true,noTargets:true})
  const local=(k:string)=>locale==='ru'?ruMessages[k]:k
  await page.getByRole('button',{name:local('Preview staged code'),exact:true}).click()
  await expect(page.locator('#generation-block-reason')).toContainText(locale==='en'?'Work → Integrations → GitLab':'Работа → Интеграции → GitLab')
  await expect(page.getByRole('button',{name:local('Run code review'),exact:true})).toBeDisabled()
})

for (const failureCode of ['work_model_connection_refused', 'work_model_invalid_output']) test('refused model or invalid output never opens a questionnaire and retries the same review: ' + failureCode, async ({page})=>{
  const requests: string[] = []
  page.on('request', req => {
    if (req.url().endsWith('/operations') && req.postDataJSON()?.method === 'work.review.run') requests.push(req.postDataJSON().params.id)
  })
  await page.addInitScript(()=>{localStorage.setItem('sensei-agent:mode','Work');localStorage.setItem('sensei-agent:locale','en')})
  await fixture(page,{work:true,failOnce:true,failureCode})
  await page.getByRole('button',{name:'Preview staged code',exact:true}).click()
  await page.getByLabel('Project and repository').selectOption('project:repository')
  await page.getByRole('button',{name:'Run code review',exact:true}).click()
  await expect(page.getByRole('alert').filter({hasText:'No review was completed'})).toBeVisible()
  await expect(page.getByRole('button',{name:'Start questionnaire'})).toHaveCount(0)
  await expect(page.getByRole('alert')).toHaveCount(1)
  await expect(page.locator('[data-step=Analyze]')).toHaveAttribute('data-status', 'error')
  await expect(page.locator('[data-step=Done]')).toHaveAttribute('data-status', 'stopped')
  await expect(page.getByRole('button',{name:'Prepare reports'})).toHaveCount(0)
  await page.locator('.technical-review').screenshot({path: 'test-results/review-failure-' + failureCode + '.png'})
  expect(requests).toEqual(['review-fixture'])
  await page.getByRole('button',{name:'Retry review'}).click()
  await expect(page.getByRole('button',{name:'Start questionnaire'})).toBeVisible()
  expect(requests).toEqual(['review-fixture', 'review-fixture'])
  await expect(page.locator('[data-step=Done]')).toHaveAttribute('data-status', 'done')
  await expect(page.getByRole('alert')).toHaveCount(0)
})

for (const locale of ['en','ru']) test('keyboard and touch contextual help '+locale,async({browser,baseURL},info)=>{
  const c=await browser.newContext({baseURL,viewport:{width:320,height:740},hasTouch:true})
  try{const page=await c.newPage();await page.addInitScript(locale=>{localStorage.setItem('sensei-agent:mode','Personal');localStorage.setItem('sensei-agent:locale',locale)},locale)
  await fixture(page)
  await page.getByRole('button',{name:locale==='en'?'Settings':'Настройки',exact:true}).tap()
  const b=page.getByRole('button',{name:locale==='en'?'About the local Codex connection':'Справка о подключении Codex'})
  await expect(b).toHaveAttribute('aria-expanded','false');await b.tap();await expect(b).toHaveAttribute('aria-expanded','true')
  const note=page.locator('[id="'+await b.getAttribute('aria-controls')+'"]');await expect(note).toBeVisible()
  const box = await note.boundingBox()
  expect(box && box.x >= 0 && box.y >= 0 && box.x + box.width <= 320 && box.y + box.height <= 740).toBe(true)
  await page.screenshot({ path: info.outputPath('help.png') })
  await page.keyboard.press('Escape');await expect(note).toBeHidden();await expect(b).toBeFocused()
  await page.keyboard.press('Enter');await expect(note).toBeVisible();expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true)
  await page.keyboard.press('Escape')
  await expect(note).not.toBeVisible()
  }finally{await c.close()}
})

for (const locale of ['en', 'ru']) test('scoped discard guards drafts and owner ' + locale, async ({ page }, info) => {
  const text = (key: string) => locale === 'ru' ? ruMessages[key] : key
  const click = (key: string) => page.getByRole('button', { name: text(key), exact: true }).click()
  await page.addInitScript(language => localStorage.setItem('sensei-agent:locale', language), locale)
  await page.setViewportSize({ width: locale === 'ru' ? 320 : 1440, height: 760 })
  await fixture(page, { work: true })
  await click('Preview staged code')
  await page.locator('#work-repository').selectOption('project:repository')
  await click('Prepare unchecked HOTFIX')
  const title = page.locator('#hotfix-title')
  await title.fill('Keep the local HOTFIX')
  const modal = page.getByRole('alertdialog')
  const cancel = modal.getByRole('button', { name: text('Cancel') })
  const discard = modal.getByRole('button', { name: text('Discard changes') })
  await click('New check')
  await expect(cancel).toBeFocused()
  await page.screenshot({ path: info.outputPath('discard.png') })
  expect(await modal.evaluate(e => e.scrollWidth <= e.clientWidth && e.getBoundingClientRect().left > 0)).toBe(true)
  await cancel.click()
  await expect(page.locator('#account-type')).toHaveCount(0)
  await expect(title).toHaveValue('Keep the local HOTFIX')
  expect(await page.evaluate(() => !window.dispatchEvent(new Event('beforeunload', { cancelable: true })))).toBe(true)
  await click('New check')
  await page.route('**/api/v1/query', route => route.fulfill({ json: {
    workProfile: { signedIn: true, ownerId: 'another-owner', issuer: 'http://127.0.0.1:5062/' },
  } }), { times: 1 })
  await discard.click()
  await expect(modal.getByRole('alert')).toBeVisible()
  await modal.getByRole('button', { name: text('Close') }).click()
  await expect(title).toHaveValue('Keep the local HOTFIX')
  const history = page.locator('nav .session-item').first()
  await history.click()
  await page.route('**/api/v1/query', route => route.request().postDataJSON().method === 'work.hotfix.get'
    ? route.abort() : route.fallback())
  await discard.click()
  await expect(modal).toHaveCount(0)
  await expect(title).toHaveValue('Keep the local HOTFIX')
  await click('Settings')
  let calls = 0
  let release!: () => void
  const gate = new Promise<void>(done => { release = done })
  await page.route('**/api/v1/operations', async route => {
    if (route.request().postDataJSON().method === 'auth.logout.active') { calls++; await gate }
    await route.fallback()
  })
  await click('Sign out')
  await discard.click()
  await expect(discard).toBeDisabled()
  await page.keyboard.press('Escape')
  await expect(modal).toBeVisible()
  await expect.poll(() => calls).toBe(1)
  release()
  await expect(modal).toHaveCount(0)
  await expect(title).toHaveCount(0)
  expect(calls).toBe(1)
})

test('resolution conflict restores only the matching saved review', async ({ page }) => {
  await fixture(page, { work: true, findings: true })
  const click = (key: string) => page.getByRole('button', { name: key, exact: true }).click()
  await click('Preview staged code')
  await page.locator('#work-repository').selectOption('project:repository')
  await click('Run code review')
  const choice = page.getByLabel('Finding resolution', { exact: true })
  await choice.selectOption('Left')
  const explanation = page.getByLabel('Explanation', { exact: true })
  await explanation.fill('Retain my explanation')
  await page.route('**/api/v1/operations', route => route.fulfill({ status: 400, json: { error: 'review_revision_changed' } }), { times: 1 })
  await click('Save finding resolutions')
  await click('Load saved resolutions')
  await page.keyboard.press('Escape')
  await expect(explanation).toHaveValue('Retain my explanation')
  await click('Load saved resolutions')
  await click('Replace resolutions')
  await expect(explanation).toHaveValue('')
  await expect(choice).toBeEnabled()
  await expect(page.getByRole('alertdialog')).toHaveCount(0)
})

async function prepareReview(page: Page) {
  await page.getByRole('button', {name: 'Preview staged code'}).click()
  await page.getByLabel('Project and repository').selectOption('project:repository')
}

test('one canonical diff navigates to file without changing inclusion', async ({page}) => {
  await fixture(page, {work:true, multiFile:true})
  await prepareReview(page)
  const diff = page.locator('.diff-reader pre')
  await expect(diff).toHaveCount(1)
  const before = await diff.textContent()
  await page.getByRole('button', { name: 'Helpers.cs' }).click()
  expect(await diff.evaluate(el => el.scrollTop)).toBeGreaterThan(0)
  expect(await diff.textContent()).toEqual(before)
})

test('findings readable while questions run, then ready without a second generation', async ({page}) => {
  let release!: () => void
  const questionsGate = new Promise<void>(resolve => { release = resolve })
  await page.addInitScript(() => localStorage.setItem('sensei-agent:dark', 'true'))
  await fixture(page, {work:true, findings:true, questionsGate})
  await prepareReview(page)
  await page.getByRole('button', {name:'Run code review'}).click()
  try {
    await expect(page.locator('[data-step=Questions]')).toHaveAttribute('data-status', 'running')
    await expect(page.locator('[data-step=Done]')).toHaveAttribute('data-status', 'done')
    await page.getByRole('dialog').getByRole('button', {name:'Show findings'}).click()
    await expect(page.getByText('Clarify the worker name')).toBeVisible()
    await expect(page.locator('.review-finding [data-focus=true]')).toHaveAttribute('data-line','7')
    await expect(page.getByRole('dialog')).toHaveCount(0)
    await page.screenshot({path:'test-results/reader-questions.png', fullPage:true})
  } finally { release() }
  await expect(page.locator('[data-step=Questions]')).toHaveAttribute('data-status', 'done')
  await expect(page.getByRole('button', {name:'Start questionnaire'})).toBeDisabled()
})

test('question failure keeps findings and allows retrying questions alone', async ({page}) => {
  await fixture(page, {work:true, findings:true, failQuestions:true})
  await prepareReview(page)
  await page.getByRole('button', {name:'Run code review'}).click()
  await expect(page.getByText('Clarify the worker name')).toBeVisible()
  await expect(page.locator('[data-step=Questions]')).toHaveAttribute('data-status', 'error')
  await page.getByRole('button', {name:'Retry questions'}).click()
  await expect(page.locator('[data-step=Questions]')).toHaveAttribute('data-status', 'done')
})

test('stale issue blocks sending without losing the selection', async ({page}) => {
  const operations: string[] = []
  page.on('request', r => { if (r.url().endsWith('/operations')) operations.push(r.postDataJSON().method) })
  await fixture(page, {work:true, context:true, staleContext:true})
  await prepareReview(page)
  await page.getByRole('button', {name:'Show all open issues'}).click()
  await page.getByRole('button', {name:'#4 Watchlist task'}).click()
  expect(operations).toEqual(['work.context.resolve'])
  await page.getByRole('button', {name:'Run code review'}).click()
  await expect(page.getByText(/A GitLab source changed/)).toBeVisible()
  await expect(page.locator('.selected-source')).toHaveCount(1)
  expect(operations).toEqual(['work.context.resolve', 'work.context.capture'])
})

test('Work model preferences persist across reload; tests send no staged source', async ({ page }) => {
  const calls: string[] = []
  await fixture(page, { work: true, review: true, modelEnabled: false, cliEnabled: true,
    cliCheckErrors: ['codex_cli_sign_in_required'], checkCliParams: (method, params) => {
      calls.push(method)
      expect(params.selection).toEqual({ projectId: 'project', repositoryId: 'repository', recipientRevision: 7, provider: 'codex_cli' })
      if (method !== 'review.start') expect(Object.keys(params).sort()).toEqual(['root', 'selection'])
    } })
  await page.getByRole('button', { name: 'Settings', exact: true }).click()
  await page.getByLabel('Model provider').selectOption('codex_cli')
  await expect(page.getByLabel('Model provider')).toBeEnabled()
  await expect(page.getByLabel('Model provider')).toHaveValue('codex_cli')
  expect(calls).toEqual([])
  await page.reload()
  await page.getByRole('button', { name: 'Preview staged code', exact: true }).click()
  await page.getByLabel('Project and repository').selectOption('project:repository')
  const run = page.getByRole('button', { name: 'Run code review', exact: true })
  await expect(run).toHaveAccessibleDescription('Sign in to Codex CLI, then check again.')
  await expect(run).toBeDisabled()
  await page.getByRole('button', { name: 'Model connection', exact: true }).click()
  await expect(page.getByLabel('Model provider')).toHaveValue('codex_cli')
  await page.getByRole('button', { name: 'Check CLI sign-in' }).click()
  await page.getByRole('button', { name: 'Send test prompt' }).click()
  await expect(page.getByText('Model connection succeeded.', { exact: true })).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(run).toBeEnabled()
  await expect(page.getByText('Codex via your signed-in account', { exact: true })).toBeVisible()
  await run.click()
  await expect(page.getByText(/Orders team \/ Orders.*Codex CLI/).first()).toBeVisible()
  expect(calls).toEqual(['model.status', 'model.status', 'model.test', 'review.start'])
})

test('Work refuses a denied CLI preference until the user changes settings', async ({ page }) => {
  await fixture(page, { work: true, cliEnabled: true, cliCheckErrors: ['work_cli_not_allowed'] })
  await page.getByRole('button', { name: 'Preview staged code', exact: true }).click()
  await page.getByLabel('Project and repository').selectOption('project:repository')
  const run = page.getByRole('button', { name: 'Run code review', exact: true })
  await expect(run).toBeEnabled()
  await page.getByRole('button', { name: 'Model connection', exact: true }).click()
  const provider = page.getByLabel('Model provider')
  await provider.selectOption('codex_cli')
  await expect(provider).toHaveValue('codex_cli')
  await page.keyboard.press('Escape')
  await expect(run).toHaveAccessibleDescription('Your company has not approved Codex CLI for this repository.')
  await expect(run).toBeDisabled()
  await page.getByRole('button', { name: 'Model connection', exact: true }).click()
  await expect(provider).toHaveValue('codex_cli')
  await provider.selectOption('gateway')
  await expect(provider).toHaveValue('gateway')
  await page.keyboard.press('Escape')
  await expect(run).toBeEnabled()
})


test('oversized question reply in Russian keeps the review and permits retry', async ({page}) => {
  await page.addInitScript(() => localStorage.setItem('sensei-agent:locale','ru'))
  await fixture(page, {work:true, findings:true, failQuestions:true, questionFailureCode:'work_model_response_too_large'})
  await page.getByRole('button', {name:ruMessages['Preview staged code']}).click()
  await page.getByLabel(ruMessages['Project and repository']).selectOption('project:repository')
  await page.getByRole('button', {name:ruMessages['Run code review']}).click()
  await expect(page.getByText(ruMessages['The model response was too long to process.'])).toBeVisible()
  await expect(page.getByText('work_model_response_too_large')).not.toBeVisible()
  await expect(page.locator('.review-finding [data-focus=true]')).toBeVisible()
  await page.getByRole('button', {name:ruMessages['Retry questions']}).click()
  await expect(page.locator('[data-step=Questions]')).toHaveAttribute('data-status', 'done')
})

test('preview uses a full-stage skeleton in place of the old card, and hides the payload digest', async ({page}) => {
  let release!: () => void
  const previewGate = new Promise<void>(resolve => { release = resolve })
  await fixture(page, {work:true, review:true, previewGate})
  const start = page.getByRole('button', {name:'Preview staged code', exact:true})
  await start.click()
  try {
    const loading = page.locator('#agent-source [data-preview-shape=workspace]')
    await expect(loading).toBeVisible()
    expect((await loading.boundingBox())!.height).toBeGreaterThan(290)
    await expect(start).toHaveCount(0)
  } finally { release() }
  await expect(page.getByRole('heading', { name:'Source preview', exact:true })).toBeVisible()
  await expect(page.getByText('Payload fingerprint', { exact:true })).toHaveCount(0)
  await expect(page.getByText('safe-digest', { exact:true })).toHaveCount(0)
})

for (const locale of ['en','ru']) test('questionnaire rejection has a local message, transient toast and safe retry ' + locale, async ({page}) => {
  const t = (key:string) => locale === 'ru' ? ruMessages[key] : key
  await page.addInitScript(lang => localStorage.setItem('sensei-agent:locale',lang), locale)
  await fixture(page, {work:true,findings:true})
  await page.getByRole('button',{name:t('Preview staged code')}).click()
  await page.getByLabel(t('Project and repository')).selectOption('project:repository')
  await page.getByRole('button',{name:t('Run code review')}).click()
  await page.getByLabel(t('Finding resolution'),{exact:true}).selectOption('Fixed')
  await page.getByRole('button',{name:t('Save finding resolutions')}).click()
  await expect(page.locator('.agent-notice[data-tone=success]')).toContainText(t('Finding resolutions saved.'))
  await expect(page.locator('.technical-review .section-toolbar')).not.toContainText(t('Review completed'))
  await page.route('**/api/v1/operations', route => route.fulfill({status:400,json:{error:'invalid_request'}}),{times:1})
  const start = page.getByRole('button',{name:t('Start questionnaire')})
  await start.press('Enter')
  const message=t('The local agent rejected the request. Reopen the updated agent and try again.')
  await expect(page.locator('.agent-notice[data-tone=error]')).toContainText(message)
  await expect(page.locator('.technical-review .actions + #review-action-error')).toHaveText(message)
  await expect(start).toHaveAccessibleDescription(message)
  await expect(page.locator('.agent-notice')).toBeInViewport()
  await page.keyboard.press('F6')
  await page.locator('.agent-notice').getByRole('button',{name:t('Close')}).press('Enter', {timeout:3000})
  await expect(page.locator('.agent-notice')).toHaveCount(0)
  await expect(page.locator('#review-action-error')).toBeVisible()
  await start.click()
  await expect(page.getByLabel(t('Your answer'),{exact:true})).toBeVisible()
  await expect(page.locator('#review-action-error')).toHaveCount(0)
})

test('ready questionnaire uses the resolved revision without another generation', async ({page}) => {
  const calls: {method:string; params:Record<string,unknown>}[] = []
  page.on('request', req => { if (req.url().endsWith('/operations')) calls.push(req.postDataJSON()) })
  await fixture(page, {work:true, findings:true, failQuestions:false})
  await prepareReview(page)
  await page.getByRole('button',{name:'Run code review'}).click()
  await expect(page.locator('[data-step=Questions]')).toHaveAttribute('data-status','done')
  await expect(page.locator('.technical-review .section-toolbar')).not.toContainText('Questions ready')
  await page.getByLabel('Finding resolution',{exact:true}).selectOption('Fixed')
  await page.getByRole('button',{name:'Start questionnaire'}).click()
  const answer=page.getByLabel('Your answer',{exact:true})
  await answer.fill('A dedicated scope disposes the worker after each batch.')
  await page.getByRole('button',{name:'Choose a question 2',exact:true}).click()
  await expect(page.locator('#active-question')).toHaveText('When is the worker disposed?')
  expect(calls.filter(c=>c.method.startsWith('work.review.')).map(c=>c.method)).toEqual([
    'work.review.start','work.review.run','work.review.resolve','work.review.questions',
  ])
  expect(calls.find(c=>c.method==='work.review.questions')?.params).toEqual({id:'review-fixture',revision:4})
  expect(calls.some(c=>c.method.endsWith('quiz.generate'))).toBe(false)
})

test('draft, grade tooltip, next and previous keep answers and issue no grade until asked',async({page})=>{
  const calls: string[]=[]
  page.on('request',req=>{if(req.url().endsWith('/operations'))calls.push(req.postDataJSON().method)})
  await fixture(page,{initial:true,questionCount:2})
  await page.getByRole('button',{name:/Batch processing/}).click()
  await expect(page.locator('.diff-reader')).toHaveCount(0)
  const trigger=page.locator('.grade-trigger')
  await trigger.hover()
  await expect(page.getByRole('tooltip')).toContainText('Unanswered: 1, 2')
  await page.mouse.move(0,0)
  await expect(page.getByRole('tooltip')).toHaveCount(0)
  await page.getByRole('button',{name:'Next question'}).focus()
  await page.keyboard.press('Tab')
  await expect(trigger).toBeFocused()
  await expect(page.getByRole('tooltip')).toContainText('Unanswered: 1, 2')
  await page.keyboard.press('Escape')
  const answer=page.getByLabel('Your answer',{exact:true})
  await answer.fill('First answer')
  await page.getByRole('button',{name:'Save answers'}).click()
  await expect(page.getByRole('status').filter({hasText:'Saved locally'})).toBeVisible()
  await page.getByRole('button',{name:'Next question'}).click()
  await expect(answer).toHaveValue('')
  await page.getByRole('button',{name:'Previous question'}).click()
  await expect(answer).toHaveValue('First answer')
  expect(calls).toEqual(['quiz.answers'])
})
test('pre-generated quiz opens without a blocking dialog; explanation first is preserved', async({page})=>{
  await fixture(page,{work:true,findings:true,failQuestions:false})
  await prepareReview(page)
  await page.getByRole('button',{name:'Run code review'}).click()
  const exp=page.getByLabel('Explanation',{exact:true})
  await exp.fill('Intentionally using the scoped lifetime')
  const start=page.getByRole('button',{name:'Start questionnaire'})
  await expect(start).toBeDisabled()
  await page.getByLabel('Finding resolution',{exact:true}).selectOption('Left')
  await expect(exp).toHaveValue('Intentionally using the scoped lifetime')
  let go!:()=>void
  const gate=new Promise<void>(r=>{go=r})
  await page.route('**/api/v1/operations',async route=>{
    if(route.request().postDataJSON().method==='work.review.questions') await gate
    await route.fallback()
  })
  const open=page.waitForRequest(r=>r.url().endsWith('/operations') && r.postDataJSON().method==='work.review.questions')
  await start.click()
  try{await open;await expect(page.getByRole('dialog')).toHaveCount(0); await expect(page.getByRole('button',{name:'Cancel operation'})).toHaveCount(0)}
  finally{go()}
  await expect(page.getByLabel('Your answer',{exact:true})).toBeVisible()
})
for (const grade of [.74,.75]) test('retake threshold '+grade,async({page})=>{
  await fixture(page,{initial:true,questionCount:1,grade})
  await page.getByRole('button',{name:/Batch processing/}).click()
  const answer=page.getByLabel('Your answer',{exact:true})
  await answer.fill('A test answer')
  await page.getByRole('button',{name:'Get AI feedback'}).click()
  await expect(page.getByText('Score: '+Math.round(grade*100)+'%')).toBeVisible()
  const retake=page.getByRole('button',{name:'Retake questionnaire'})
  if(grade>=.75){await expect(retake).toHaveCount(0);return}
  await retake.click()
  await expect(answer).toBeEditable()
  await expect(answer).toHaveValue('')
  expect(await page.evaluate(()=>sessionStorage.getItem('sensei-agent:selected:Personal'))).toBe('fresh-attempt')
})
test('linked Personal transfer replaces expired consent and does not send to Work', async ({page})=>{
    const calls:string[]=[]
    await fixture(page,{initial:true,work:true,questionCount:1,linkedKnowledge:calls})
    await page.getByRole('button',{name:/Batch processing/}).click()
    await page.getByLabel('Your answer',{exact:true}).fill('One scoped worker per batch')
    await page.getByRole('button',{name:'Get AI feedback'}).click()
    await page.getByRole('button',{name:'Prepare reports'}).click()
    const send = page.getByRole('button',{name:'Send to Personal',exact:true})
    await expect(page.getByRole('link',{name:'Authorize in Personal'})).toHaveCount(0)
    await expect(page.getByRole('button',{name:/Check authorization|Request new authorization|Prepare Personal assessment/})).toHaveCount(0)
    await expect(send).toHaveCount(0)
    await page.getByRole('button',{name:'Preview Personal report'}).click()
    const preview=page.locator('.report-private-preview')
    await expect(preview).toContainText('Knowledge assessment')
    await expect(preview).toContainText('70%')
    await expect(preview).not.toContainText('Unassessed')
    expect(calls).not.toContain('report.knowledge.send')
    await send.click()
    await expect(page.getByRole('link',{name:'Open Personal report'})).toHaveAttribute('href',/knowledgeReport=private-staged/)
    await expect(send).toHaveCount(0)
    expect(calls.filter(x=>x.startsWith('report.'))).toEqual(['report.generate','report.knowledge.prepare','report.knowledge.send'])
  })
  for(const waiting of [true,false]) test('direct Work send only confirms a receipt: waiting='+waiting,async({page})=>{
  await fixture(page,{initial:true,work:true,questionCount:1,queued:waiting,queueError:'work_report_reauthorization_required'})
  await page.getByRole('button',{name:/Batch processing/}).click()
  await page.getByLabel('Your answer',{exact:true}).fill('One scoped worker per batch')
  await page.getByRole('button',{name:'Get AI feedback'}).click()
  await page.getByRole('button',{name:'Prepare reports'}).click()
  await expect(page.getByRole('button',{name:'Preview Personal report'})).toBeVisible()
  await page.getByRole('button',{name:'Send to Work'}).click()
  await expect(page.locator('.report-exact-preview')).toHaveCount(0)
  const toast=page.locator('.agent-notice[data-tone=success]')
  if(waiting){
    await expect(page.locator('.report-panel')).toContainText('same Work account')
    await expect(toast).toHaveCount(0)
    await expect(page.locator('#work-report-title')).toBeDisabled()
  }else{
    await expect(toast).toContainText('Work report saved on the server.')
    await page.reload()
    await expect(page.getByRole('link',{name:'Open Work report'})).toBeVisible()
    await expect(page.getByRole('button',{name:'Send to Work'})).toHaveCount(0)
  }
})

test('report generation blocks the workspace and intentionally cancelled preparation is neutral',async({page})=>{
  await fixture(page,{initial:true,work:true,questionCount:1})
  await page.getByRole('button',{name:/Batch processing/}).click()
  await page.getByLabel('Your answer',{exact:true}).fill('Test')
  await page.getByRole('button',{name:'Get AI feedback'}).click()
  let release!:()=>void
  const gate=new Promise<void>(r=>{release=r})
  await page.route('**/api/v1/operations',async route=>{
    if(route.request().postDataJSON().method!=='work.report.generate') return route.fallback()
    await gate
    return route.fulfill({status:400,json:{error:'cancelled'}})
  })
  await page.route('**/api/v1/operations/*/cancel',async route=>{
    release()
    return route.fulfill({json:{cancelled:true}})
  })
  await page.getByRole('button',{name:'Prepare reports'}).click()
  const dialog=page.getByRole('dialog')
  try {
    await expect(dialog).toBeVisible()
    expect(await dialog.evaluate(d=>d.matches(':modal') && d.getBoundingClientRect().height>=innerHeight-1)).toBe(true)
    await dialog.getByRole('button',{name:'Cancel operation'}).click()
    await expect(page.getByText('Operation cancelled.')).toBeVisible()
    await expect(page.getByRole('alert')).toHaveCount(0)
  } finally { release() }
})

test('Work staged review through graded answers to a single durable receipt',async({page})=>{
  const assets = process.env.SENSEI_INSTALLED_UI
  if (assets) await page.route('**/*', route=>{
    const url = new URL(route.request().url())
    if(url.origin !== 'http://127.0.0.1:5197') return route.abort()
    if(url.pathname === '/') return route.fulfill({path:assets+'/index.html'})
    if(/^\/assets\/[a-zA-Z0-9._-]+$/.test(url.pathname)) return route.fulfill({path:assets+url.pathname})
    return route.abort()
  })
  const calls:string[]=[]
  page.on('request',r=>{if(r.url().endsWith('/operations')&&r.method()==='POST') calls.push(r.postDataJSON().method)})
  await fixture(page,{work:true,findings:true})
  await prepareReview(page)
  await page.getByRole('button',{name:'Run code review'}).click()
  await page.getByLabel('Explanation',{exact:true}).fill('Synthetic fixture: the scoped batch is intentional.')
  await page.getByLabel('Finding resolution',{exact:true}).selectOption('Left')
  await page.getByRole('button',{name:'Start questionnaire'}).click()
  const answers=['The worker must not share scoped dependencies across batches.','The await using disposes the scope asynchronously on block exit.','The token reaches Run and the scope disposes during unwinding.','The singleton would outlive this scope and could capture disposed dependencies.']
  for(const [i,answer] of answers.entries()){
    if(i) await page.getByRole('button',{name:'Next question'}).click()
    await page.getByLabel('Your answer',{exact:true}).fill(answer)
  }
  await page.getByRole('button',{name:'Get AI feedback'}).click()
  await expect(page.getByText('Score: 75%').first()).toBeVisible()
  await page.getByRole('button',{name:'Prepare reports'}).click()
  await page.getByRole('button',{name:'Send to Work'}).click()
  await expect(page.locator('.agent-notice[data-tone=success]')).toContainText('Work report saved on the server.')
  if(assets) await page.screenshot({path:'D:/temp/sensei014-receipt.png'})
  await page.reload()
  await expect(page.getByRole('link',{name:'Open Work report'})).toHaveAttribute('href',/report=5b4cbab5-a79f-4645-9024-09059893c057/)
  await expect(page.getByRole('button',{name:'Send to Work'})).toHaveCount(0)
  for(const method of ['review.run','review.questions','quiz.grade','report.generate','report.send']) expect(calls.filter(c=>c==='work.'+method)).toHaveLength(1)
})
