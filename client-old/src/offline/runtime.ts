import type { Goal, Item, Mutation, Session, Setup } from '../learning/contracts'
import { ApiError, getOwnerId, getAccountType } from '../api'
import { LAST_OWNER, update, workspace } from './store'
import { evaluate, schedule, select, versionNumber, versionToken } from './policy'
import { emptySnapshot, type Evaluation, type Exercise, type ItemAction, type Operation, type PackContent, type Projection, type Workspace } from './types'
import { downloadedReadingMaterials } from './reading'

const fail = (message: string): never => { throw new ApiError(message, 409) }
function canonical(value: unknown): string {
  if (Array.isArray(value)) return '[' + value.map(canonical).join(',') + ']'
  if (value !== null && typeof value === 'object') return '{' + Object.entries(value).filter(([, v]) => v !== undefined).sort(([a], [b]) => a.localeCompare(b)).map(([key, v]) => JSON.stringify(key) + ':' + canonical(v)).join(',') + '}'
  return JSON.stringify(value)
}
function required<T>(value: T | undefined, message = 'This content is not downloaded for offline use.'): T { if (value === undefined) throw new Error(message); return value }
function exercise(projection: Projection, id: string) { return required(projection.pack.exercises.find(x => x.id === id)) }
export function project(value: Workspace): Projection {
  const active = required(value.packs.find(x => x.manifest.sha256 === value.activePack), 'Download a learning pack before starting offline practice.')
  const pack = JSON.parse(active.content) as PackContent
  // Earlier owner downloads remain an entitled library after withdrawal or a pack update.
  for (const previous of value.packs.filter(x => x !== active)) {
    const old = JSON.parse(previous.content) as PackContent
    for (const topic of old.topics) if (!pack.topics.some(x => x.concept.id === topic.concept.id)) pack.topics.push(topic)
    for (const roadmap of old.roadmaps) if (!pack.roadmaps.some(x => x.roadmap.id === roadmap.roadmap.id)) pack.roadmaps.push(roadmap)
    for (const e of old.exercises) if (!pack.exercises.some(x => x.id === e.id)) pack.exercises.push(e)
    for (const m of old.materials) if (!pack.materials.some(x => x.id === m.id)) pack.materials.push(m)
    for (const identity of old.materialTranslations ?? []) {
      pack.materialTranslations ??= []
      if (!pack.materialTranslations.some(x => x.materialVersionId === identity.materialVersionId)) pack.materialTranslations.push(identity)
    }
    for (const link of old.exerciseConcepts) if (!pack.exerciseConcepts.some(x => x.exerciseVersionId === link.exerciseVersionId && x.conceptId === link.conceptId)) pack.exerciseConcepts.push(link)
  }
  const result: Projection = { ...structuredClone(value.server ?? emptySnapshot()), pack, manifest: active.manifest, provisional: value.operations.length > 0 }
  for (const operation of value.operations.filter(x => !x.receipt || x.receipt.status === 'accepted' || x.receipt.status === 'deferred')) {
    try { apply(result, operation) } catch { /* Keep the complete operation for explicit conflict recovery; never discard its input. */ }
  }
  reconcileLocal(result, value)
  return result
}
export function downloadedSelection(value: Workspace, projection: Projection, setup: Setup) {
  // A session must be authorized by one exact downloaded snapshot, not a synthetic union of grants.
  const downloads = [...value.packs].reverse().sort((a, b) => Number(b.manifest.sha256 === value.activePack) - Number(a.manifest.sha256 === value.activePack))
  for (const download of downloads) {
    const candidate: Projection = { ...projection, pack: JSON.parse(download.content) as PackContent, manifest: download.manifest, deletedConceptIds: [] }
    if (setup.roadmapStageId && !candidate.pack.roadmaps.some(x => x.stages.some(stage => stage.id === setup.roadmapStageId))) continue
    const chosen = select(candidate, setup)
    if (chosen.length) return { chosen, digest: download.manifest.sha256 }
  }
  return { chosen: [], digest: value.activePack }
}
function makeItem(e: Exercise, id: string, position: number): Item {
  return { id, exerciseVersionId: e.id, conceptId: e.primaryConceptId, position, type: e.type, locale: e.locale, prompt: JSON.parse(e.promptJson), interaction: JSON.parse(e.interactionJson), draft: { answer: null, note: '' }, outcome: null, hintUsed: false, referenceUsed: false, revealed: false, hintCount: (JSON.parse(e.hintsJson) as string[]).length, materialVersionId: e.materialVersionId, feedback: [] }
}
function apply(p: Projection, operation: Operation): unknown {
  const input = operation.payload
  const id = operation.targetId
  const session = p.sessions.find(x => x.id === id)
  switch (operation.kind) {
    case 'session.create': {
      if (session) return session
      const setup = input.setup as Setup
      const items = input.items as { id: string; exerciseVersionId: string }[]
      const created: Session = { id, state: 'Active', position: 0, requestedCount: setup.count, actualCount: items.length, returnContext: setup.returnContext, createdAt: operation.recordedAt, versionToken: versionToken(1), items: items.map((x, index) => makeItem(exercise(p, x.exerciseVersionId), x.id, index)) }
      p.sessions.unshift(created)
      if (setup.enrollmentId && setup.roadmapStageId) {
        const roadmap = p.roadmaps.find(x => x.enrollment?.id === setup.enrollmentId)
        if (roadmap?.enrollment) { roadmap.enrollment.currentStageId = setup.roadmapStageId; roadmap.enrollment.versionToken = versionToken(versionNumber(roadmap.enrollment.versionToken) + 1); const stage = roadmap.stages.find(x => x.stage.id === setup.roadmapStageId); if (stage) stage.traversal = 'Practiced' }
      }
      recordActivity(p, operation, 'Started', id)
      return created
    }
    case 'session.command': {
      const s = required(session, 'Session is waiting for an earlier operation.')
      if (operation.baseVersionToken !== s.versionToken) throw new ApiError('Another tab changed this session. Reload before continuing; your draft is retained.', 412)
      const { action, itemId, command } = input as unknown as ItemAction
      const item = s.items.find(x => x.id === itemId)
      if (itemId) {
        const current = required(item)
        const retry = !!command.previousAttemptId
        if (!retry && (s.state !== 'Active' || current.position !== s.position)) fail('This is not the active item.')
        if (current.outcome && !retry) fail('This item is already complete.')
        if (retry && (action !== 'attempts' || current.outcome !== 'Answered' || !current.feedback.some(x => x.attemptId === command.previousAttemptId))) fail('Only saved objective answers may be retried.')
        if ((command.note ?? '').length > 10000) fail('Notes must contain at most 10000 characters.')
        const e = exercise(p, current.exerciseVersionId)
        const evaluation = JSON.parse(e.evaluationJson) as Evaluation
        if (action === 'draft') current.draft = { answer: command.answer ?? null, note: command.note ?? '' }
        else if (action === 'assistance') {
          if (command.assistance === 'Hint' && current.hintCount) current.hintUsed = true
          else if (command.assistance === 'Reference' && current.materialVersionId) current.referenceUsed = true
          else if (command.assistance === 'Reveal' && current.type === 'Flashcard') current.revealed = true
          else fail('This assistance is unavailable.')
        } else if (action === 'skip') current.outcome = 'Skipped'
        else if (action === 'attempts' || action === 'self-reviews') {
          const rating = command.rating
          if (action === 'self-reviews' && (current.type !== 'Flashcard' || !current.revealed || !['Again', 'Partly', 'Recalled'].includes(rating ?? ''))) fail('Reveal this flashcard and select a self-review rating.')
          const score = action === 'self-reviews' ? null : evaluate(e, required(command.answer ?? undefined, 'Answer is required.'))
          current.feedback.push({ attemptId: required(command.attemptId), resultId: required(command.attemptId), score, selfReview: score === null ? rating! : null, answer: command.answer ?? null, note: command.note ?? '', assisted: current.hintUsed || current.referenceUsed, answerAware: retry, previousAttemptId: command.previousAttemptId ?? null, explanation: evaluation.explanation, referenceAnswer: evaluation.referenceAnswer, receivedAt: operation.recordedAt })
          current.draft.note = command.note ?? ''
          current.outcome = score === null ? 'SelfReviewed' : 'Answered'
        } else fail('Unsupported exercise action.')
        if (action !== 'draft') recordActivity(p, operation, action === 'assistance' ? command.assistance! : action, s.id, itemId, command.attemptId, e.id)
      } else {
        if (action === 'pause' && s.state === 'Active') s.state = 'Paused'
        else if (action === 'resume' && s.state === 'Paused') s.state = 'Active'
        else if (action === 'end' && ['Active', 'Paused'].includes(s.state)) s.state = 'EndedEarly'
        else if (action === 'advance' && ['Active', 'Completed'].includes(s.state) && s.items[s.position]?.outcome) s.position = Math.min(s.position + 1, s.actualCount)
        else fail('This session transition is unavailable.')
        recordActivity(p, operation, action, s.id)
      }
      if (s.state === 'Active' && s.items.every(x => x.outcome)) s.state = 'Completed'
      s.versionToken = versionToken(versionNumber(s.versionToken) + 1)
      return s
    }
    case 'goal.save': {
      const previous = p.goals.find(x => x.id === id)
      if (previous?.archived) fail('Archived goals cannot be restored by a pending edit.')
      if ((previous?.versionToken ?? null) !== operation.baseVersionToken) fail('This goal changed on another device.')
      const body = input as unknown as Pick<Goal, 'intention' | 'conceptIds' | 'roadmapVersionId'>
      if (!body.intention?.trim() || body.intention.length > 500 || !Array.isArray(body.conceptIds) || (body.conceptIds.length === 0) === !body.roadmapVersionId) fail('Choose concepts or a roadmap and supply an intention.')
      const goal: Goal = { ...body, id, intention: body.intention.trim(), archived: false, versionToken: versionToken(previous ? versionNumber(previous.versionToken) + 1 : 1) }
      p.goals = [...p.goals.filter(x => x.id !== id), goal]
      return goal
    }
    case 'goal.archive': {
      const goal = required(p.goals.find(x => x.id === id))
      if (goal.versionToken !== operation.baseVersionToken) fail('This goal changed on another device.')
      goal.archived = true; goal.versionToken = versionToken(versionNumber(goal.versionToken) + 1)
      return undefined
    }
    case 'roadmap.enroll': {
      const roadmap = required(p.roadmaps.find(x => x.roadmap.id === input.roadmapVersionId))
      if (roadmap.enrollment) fail('This roadmap is already followed.')
      roadmap.enrollment = { id, roadmapVersionId: roadmap.roadmap.id, currentStageId: roadmap.stages[0]?.stage.id ?? null, paused: false, versionToken: versionToken(1) }
      return roadmap.enrollment
    }
    case 'roadmap.update': {
      const roadmap = required(p.roadmaps.find(x => x.enrollment?.id === id))
      const enrollment = required(roadmap.enrollment ?? undefined)
      if (enrollment.versionToken !== operation.baseVersionToken) fail('This roadmap changed on another device.')
      enrollment.paused = !!input.paused
      if (input.stageId) {
        const stage = required(roadmap.stages.find(x => x.stage.id === input.stageId))
        if (!['Visited', 'Skipped'].includes(String(input.traversal ?? 'Visited'))) fail('Unsupported roadmap action.')
        if (stage.traversal !== 'Practiced' || input.traversal === 'Skipped') stage.traversal = String(input.traversal ?? 'Visited')
        enrollment.currentStageId = stage.stage.id
      }
      enrollment.versionToken = versionToken(versionNumber(enrollment.versionToken) + 1)
      return enrollment
    }
    case 'profile.assessment':
    case 'profile.interest': {
      if (p.deletedConceptIds.includes(id)) fail('This concept has been removed.')
      let preference = p.preferences.find(x => x.conceptId === id)
      if (!preference) { preference = { conceptId: id, interested: false, selfAssessment: null, assessmentVersion: 0, interestVersion: 0 }; p.preferences.push(preference) }
      const current = operation.kind === 'profile.assessment' ? preference.assessmentVersion : preference.interestVersion
      if ((operation.baseVersionToken ? versionNumber(operation.baseVersionToken) : 0) !== current) fail('This preference changed on another device.')
      if (operation.kind === 'profile.assessment') {
        if (!['Unfamiliar', 'PartlyFamiliar', 'Confident'].includes(String(input.selfAssessment))) fail('Choose a valid self-assessment.')
        preference.selfAssessment = input.selfAssessment as typeof preference.selfAssessment; preference.assessmentVersion++
      } else { preference.interested = !!input.interested; preference.interestVersion++ }
      return preference
    }
    case 'material.view': recordActivity(p, operation, 'MaterialViewed', null, null, undefined, undefined, id); return undefined
    default: fail('Unsupported offline operation.')
  }
}
function recordActivity(p: Projection, op: Operation, kind: string, sessionId: string | null, itemId: string | null = null, attemptId?: string, exerciseVersionId?: string, materialVersionId?: string) {
  p.activity.push({ id: op.operationId, kind, receivedAt: op.recordedAt, sessionId, attemptId: attemptId ?? null, itemId, exerciseVersionId, materialVersionId } as Projection['activity'][number])
}
function reconcileLocal(p: Projection, value: Workspace) {
  const canonicalAttempts = new Set(value.server.sessions.flatMap(s => s.items.flatMap(i => i.feedback.map(f => f.attemptId))))
  for (const topic of p.pack.topics) {
    const concept = topic.concept.id
    const versions = new Set(p.pack.exerciseConcepts.filter(x => x.conceptId === concept).map(x => x.exerciseVersionId))
    const all = p.sessions.flatMap(s => s.items.filter(i => versions.has(i.exerciseVersionId)).flatMap(i => i.feedback.map(f => ({ ...f, sessionId: s.id, familyId: exercise(p, i.exerciseVersionId).familyId }))))
    const local = all.filter(x => !canonicalAttempts.has(x.attemptId))
    if (!local.length) continue
    let knowledge = p.knowledge.find(x => x.conceptId === concept)
    if (!knowledge) { knowledge = { conceptId: concept, familyCount: 0, assistedCount: 0, selfReviewCount: 0, qualifyingFamilies: 0, qualifyingSessions: 0, correctness: null, observationIds: [], nextPositiveReviewAt: null }; p.knowledge.push(knowledge) }
    const serverFamilies = new Set(all.filter(x => canonicalAttempts.has(x.attemptId)).map(x => x.familyId))
    const newFamilies = [...new Map(local.filter(x => x.score !== null && !x.answerAware && !serverFamilies.has(x.familyId)).map(x => [x.familyId, x])).values()]
    const unassisted = newFamilies.filter(x => !x.assisted)
    const count = knowledge.familyCount
    const denominator = count + newFamilies.length
    if (denominator) knowledge.correctness = ((knowledge.correctness ?? 0) * count + newFamilies.reduce((sum, x) => sum + (x.score ?? 0), 0)) / denominator
    knowledge.familyCount += newFamilies.length
    knowledge.assistedCount += local.filter(x => x.assisted).length
    knowledge.selfReviewCount += local.filter(x => x.selfReview).length
    knowledge.qualifyingFamilies += unassisted.length
    knowledge.qualifyingSessions += new Set(unassisted.map(x => x.sessionId)).size
    const review = schedule(concept, all, p.manifest.reviewIntervals, p.manifest.reviewPolicyVersion)
    if (review) {
      // A disconnected clock cannot establish that successes were spaced apart. Keep existing
      // steps (or reset on an objective error); only the server admits positive interval advances.
      const cap = local.some(x => x.score === 0 && !x.answerAware) ? 0 : value.server.reviews.find(x => x.conceptId === concept)?.stage ?? 0
      if (review.stage > cap) {
        review.stage = cap
        const latest = [...local].filter(x => x.score !== null && !x.answerAware).sort((a, b) => a.receivedAt.localeCompare(b.receivedAt)).at(-1)
        if (latest) review.dueAt = new Date(Date.parse(latest.receivedAt) + p.manifest.reviewIntervals[cap] * 86400000).toISOString()
      }
      p.reviews = [...p.reviews.filter(x => x.conceptId !== concept), review]
    }
    for (const roadmap of p.roadmaps) for (const stage of roadmap.stages.filter(x => x.stage.conceptId === concept)) {
      stage.evidence = knowledge
      stage.evidenceStatus = knowledge.qualifyingFamilies >= stage.stage.minimumFamilies && knowledge.qualifyingSessions >= stage.stage.minimumSessions && (knowledge.correctness ?? 0) >= stage.stage.minimumCorrectness ? 'Evidence requirement met (provisional)' : stage.availableFamilies < stage.stage.minimumFamilies ? 'Insufficient exercise coverage' : 'More evidence needed (provisional)'
    }
  }
}

export async function localCommand(kind: string, targetId: string, payload: Record<string, unknown>, baseVersionToken: string | null = null, operationId: string = crypto.randomUUID()): Promise<unknown> {
  const owner = getOwnerId()
  const result = await update(owner, value => {
    if (!value.enabled || owner !== getOwnerId()) fail('Account changed. Pending work was not sent.')
    const previous = value.operations.find(x => x.operationId === operationId) ?? value.acknowledgedOperations?.find(x => x.operationId === operationId)
    if (previous) {
      if (previous.kind !== kind || previous.targetId !== targetId || canonical(previous.payload) !== canonical(payload)) fail('This operation ID is already used by another command.')
      const p = project(value)
      return kind.startsWith('session.') ? p.sessions.find(x => x.id === targetId) : kind.startsWith('goal.') ? p.goals.find(x => x.id === targetId) : kind.startsWith('roadmap.') ? p.roadmaps.find(x => x.enrollment?.id === targetId)?.enrollment : kind.startsWith('profile.') ? p.preferences.find(x => x.conceptId === targetId) : undefined
    }
    const p = project(value)
    const pending = value.operations.filter(x => !x.receipt || x.receipt.status !== 'accepted')
    const predecessor = [...pending].reverse().find(x => x.targetId === targetId)
    const enrollment = [...pending].reverse().find(x => x.kind === 'roadmap.enroll' && (payload.setup as Setup | undefined)?.enrollmentId === x.targetId)
    const dependencies = [...new Set([predecessor?.operationId, enrollment?.operationId].filter((x): x is string => !!x))]
    const operation: Operation = { operationId, schemaVersion: 1, deviceId: value.deviceId, clientSequence: value.sequence + 1, recordedAt: new Date().toISOString(), kind, targetId, baseVersionToken, payload, dependsOn: dependencies }
    const result = apply(p, operation)
    value.sequence++; value.operations.push(operation); value.error = ''
    return result
  })
  window.dispatchEvent(new Event('sensei-sync-needed'))
  return result
}

export async function resolveOperation(operationId: string, keep: boolean) {
  const owner = getOwnerId()
  await update(owner, value => {
    const ids = new Set([operationId])
    for (const operation of value.operations) if (operation.dependsOn.some(x => ids.has(x))) ids.add(operation.operationId)
    const affected = value.operations.filter(x => ids.has(x.operationId))
    value.resolvedOperations = [...(value.resolvedOperations ?? []), ...affected]
    value.operations = value.operations.filter(x => !ids.has(x.operationId))
    if (!keep) return
    const projection = project(value)
    const remap = new Map<string, string>()
    for (const old of affected) {
      const operation = structuredClone(old)
      operation.operationId = crypto.randomUUID(); remap.set(old.operationId, operation.operationId)
      operation.receipt = undefined; operation.clientSequence = ++value.sequence; operation.recordedAt = new Date().toISOString()
      operation.dependsOn = operation.dependsOn.filter(x => !ids.has(x) || remap.has(x)).map(x => remap.get(x) ?? x)
      const id = operation.targetId
      if (operation.kind === 'goal.save' || operation.kind === 'goal.archive') {
        const current = projection.goals.find(x => x.id === id)
        if (current?.archived) fail('This goal was archived. Its old edit cannot restore it; export the edit instead.')
        operation.baseVersionToken = current?.versionToken ?? null
      } else if (operation.kind.startsWith('profile.')) {
        const current = projection.preferences.find(x => x.conceptId === id)
        const version = operation.kind === 'profile.assessment' ? current?.assessmentVersion : current?.interestVersion
        operation.baseVersionToken = version ? versionToken(version) : null
      } else if (operation.kind === 'roadmap.update') operation.baseVersionToken = projection.roadmaps.find(x => x.enrollment?.id === id)?.enrollment?.versionToken ?? null
      else fail('Export this session input before choosing the server version. Completed answers cannot be overwritten.')
      apply(projection, operation)
      value.operations.push(operation)
    }
  })
  window.dispatchEvent(new Event('sensei-sync-needed'))
}

export async function offlineRequest<T>(path: string, body?: unknown, version?: string, method = 'GET'): Promise<{ value: T } | null> {
  if (getAccountType() === 'Work') return null
  const owner = getOwnerId()
  if (!owner) return null
  // Online catalogue reads never need to deserialize a downloaded workspace.
  if (method === 'GET' && path.split('?')[0].replace(/\/$/, '') === 'learning/reading-catalogue' && typeof navigator !== 'undefined' && navigator.onLine) return null
  let value: Workspace | undefined
  try { value = await workspace(owner) }
  catch {
    if (localStorage.getItem(LAST_OWNER) === owner) throw new Error('Could not open device storage. Close other Sensei++ tabs and retry. This change was not saved on this device.')
    return null
  }
  if (!value?.enabled || !value.activePack) return null
  if (getOwnerId() !== owner) throw new ApiError('Account changed. Reload this page.', 409)
  const p = project(value)
  const url = new URL(path, 'https://sensei.local/')
  const segments = url.pathname.replace(/^\//, '').split('/')
  const [area, resource, id, part, itemId, action] = segments
  const envelope = (items: unknown[]) => ({ items, nextCursor: null })
  let result: unknown
  const input = (body ?? {}) as Record<string, unknown>
  if (method === 'GET') {
    if (area === 'learning' && resource === 'reading-catalogue') {
      result = { topics: p.pack.topics.map(x => ({ ...x, concept: { ...x.concept, versionToken: versionToken(x.concept.version) } })), materials: downloadedReadingMaterials(p) }
    } else if (area === 'learning' && resource === 'reading-materials') {
      if (typeof navigator !== 'undefined' && navigator.onLine) return null
      const cards = downloadedReadingMaterials(p)
      if (id) {
        const material = required(cards.find(card => card.id === id))
        result = { material, blocks: JSON.parse(required(p.pack.materials.find(m => m.id === id)).blocksJson) }
      } else result = cards.filter(card => !url.searchParams.has('conceptId') || card.concepts.some(concept => concept.id === url.searchParams.get('conceptId')))
    } else if (area === 'learning' && resource === 'topics') {
      let topics = p.pack.topics.map(x => ({ ...x, concept: { ...x.concept, versionToken: versionToken(x.concept.version) } }))
      const search = (url.searchParams.get('search') ?? '').toLowerCase(), parent = url.searchParams.get('parent')
      topics = topics.filter(x => (!search || (x.concept.name + x.concept.key).toLowerCase().includes(search)) && (!parent || x.relations.some(r => r.kind === 'PartOf' && r.sourceId === x.concept.id && r.targetId === parent)))
      result = id ? required(topics.find(x => x.concept.id === id)) : envelope(topics)
    } else if (area === 'learning' && resource === 'materials') {
      const material = required(p.pack.materials.find(x => x.id === id)); result = { ...material, blocks: JSON.parse(material.blocksJson) }
    } else if (area === 'learning' && resource === 'sessions') {
      if (!id) result = envelope(p.sessions.filter(x => url.searchParams.get('resumable') !== 'true' || ['Active', 'Paused'].includes(x.state)))
      else {
        const s = required(p.sessions.find(x => x.id === id))
        if (part === 'items' && action === 'assistance') {
          const item = required(s.items.find(x => x.id === itemId)), e = exercise(p, item.exerciseVersionId)
          result = { hints: item.hintUsed ? JSON.parse(e.hintsJson) : [], reference: item.referenceUsed ? item.materialVersionId : null, answer: item.revealed ? (JSON.parse(e.evaluationJson) as Evaluation).referenceAnswer : null }
        } else result = s
      }
    } else if (area === 'learning' && resource === 'goals') result = envelope(p.goals)
    else if (area === 'learning' && resource === 'roadmaps') result = id ? required(p.roadmaps.find(x => x.roadmap.id === id)) : envelope(p.roadmaps.map(x => x.roadmap))
    else if (area === 'learning' && resource === 'roadmap-enrollments') result = envelope(p.roadmaps.flatMap(x => x.enrollment ? [x.enrollment] : []))
    else if (area === 'learning' && resource === 'activity') {
      const concept = url.searchParams.get('conceptId')
      result = envelope(p.activity.filter(a => !concept || p.pack.exercises.some(e => e.id === a.exerciseVersionId && e.primaryConceptId === concept) || p.pack.materials.some(m => m.id === a.materialVersionId && m.conceptId === concept)).sort((a, b) => b.receivedAt.localeCompare(a.receivedAt)))
    } else if (area === 'evidence' && resource === 'knowledge') result = id ? p.knowledge.find(x => x.conceptId === id) ?? { conceptId: id, familyCount: 0, assistedCount: 0, selfReviewCount: 0, qualifyingFamilies: 0, qualifyingSessions: 0, correctness: null, observationIds: [], nextPositiveReviewAt: null } : envelope(p.knowledge)
    else if (area === 'evidence' && resource === 'observations') return null // Authoritative evidence controls remain online.
    else return null
  } else if (area === 'learning' && resource === 'session-previews') {
    const setup = input as unknown as Setup, { chosen } = downloadedSelection(value, p, setup)
    result = { requestedCount: setup.count, actualCount: chosen.length, estimatedSeconds: chosen.reduce((sum, x) => sum + x.estimatedSeconds, 0), englishFallback: chosen.some(x => x.locale !== setup.locale), unavailableReason: chosen.length ? null : 'No downloaded exercises are available for these filters.' }
  } else if (area === 'learning' && resource === 'sessions') {
    if (!id) {
      if (p.sessions.some(x => ['Active', 'Paused'].includes(x.state))) fail('Resume or end the existing session first.')
      const setup = input.setup as Setup, { chosen, digest } = downloadedSelection(value, p, setup)
      if (!chosen.length) fail('No downloaded exercises are available for these filters.')
      const sessionId = crypto.randomUUID()
      const session = await localCommand('session.create', sessionId, { packDigest: digest, setup, items: chosen.map(x => ({ id: crypto.randomUUID(), exerciseVersionId: x.id })) }, null, input.operationId as string) as Session
      result = { outcomeId: sessionId, receiptVersionToken: versionToken(1), replayed: false, session } satisfies Mutation
    } else {
      const command = { ...input } as ItemAction['command'] & { operationId?: string }
      delete command.operationId
      const actualAction = part === 'items' ? action : part
      if (actualAction === 'attempts' || actualAction === 'self-reviews') command.attemptId ??= input.operationId as string
      const session = await localCommand('session.command', id, { action: actualAction, itemId: part === 'items' ? itemId : null, command }, version ?? null, input.operationId as string) as Session
      result = { outcomeId: command.attemptId ?? itemId ?? id, receiptVersionToken: session.versionToken, replayed: false, session } satisfies Mutation
    }
  } else if (area === 'learning' && resource === 'goals') result = await localCommand(method === 'DELETE' ? 'goal.archive' : 'goal.save', id ?? crypto.randomUUID(), input, version ?? null)
  else if (area === 'learning' && resource === 'roadmap-enrollments') {
    const enrollment = await localCommand(id ? 'roadmap.update' : 'roadmap.enroll', id ?? crypto.randomUUID(), input, version ?? null, input.operationId as string)
    result = enrollment
  } else if (area === 'learning' && resource === 'material-views') { await localCommand('material.view', input.materialVersionId as string, input, null, input.operationId as string); result = { operationId: input.operationId, materialVersionId: input.materialVersionId, replayed: false } }
  else return null
  return { value: result as T }
}
