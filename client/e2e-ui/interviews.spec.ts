import { selectInterfaceLanguage } from './helpers/account-menu'
import { expect, test, type Page, type WebSocketRoute } from '@playwright/test'

test.use({ launchOptions: { args: ['--use-fake-device-for-media-stream', '--use-fake-ui-for-media-stream'] } })

const id = 'fe760f41-45e8-488a-91cf-aabac9db3167'
const qid = 'a108567e-ecab-4708-8fe3-052d6b2c76f8'
const question = { id: qid, parentId: null, position: 0, topic: 'async', prompt: 'Explain async/await and cancellation.', answer: '', assisted: false, assessmentPending: false, rubric: 'Await does not block a thread during asynchronous I/O. Cancellation is cooperative.', explanation: 'Separate waiting from doing work.' }
function data(mode: 'Text' | 'Human' | 'Voice' = 'Text') { return { id, mode, targetKind: 'Role', target: 'Junior C# / .NET backend developer', level: 'junior', language: 'en', planVersion: 'fixture-v1', status: 'Active', createdAt: '2026-11-28T14:00:00Z', version: 1, activeQuestionId: qid, followupRound: false, failure: null as string | null, coverage: 'Reviewed C#/.NET question pack.', questions: [structuredClone(question)], turns: [] as { id: string; questionId: string; speaker: string; text: string; createdAt: string }[], feedback: [] as { questionId: string; score: number; summary: string; evidence: string; nextStep: string; followup: string; model: string }[] } }
async function fixtures(page: Page, mode: 'Text' | 'Human' | 'Voice' = 'Text', work = false, eligible = true) {
  const state = { ...data(mode), ownerIsInterviewer: work }; const requests: { action: string; body: Record<string, unknown> }[] = []; let authReads = 0; let guestEnded = false; let exists = false
  const view = (guest = false) => ({ ...state, questions: state.questions.map(q => ({ ...q, rubric: guest !== work || !work && state.status === 'Completed' ? q.rubric : null, explanation: guest !== work || !work && state.status === 'Completed' ? q.explanation : null })), feedback: guest !== work || !work && state.status === 'Completed' ? state.feedback : [] })
  await page.route('**/health', route => route.fulfill({ json: { status: 'Healthy' } }))
  await page.route('**/api/v1/**', async route => {
    const path = new URL(route.request().url()).pathname.replace(/\/$/, ''); const method = route.request().method()
    if (path === '/api/v1/auth/me') { authReads++; return route.fulfill({ json: { id: '38c9c405-e215-4376-879a-e4ede44ca3fa', email: 'practice@example.test', displayName: 'Interview tester', accountType: work ? 'Work' : 'Personal' } }) }
    if (path === '/api/v1/profile') return route.fulfill({ status: 404, json: { title: 'No profile in this fixture' } })
    if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'csrf-fixture' } })
    if (path === '/api/v1/interviews/access') return route.fulfill({ json: { canConduct: eligible } })
    if (path === '/api/v1/interviews/runtimes') return route.fulfill({ json: { languageModel: false, transcription: false, speech: false, profile: 'fixture', detail: 'Test fixture' } })
    if (path === '/api/v1/interviews' && method === 'GET') return route.fulfill({ json: { items: exists ? [state] : [] } })
    if (path === '/api/v1/interviews' && method === 'POST') { const setup = route.request().postDataJSON(); Object.assign(state, setup); exists = true; requests.push({ action: 'create', body: setup }); return route.fulfill({ status: 201, json: view() }) }
    if (path === '/api/v1/interview-guest/join') { requests.push({ action: 'join', body: route.request().postDataJSON() }); return route.fulfill({ json: { sessionId: id, token: 'a'.repeat(64), expiresAt: '2026-11-28T16:00:00Z' } }) }
    const guest = path.startsWith('/api/v1/interview-guest/')
    if (guest && guestEnded) return route.fulfill({ status: 403, json: { title: 'Interview access ended' } })
    if (path.endsWith(`/${id}`) && method === 'GET') return route.fulfill({ json: view(guest) })
    if (path.endsWith(`/${id}`) && method === 'DELETE') return route.fulfill({ status: 204 })
    if (path.includes(`/${id}/`)) {
      const action = path.split('/').at(-1)!; const body = route.request().postDataJSON() as Record<string, unknown>; requests.push({ action, body }); state.version++
      if (action === 'invite') return route.fulfill({ json: { sessionId: id, invitation: 'b'.repeat(64), expiresAt: '2026-11-28T14:15:00Z' } })
      if (action === 'revoke') { guestEnded = true; return route.fulfill({ status: 204 }) }
      if (action === 'draft') state.questions[0].answer = String(body.text)
      if (action === 'pause') state.status = 'Paused'
      if (action === 'resume') state.status = 'Active'
      if (action === 'help') { state.questions[0].assisted = true; state.turns.push({ id: crypto.randomUUID(), questionId: qid, speaker: 'Help', text: question.explanation, createdAt: '2026-11-28T14:01:00Z' }) }
      if (action === 'observation') state.turns.push({ id: crypto.randomUUID(), questionId: qid, speaker: 'Observation', text: String(body.text), createdAt: '2026-11-28T14:01:00Z' })
      if (action === 'submit' || action === 'complete' || action === 'retry') { state.status = 'Completed'; state.feedback = [{ questionId: qid, score: 2, summary: 'Explained non-blocking I/O; explain cooperative cancellation next.', evidence: state.questions[0].answer, nextStep: 'Practise passing CancellationToken through the call chain.', followup: '', model: 'browser-fixture' }] }
      if (action === 'cancel') { state.status = 'Cancelled'; guestEnded = true }
      return route.fulfill({ json: view(guest) })
    }
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
  return { state, requests, authReads: () => authReads, endGuest: () => { guestEnded = true } }
}

for (const language of ['en', 'ru'] as const) {
  test(`Work interviewer uses video setup and private guidance in ${language}`, async ({ page }, info) => {
    const f = await fixtures(page, 'Human', true)
    await page.goto('/interviews')
    await selectInterfaceLanguage(page, language)
    const ru = language === 'ru'
    await page.getByRole('button', { name: ru ? 'Подготовить интервью' : 'Prepare an interview', exact: true }).click()
    await expect(page.getByRole('radio')).toHaveCount(0)
    await expect(page.getByText(ru ? 'Письменная тренировка' : 'Written practice', { exact: true })).toHaveCount(0)
    await page.evaluate(() => window.scrollTo(0, 0))
    await page.screenshot({ animations: 'disabled', path: `test-results/interviews/${info.project.name}-work-setup-${language}.png`, fullPage: true })
    await page.getByRole('button', { name: ru ? 'Начать интервью' : 'Start interview', exact: true }).click()
    await expect(page.getByRole('heading', { name: ru ? 'Комната интервьюера' : 'Interviewer room', exact: true })).toBeVisible()
    expect(f.requests.find(r => r.action === 'create')?.body.mode).toBe('Human')
    await expect(page.getByRole('heading', { name: ru ? 'Пригласить кандидата' : 'Invite a candidate', exact: true })).toBeVisible()
    await expect(page.getByText(question.rubric, { exact: true })).toBeVisible()
    await expect(page.getByRole('button', { name: ru ? 'Отправить ответ' : 'Send answer', exact: true })).toHaveCount(0)
    await page.getByRole('button', { name: ru ? 'Создать приглашение' : 'Create invitation', exact: true }).click()
    await expect(page.getByLabel(ru ? 'Ссылка приглашения' : 'Invitation link')).toHaveValue(new RegExp(`/candidate-interview-room/${id}#invite=`))
    await page.getByLabel(ru ? 'Ваше наблюдение для итогового разбора' : 'Your observation for the final review').fill('Private interviewer note')
    await page.getByRole('button', { name: ru ? 'Сохранить наблюдение' : 'Save observation', exact: true }).click()
    expect(f.requests.some(r => r.action === 'observation')).toBe(true)
    await page.evaluate(() => window.scrollTo(0, 0))
    await page.screenshot({ animations: 'disabled', path: `test-results/interviews/${info.project.name}-work-room-${language}.png`, fullPage: true })
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true)
    await page.getByRole('button', { name: ru ? 'Завершить интервью; отметить остальные вопросы пропущенными' : 'Finish interview; mark remaining questions skipped', exact: true }).click()
    await expect(page.getByText(ru ? 'Разбор ИИ по ответам кандидата. Сохранённые результаты доступны только интервьюеру.' : 'AI feedback on the candidate’s answers. Saved results are visible only to you.', { exact: true })).toBeVisible()
    await expect(page.getByRole('heading', { name: ru ? 'Что потренировать дальше' : 'What to practise next', exact: true })).toHaveCount(0)
    await page.evaluate(() => window.scrollTo(0, 0))
    await page.screenshot({ animations: 'disabled', path: `test-results/interviews/${info.project.name}-work-review-${language}.png`, fullPage: true })
  })

  test(`invited candidate answers without private guidance in ${language}`, async ({ page }, info) => {
    const f = await fixtures(page, 'Human', true)
    await page.goto(`/candidate-interview-room/${id}#invite=${'b'.repeat(64)}`)
    await selectInterfaceLanguage(page, language)
    const ru = language === 'ru'
    await expect(page.getByText(ru ? /Стенограмма и разбор ИИ сохраняются у интервьюера/ : /The interviewer retains the transcript and AI feedback/)).toBeVisible()
    await page.getByRole('button', { name: ru ? 'Войти как кандидат' : 'Join as candidate', exact: true }).click()
    await expect(page.getByRole('heading', { name: ru ? 'Комната кандидата' : 'Candidate room', exact: true })).toBeVisible()
    expect(f.authReads()).toBe(0)
    await expect(page.getByText(question.rubric, { exact: true })).toHaveCount(0)
    await expect(page.getByRole('heading', { name: ru ? 'План вопросов' : 'Question guide', exact: true })).toHaveCount(0)
    await expect(page.getByRole('button', { name: ru ? 'Создать приглашение' : 'Create invitation', exact: true })).toHaveCount(0)
    await page.getByLabel(ru ? 'Или напишите ответ' : 'Or type your answer').fill('Await does not block a thread.')
    await page.getByRole('button', { name: ru ? 'Отправить ответ' : 'Send answer', exact: true }).click()
    expect(f.requests.some(r => r.action === 'turn' && r.body.text === 'Await does not block a thread.')).toBe(true)
    await page.evaluate(() => window.scrollTo(0, 0))
    await page.screenshot({ animations: 'disabled', path: `test-results/interviews/${info.project.name}-candidate-${language}.png`, fullPage: true })
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true)
    f.endGuest()
    await expect(page.getByRole('heading', { name: ru ? 'Доступ кандидата завершён' : 'Candidate access has ended', exact: true })).toBeVisible({ timeout: 7000 })
  })
}

test('a fresh candidate invitation takes precedence over a cached guest token', async ({ page }) => {
  const f = await fixtures(page, 'Human', true)
  const key = `sensei:interview-guest:${id}`
  const invitation = 'b'.repeat(64)
  await page.addInitScript(key => sessionStorage.setItem(key, 'expired-guest-token'), key)
  await page.goto(`/candidate-interview-room/${id}#invite=${invitation}`)
  await selectInterfaceLanguage(page, 'en')
  await page.getByRole('button', { name: 'Join as candidate', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Candidate room', exact: true })).toBeVisible()
  expect(f.requests.filter(r => r.action === 'join').map(r => r.body.invitation)).toEqual([invitation])
  expect(await page.evaluate(key => sessionStorage.getItem(key), key)).toBe('a'.repeat(64))
})

test('developer-only Work account has no Interviews tab or direct interview screen', async ({ page }) => {
  await fixtures(page, 'Human', true, false)
  await page.goto(`/interviews/${id}`)
  await expect(page).toHaveURL(/\/learn$/)
  await expect(page.getByRole('link', { name: 'Interviews', exact: true })).toHaveCount(0)
  await expect(page.getByRole('heading', { name: 'Interviewer room', exact: true })).toHaveCount(0)
})

test('setup preserves all entry points, formats and independent interview language', async ({ page }, info) => {
  const fixture = await fixtures(page)
  await page.goto('/interviews')
  await page.getByRole('button', { name: 'Prepare an interview', exact: true }).click()
  await page.getByLabel('Interview language', { exact: true }).selectOption('ru')
  await page.getByLabel('Prepare for', { exact: true }).selectOption('Vacancy')
  await page.getByLabel('Paste the job description').fill('Junior C# .NET developer with SQL and async skills.')
  await page.getByRole('radio', { name: /Interview with a person/ }).check()
  await page.evaluate(() => window.scrollTo(0, 0))
  await page.screenshot({ animations: 'disabled', path: `test-results/interviews/${info.project.name}-setup.png`, fullPage: true })
  expect(await page.evaluate(() => { const width = document.documentElement.clientWidth; return document.documentElement.scrollWidth <= width && [...document.querySelectorAll('.interview-actions button')].every(b => { const r = b.getBoundingClientRect(); return r.left >= 0 && r.right <= width + 1 }) })).toBe(true)
  await page.getByRole('button', { name: 'Start interview', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Your practice session' })).toBeVisible()
  expect(fixture.requests.find(r => r.action === 'create')?.body).toMatchObject({ mode: 'Human', targetKind: 'Vacancy', language: 'ru' })
})

test('written answers, requested help, pause and private saved review are usable', async ({ page }, info) => {
  const { requests } = await fixtures(page)
  await page.goto(`/interviews/${id}`)
  await page.getByLabel('Your answer', { exact: true }).fill('Await waits for I/O without blocking. CancellationToken is cooperative.')
  await page.getByRole('button', { name: 'Save draft', exact: true }).click()
  await page.getByRole('button', { name: 'Request a hint', exact: true }).click()
  await expect(page.getByText('Help requested; this is marked in your review.')).toBeVisible()
  await page.getByRole('button', { name: 'Request a pause', exact: true }).click()
  await expect(page.getByLabel('Your answer', { exact: true })).toBeDisabled()
  await page.getByRole('button', { name: 'Resume', exact: true }).click()
  await expect(page.getByText(question.rubric, { exact: true })).toHaveCount(0)
  await page.getByRole('button', { name: 'Submit answers', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Your review', exact: true })).toBeVisible()
  await expect(page.getByText('Practice feedback only. Your knowledge scores have not changed.')).toBeVisible()
  await page.getByText('Assessment criteria', { exact: true }).click()
  await expect(page.getByText(question.rubric, { exact: true })).toBeVisible()
  await page.evaluate(() => window.scrollTo(0, 0))
  await page.screenshot({ animations: 'disabled', path: `test-results/interviews/${info.project.name}-review.png`, fullPage: true })
  expect(requests.some(r => r.action === 'draft' && r.body.text === 'Await waits for I/O without blocking. CancellationToken is cooperative.')).toBe(true)
  expect(await page.evaluate(() => { const width = document.documentElement.clientWidth; return document.documentElement.scrollWidth <= width && [...document.querySelectorAll('.interview-actions button')].every(b => { const r = b.getBoundingClientRect(); return r.left >= 0 && r.right <= width + 1 }) })).toBe(true)
})

test('guest joins without authentication, receives guidance and loses saved access', async ({ page }, info) => {
  const f = await fixtures(page, 'Human')
  f.state.feedback.push({ questionId: qid, score: 1, summary: 'Partial answer: ask how cancellation reaches the HTTP operation.', evidence: 'I would cancel it.', nextStep: 'Listen for passing a CancellationToken.', followup: 'Who signals the token?', model: 'browser-fixture' })
  await page.goto(`/interview-room/${id}#invite=${'b'.repeat(64)}`)
  await page.getByRole('button', { name: 'Join as interviewer', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Interviewer room' })).toBeVisible()
  expect(f.authReads()).toBe(0); expect(new URL(page.url()).hash).toBe('')
  await expect(page.getByRole('heading', { name: 'Live AI guidance' })).toBeVisible()
  await expect(page.getByText(question.rubric, { exact: true })).toBeVisible()
  await page.getByLabel('Your observation for the final review').fill('They clarified the request before answering.')
  await page.getByRole('button', { name: 'Save observation', exact: true }).click()
  await selectInterfaceLanguage(page, 'ru')
  await expect(page.getByRole('heading', { name: 'Комната интервьюера' })).toBeVisible()
  await page.evaluate(() => window.scrollTo(0, 0))
  await page.screenshot({ animations: 'disabled', path: `test-results/interviews/${info.project.name}-guest-ru.png`, fullPage: true })
  expect(await page.evaluate(() => { const width = document.documentElement.clientWidth; return document.documentElement.scrollWidth <= width && [...document.querySelectorAll('.interview-actions button')].every(b => { const r = b.getBoundingClientRect(); return r.left >= 0 && r.right <= width + 1 }) })).toBe(true)
  f.endGuest()
  await expect(page.getByRole('heading', { name: 'Доступ интервьюера завершён' })).toBeVisible({ timeout: 7000 })
  await expect(page.getByText(question.rubric, { exact: true })).toHaveCount(0)
})

test('temporary guest fetch failure does not pretend access expired', async ({ page }) => {
  await fixtures(page, 'Human'); await page.goto(`/interview-room/${id}#invite=${'b'.repeat(64)}`)
  await page.getByRole('button', { name: 'Join as interviewer', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Interviewer room' })).toBeVisible()
  await page.route(`**/api/v1/interview-guest/${id}`, route => route.fulfill({ status: 503, json: { title: 'Temporarily offline' } }))
  await expect(page.getByRole('alert')).toContainText('Temporarily offline', { timeout: 7000 })
  await expect(page.getByRole('heading', { name: 'Your interviewer access has ended' })).toHaveCount(0)
})


test('two isolated participants exchange real WebRTC tracks and hang up', async ({ browser, baseURL }, info) => {
  test.skip(info.project.name !== 'desktop', 'One-PC media scenario; responsive layout is covered separately.')
  const ownerContext = await browser.newContext({ baseURL, permissions: ['camera', 'microphone'] })
  const guestContext = await browser.newContext({ baseURL, permissions: ['camera', 'microphone'] })
  // Real generated MediaStream tracks avoid relying on camera hardware or Edge's fake-device flags.
  for (const context of [ownerContext, guestContext]) await context.addInitScript(() => {
    navigator.mediaDevices.getUserMedia = async constraints => {
      const result = new MediaStream()
      if (constraints?.video) {
        const canvas = document.createElement('canvas'); canvas.width = 640; canvas.height = 360
        const paint = () => { const c = canvas.getContext('2d')!; c.fillStyle = '#dff4ff'; c.fillRect(0, 0, 640, 360); c.fillStyle = '#123844'; c.font = '28px sans-serif'; c.fillText('Virtual demo camera ' + Date.now(), 24, 180) }
        paint(); const timer = setInterval(paint, 100); const track = canvas.captureStream(10).getVideoTracks()[0]
        track.addEventListener('ended', () => clearInterval(timer)); result.addTrack(track)
      }
      if (constraints?.audio) {
        const audio = new AudioContext(); const destination = audio.createMediaStreamDestination(); const tone = audio.createOscillator(); tone.connect(destination); tone.start(); await audio.resume()
        const track = destination.stream.getAudioTracks()[0]; track.addEventListener('ended', () => { tone.stop(); void audio.close() }); result.addTrack(track)
      }
      return result
    }
  })
  const peers = new Map<WebSocketRoute, boolean>()
  // The signaling fixture implements the same bounded SignalR frames. Actual hub authorization
  // and revocation are exercised against PostgreSQL/TestServer in InterviewIntegrationTests.
  for (const context of [ownerContext, guestContext]) await context.routeWebSocket('**/realtime/interviews', ws => {
    ws.onMessage(raw => {
      for (const frame of raw.toString().split('\x1e').filter(Boolean)) {
        const m = JSON.parse(frame)
        if (m.protocol) { ws.send('{}\x1e'); continue }
        if (m.target === 'Join') peers.set(ws, !!m.arguments[1])
        if (m.target === 'Signal') for (const [peer, guest] of peers) if (guest !== peers.get(ws)) peer.send(JSON.stringify({ type: 1, target: 'signal', arguments: m.arguments }) + '\x1e')
        if (m.invocationId) ws.send(JSON.stringify({ type: 3, invocationId: m.invocationId }) + '\x1e')
      }
    })
    ws.onClose(() => peers.delete(ws))
  })
  try {
    const candidate = await ownerContext.newPage(); const interviewer = await guestContext.newPage()
    await fixtures(candidate, 'Human'); await fixtures(interviewer, 'Human')
    await candidate.goto(`/interviews/${id}`)
    await interviewer.goto(`/interview-room/${id}#invite=${'b'.repeat(64)}`)
    await interviewer.getByRole('button', { name: 'Join as interviewer', exact: true }).click()
    for (const page of [candidate, interviewer]) {
      await page.getByRole('button', { name: 'Connect to room', exact: true }).click()
      await page.getByRole('button', { name: 'Enable camera and microphone', exact: true }).click()
      await expect(page.getByRole('button', { name: 'Hang up', exact: true })).toBeEnabled()
      await expect.poll(() => page.locator('video').first().evaluate(v => (v as HTMLVideoElement).videoWidth), { timeout: 10000 }).toBeGreaterThan(0)
    }
    await candidate.getByRole('button', { name: 'Call interviewer', exact: true }).click()
    for (const page of [candidate, interviewer]) await expect.poll(() => page.locator('video').nth(1).evaluate(v => (v as HTMLVideoElement).videoWidth)).toBeGreaterThan(0)
    await candidate.getByRole('button', { name: 'Mute call microphone', exact: true }).click()
    expect(await candidate.locator('video').first().evaluate(v => ((v as HTMLVideoElement).srcObject as MediaStream).getAudioTracks()[0].enabled)).toBe(false)
    await candidate.evaluate(() => window.scrollTo(0, 0)); await candidate.screenshot({ animations: 'disabled', path: 'test-results/interviews/desktop-video-connected.png', fullPage: true })
    await candidate.getByRole('button', { name: 'Hang up', exact: true }).click()
    for (const page of [candidate, interviewer]) await expect.poll(() => page.locator('video').first().evaluate(v => (v as HTMLVideoElement).srcObject === null)).toBe(true)
  } finally { await ownerContext.close(); await guestContext.close() }
})


test('AI call speaks, listens automatically, and releases microphone on pause and stop', async ({ page }, info) => {
  test.skip(info.project.name !== 'desktop', 'One-PC automatic audio lifecycle scenario.')
  const fixture = await fixtures(page, 'Voice')
  await page.addInitScript(() => {
    const saved: MediaStreamTrack[] = []; (window as unknown as { interviewTracks: MediaStreamTrack[] }).interviewTracks = saved
    navigator.mediaDevices.getUserMedia = async () => {
      const audio = new AudioContext(); await audio.resume(); const destination = audio.createMediaStreamDestination()
      const track = destination.stream.getAudioTracks()[0]; saved.push(track); track.addEventListener('ended', () => { void audio.close() }); return destination.stream
    }
  })
  const wav = silentPrompt()
  let spoken = 0
  await page.route(`**/api/v1/interviews/${id}/speak`, route => { spoken++; return route.fulfill({ contentType: 'audio/wav', body: wav }) })
  await page.goto(`/interviews/${id}`)
  await page.getByRole('button', { name: 'Start AI call', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Stop listening', exact: true })).toBeVisible()
  expect(spoken).toBe(1)
  await page.getByRole('button', { name: 'Request a pause', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Start AI call', exact: true })).toBeDisabled()
  expect(await page.evaluate(() => (window as unknown as { interviewTracks: MediaStreamTrack[] }).interviewTracks.every(t => t.readyState === 'ended'))).toBe(true)
  expect(fixture.requests.some(r => r.action === 'pause')).toBe(true)
  await page.getByRole('button', { name: 'Resume', exact: true }).click()
  await page.getByRole('button', { name: 'Start AI call', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Stop listening', exact: true })).toBeVisible()
  expect(spoken).toBe(2)
  await page.getByRole('button', { name: 'Stop AI call', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Answer by microphone', exact: true })).toBeVisible()
  expect(await page.evaluate(() => (window as unknown as { interviewTracks: MediaStreamTrack[] }).interviewTracks.every(t => t.readyState === 'ended'))).toBe(true)
})

function silentPrompt() {
  const wav = Buffer.alloc(44 + 3200); wav.write('RIFF'); wav.writeUInt32LE(wav.length - 8, 4); wav.write('WAVEfmt ', 8); wav.writeUInt32LE(16, 16); wav.writeUInt16LE(1, 20); wav.writeUInt16LE(1, 22); wav.writeUInt32LE(16000, 24); wav.writeUInt32LE(32000, 28); wav.writeUInt16LE(2, 32); wav.writeUInt16LE(16, 34); wav.write('data', 36); wav.writeUInt32LE(3200, 40)
  return wav
}

/** Synthetic local audio only; no user microphone or real transcription service. */
async function syntheticTurn(page: Page) {
  await page.addInitScript(() => {
    const tracks: MediaStreamTrack[] = []
    Object.assign(window, { interviewTracks: tracks })
    navigator.mediaDevices.getUserMedia = async () => {
      const context = new AudioContext()
      await context.resume()
      const destination = context.createMediaStreamDestination()
      const source = context.createOscillator()
      source.connect(destination)
      source.start()
      Object.assign(window, { endTone: () => source.stop() })
      const track = destination.stream.getAudioTracks()[0]
      tracks.push(track)
      return destination.stream
    }
  })
}

test('manual voice turn keeps pauses local and retries an unconfirmed save with the same receipt', async ({ page }, info) => {
  const f = await fixtures(page, 'Voice')
  await syntheticTurn(page)
  const received: { operation: string; question: string; bytes: Buffer | null }[] = []
  await page.route(`**/media/v1/interviews/${id}/audio`, async route => {
    const r = route.request()
    received.push({ operation: r.headers()['x-operation-id'], question: r.headers()['x-interview-question'], bytes: r.postDataBuffer() })
    if (received.length === 1) {
      f.state.turns.push({ id: crypto.randomUUID(), questionId: qid, speaker: 'Candidate', text: 'A cancellation token stops work cooperatively.', createdAt: f.state.createdAt })
      f.state.version++
      return route.abort('connectionreset')
    }
    return route.fulfill({ json: f.state })
  })
  await page.goto(`/interviews/${id}`)
  await page.getByRole('button', { name: 'Answer by microphone', exact: true }).click()
  await expect(page.getByRole('timer')).toHaveText('0:01 / 0:15')
  await page.evaluate(() => (window as unknown as { endTone: () => void }).endTone())
  await expect(page.getByRole('timer')).toHaveText('0:03 / 0:15')
  await page.getByRole('textbox').first().fill('Typed fallback')
  await expect(page.getByRole('button', { name: 'Send answer', exact: true })).toBeDisabled()
  await page.getByRole('button', { name: 'Finish recording', exact: true }).click()
  await expect(page.locator('.interview-speech audio')).toBeVisible()
  expect(await page.evaluate(() => (window as unknown as { interviewTracks: MediaStreamTrack[] }).interviewTracks.every(t => t.readyState === 'ended'))).toBe(true)
  expect(received).toHaveLength(0)
  await expect(page.locator('.interview-speech')).toBeVisible()
  await page.locator('.interview-speech').screenshot({ path: info.outputPath('manual-preview.png'), animations: 'disabled' })
  await page.getByRole('button', { name: 'Send recording', exact: true }).click()
  await expect(page.getByText(/Save not confirmed/)).toBeVisible()
  await page.getByRole('button', { name: 'Retry sending', exact: true }).click()
  await expect(page.getByText('Turn saved in transcript.')).toBeVisible()
  expect(received).toHaveLength(2)
  expect(received[0].operation).toMatch(/^[\da-f-]{36}$/i)
  expect(received[0].question).toBe(qid)
  const bytes = received[0].bytes!
  expect(bytes.toString('ascii', 0, 4)).toBe('RIFF')
  expect(bytes.readUInt32LE(40)).toBe(bytes.length - 44)
  expect(bytes.length).toBeGreaterThanOrEqual(96044)
  expect(bytes.length).toBeLessThanOrEqual(480044)
  expect(bytes.subarray(-12000).every(b => b === 0)).toBe(true)
  expect(received[1]).toEqual(received[0])
  await expect(page.getByRole('button', { name: 'Send answer', exact: true })).toBeEnabled()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
})

test('disclosed human transcription requires consent and drops a preview when the question changes', async ({ page }, info) => {
  const f = await fixtures(page, 'Human', true)
  await syntheticTurn(page)
  let uploads = 0
  await page.route('**/media/v1/**', route => { uploads++; return route.abort() })
  await page.goto(`/interviews/${id}`)
  await selectInterfaceLanguage(page, 'ru')
  const record = page.getByRole('button', { name: 'Записать речь интервьюера', exact: true })
  await expect(record).toBeDisabled()
  await page.getByRole('checkbox', { name: /Все участники согласны/ }).check()
  await record.click()
  await expect(page.getByRole('timer')).toHaveText('0:01 / 0:15')
  await page.getByRole('button', { name: 'Завершить запись' }).click()
  await expect(page.getByRole('button', { name: 'Отправить запись' })).toBeVisible()
  await page.locator('.interview-speech').screenshot({ path: info.outputPath('human-ru.png'), animations: 'disabled' })
  const next = { ...question, id: crypto.randomUUID(), prompt: 'How is the operation cancelled?' }
  f.state.questions.push(next)
  f.state.activeQuestionId = next.id
  f.state.version++
  await expect(page.getByRole('heading', { name: next.prompt })).toBeVisible()
  await expect(page.locator('.interview-speech audio')).toHaveCount(0)
  await expect(record).toBeDisabled()
  expect(uploads).toBe(0)
})

test('rejected audio cannot be replayed blindly and a typed answer remains available', async ({ page }) => {
  await fixtures(page, 'Voice')
  await syntheticTurn(page)
  await page.route('**/media/v1/**', route => route.fulfill({ status: 409 }))
  await page.goto(`/interviews/${id}`)
  await page.getByRole('button', { name: 'Answer by microphone' }).click()
  await expect(page.getByRole('timer')).toHaveText('0:01 / 0:15')
  await page.getByRole('button', { name: 'Finish recording' }).click()
  await page.getByRole('button', { name: 'Send recording' }).click()
  await expect(page.getByText(/The interview changed/)).toBeVisible()
  await expect(page.getByRole('button', { name: 'Retry sending' })).toHaveCount(0)
  await page.getByRole('textbox').first().fill('Typed fallback')
  await expect(page.getByRole('button', { name: 'Send answer', exact: true })).toBeEnabled()
})

test('cancel before permission resolves stops the late stream without uploading', async ({ page }) => {
  await fixtures(page, 'Voice')
  let uploads = 0
  await page.route('**/media/v1/**', route => { uploads++; return route.abort() })
  await page.addInitScript(() => {
    navigator.mediaDevices.getUserMedia = () => new Promise(resolve => {
      Object.assign(window, { grantLater: () => {
        const stream = new AudioContext().createMediaStreamDestination().stream
        Object.assign(window, { lateTrack: stream.getAudioTracks()[0] })
        resolve(stream)
      } })
    })
  })
  await page.goto(`/interviews/${id}`)
  await page.getByRole('button', { name: 'Answer by microphone' }).click()
  await page.getByRole('button', { name: 'Cancel recording' }).click()
  await page.evaluate(() => (window as unknown as { grantLater: () => void }).grantLater())
  await expect.poll(() => page.evaluate(() => (window as unknown as { lateTrack: MediaStreamTrack }).lateTrack.readyState)).toBe('ended')
  await expect(page.getByRole('button', { name: 'Answer by microphone' })).toBeEnabled()
  expect(uploads).toBe(0)
})

test('AI call sends on pause, stops on unavailable transcription and allows a safe retry', async ({ page }) => {
  const f = await fixtures(page, 'Voice')
  await syntheticTurn(page)
  const ids: string[] = []
  await page.route('**/media/v1/**', route => {
    ids.push(route.request().headers()['x-operation-id'])
    return ids.length === 1 ? route.fulfill({ status: 503 }) : route.fulfill({ json: f.state })
  })
  await page.route(`**/api/v1/interviews/${id}/speak`, route => route.fulfill({ contentType: 'audio/wav', body: silentPrompt() }))
  await page.goto(`/interviews/${id}`)
  await page.getByRole('button', { name: 'Start AI call', exact: true }).click()
  await expect(page.getByRole('timer')).toHaveText('0:01 / 0:15')
  expect(ids).toHaveLength(0)
  await page.evaluate(() => (window as unknown as { endTone: () => void }).endTone())
  await expect(page.getByText(/Save not confirmed/)).toBeVisible()
  expect(ids).toHaveLength(1)
  await expect(page.getByRole('button', { name: 'Stop AI call' })).toHaveCount(0)
  await page.getByRole('button', { name: 'Retry sending' }).click()
  await expect(page.getByText('Turn saved in transcript.')).toBeVisible()
  expect(ids).toEqual([ids[0], ids[0]])
  await expect(page.getByRole('button', { name: 'Start AI call' })).toBeEnabled()
})

test('the speech limit stops an uninterrupted AI answer for review, never auto-sending the cutoff', async ({ page }, info) => {
  test.skip(info.project.name !== 'desktop', 'Test the real-time recording limit once.')
  test.setTimeout(30000)
  await fixtures(page, 'Voice')
  await syntheticTurn(page)
  let uploads = 0
  await page.route('**/media/v1/**', route => { uploads++; return route.abort() })
  await page.route(`**/api/v1/interviews/${id}/speak`, route => route.fulfill({ contentType: 'audio/wav', body: silentPrompt() }))
  await page.goto(`/interviews/${id}`)
  await page.getByRole('button', { name: 'Start AI call', exact: true }).click()
  await expect(page.getByRole('timer')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Send recording' })).toBeVisible({ timeout: 20000 })
  expect(await page.evaluate(() => (window as unknown as { interviewTracks: MediaStreamTrack[] }).interviewTracks.every(t => t.readyState === 'ended'))).toBe(true)
  await page.getByRole('button', { name: 'Discard local clip' }).click()
  await expect(page.getByRole('button', { name: 'Answer by microphone' })).toBeEnabled()
  expect(uploads).toBe(0)
})
