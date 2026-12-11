import { expect, test, type Page } from '@playwright/test'

const company = 'demo-company'
const workAccount = {
  id: 'work-owner', organizationId: company, accountType: 'Work', email: 'manager@example.test',
  displayName: 'Work manager', uiLocale: 'en', answerLanguage: 'en', timeZone: 'UTC',
}
const gitlab = '/api/v1/organizations/' + company + '/gitlab'

type Employee = { id: string; displayName: string; email: string }
async function setup(page: Page, directory?: () => { employee: Employee; removed: boolean }) {
  let disconnected = false
  const requests: { path: string; method: string; body: unknown }[] = []
  await page.addInitScript(() => localStorage.setItem('sensei:locale:v1', 'en'))
  await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
  await page.route('**/api/v1/**', async route => {
    const req = route.request(), path = new URL(req.url()).pathname.replace(/\/+$/, '')
    const method = req.method()
    const body = req.postData() ? req.postDataJSON() : null
    requests.push({ path, method, body })
    const json = (payload: unknown, status = 200) => route.fulfill({ json: payload, status })
    if (path === '/api/v1/auth/me') return json(workAccount)
    if (path === '/api/v1/auth/csrf') return json({ token: 'fixture-csrf' })
    if (path === '/api/v1/organizations/current') return json({ id: company, name: 'Smart Labs', isManager: !!directory })
    if (path.endsWith('/auth/connections') || path.endsWith('/gitlab/instances')) return json([])
    if (path === gitlab + '/connection' && method === 'GET') return json({ configured: true, state: disconnected ? 'Disconnected' : 'Connected', username: 'fixture-user' })
    if (path === '/api/v1/auth/methods') return json({ hasPassword: true, profiles: [] })
    if (path.endsWith('/auth/company/recovery')) return json({ required: false })
    if (directory) {
      const { employee, removed } = directory()
      if (/\/organizations\/[^/]+\/employees$/.test(path)) return json({ items: removed ? [] : [employee], nextCursor: null })
      if (path.endsWith('/offboarded-employees')) return json({ ownerIds: removed ? [employee.id] : [], employees: removed ? [employee] : [] })
      if (path.endsWith('/invitations')) return json([])
    }
    return json({ items: [], nextCursor: null })
  })
  return { requests, disconnect: () => { disconnected = true } }
}

async function fits(page: Page) {
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
}

const stepUp = '/api/v1/auth/step-up'
const firstBackup = '8KGR-Y1ST-PN9Q'
const nextBackup = 'A7PT-W2K8-MV94'

for (const method of ['totp', 'recovery'] as const) {
  test('enrolled GitLab disconnect can cancel and retry with '+method+' without password downgrade', async ({ page }) => {
    const f = await setup(page)
    let fresh = false
    let validVerifications = 0
    let disconnects = 0
    let passwordFallbacks = 0
    const verifyBodies: unknown[] = []
    const pin = method === 'totp' ? '451982' : firstBackup
    await page.route(/\/api\/v1\/auth\/step-up(?:\/[^?]*)?(?:\?.*)?$/, async route => {
      const path = new URL(route.request().url()).pathname
      if (path === stepUp) return route.fulfill({ json: { enabled: true, fresh } })
      if (path === stepUp + '/verify') {
        const body = route.request().postDataJSON()
        verifyBodies.push(body)
        if (body.code !== pin) return route.fulfill({ status: 400, json: { code: 'invalid_step_up_code' } })
        expect(body.method).toBe(method)
        fresh = true
        validVerifications++
        return route.fulfill({ status: 204 })
      }
      return route.fulfill({ status: 400, json: {} })
    })
    await page.route('**/api/v1/auth/reauthenticate', route => {
      passwordFallbacks++
      return route.fulfill({ status: 403, json: {} })
    })
    await page.route('**/gitlab/connection', async route => {
      if (route.request().method() !== 'DELETE') return route.fallback()
      if (!fresh) return route.fulfill({ status: 403, json: { code: 'work_step_up_required' } })
      disconnects++
      f.disconnect()
      return route.fulfill({ json: { providerRevocationConfirmed: true } })
    })
    await page.goto('/work?section=integrations&integration=gitlab')
    const act = async () => {
      const confirm = page.getByRole('button', { name: 'Confirm disconnect', exact: true })
      if (!await confirm.isVisible()) await page.getByRole('button', { name: 'Disconnect GitLab', exact: true }).click()
      await confirm.click()
      await expect(page.getByLabel('Authenticator code', { exact: true })).toBeVisible()
    }
    const confirm = () => page.getByRole('button', { name: 'Confirm and continue', exact: true })
    await act()
    const factorPanel = page.getByRole('dialog', { name: 'Confirm your account' })
    await expect(factorPanel.getByText('Account password', { exact: true })).toHaveCount(0)
    await expect(factorPanel.getByRole('button', { name: 'Confirm with password', exact: true })).toHaveCount(0)
    await fits(page)
    await factorPanel.getByRole('button', { name: 'Cancel', exact: true }).click()
    await expect(factorPanel).toHaveCount(0)
    expect(disconnects).toBe(0)
    expect(verifyBodies).toHaveLength(0)

    await act()
    if (method === 'recovery') {
      await factorPanel.getByRole('button', { name: 'Use a recovery code', exact: true }).click()
      await factorPanel.getByLabel('Recovery code', { exact: true }).fill(pin)
    } else {
      await factorPanel.getByLabel('Authenticator code', { exact: true }).fill('111111')
      await confirm().click()
      await expect.poll(() => verifyBodies.length).toBe(1)
      await expect(confirm()).toBeEnabled()
      expect(disconnects).toBe(0)
      await factorPanel.getByLabel('Authenticator code', { exact: true }).fill(pin)
    }
    await confirm().click()
    await expect(page.getByRole('button', { name: 'Connect GitLab', exact: true })).toBeVisible()
    expect(verifyBodies.at(-1)).toEqual({ method, code: pin })
    expect(validVerifications).toBe(1)
    expect(disconnects).toBe(1)
    expect(passwordFallbacks).toBe(0)
    expect(f.requests.some(request => request.path === '/api/v1/auth/methods')).toBe(false)
    await fits(page)
  })
}

test('Work authenticator enrollment, backup code rotation and removal keep backing values out of reloads', async ({ page }, info) => {
  const f = await setup(page)
  const secret = 'JBSWY3DPEHPK3PXP'
  const setupToken = 'fixture-attempt-token'
  const password = 'Fixture-Work-password-1'
  const pin = '451982'
  const mutations: { path: string; body: unknown }[] = []
  let enabled = false
  let currentBackup = firstBackup
  await page.route(/\/api\/v1\/auth\/step-up(?:\/[^?]*)?(?:\?.*)?$/, async route => {
    const req = route.request(), path = new URL(req.url()).pathname
    if (path === stepUp && req.method() === 'GET') return route.fulfill({ json: { enabled, fresh: false } })
    expect(req.method()).toBe('POST')
    expect(req.headers()['x-csrf-token']).toBe('fixture-csrf')
    const body = req.postDataJSON()
    mutations.push({ path, body })
    if (path === stepUp + '/enroll') {
      expect(body).toEqual({ password })
      return route.fulfill({ json: { setupToken, secret, otpauthUri: 'otpauth://totp/Sensei%3Amanager?secret=' + secret + '&issuer=Sensei' } })
    }
    if (path === stepUp + '/enroll/confirm') {
      expect(body).toEqual({ setupToken, code: pin })
      enabled = true
      return route.fulfill({ json: { recoveryCodes: [firstBackup] } })
    }
    if (path === stepUp + '/recovery-codes') {
      expect(body).toEqual({ code: pin, method: 'totp' })
      currentBackup = nextBackup
      return route.fulfill({ json: { recoveryCodes: [nextBackup] } })
    }
    if (path === stepUp + '/disable') {
      expect(body.method).toBe('recovery')
      if (body.code !== currentBackup) return route.fulfill({ status: 400, json: { code: 'invalid_step_up_code' } })
      enabled = false
      return route.fulfill({ status: 204 })
    }
    return route.fulfill({ status: 404, json: {} })
  })
  await page.goto('/settings')
  await expect(page.getByRole('heading', { name: 'Authenticator app', exact: true })).toBeVisible()
  const button = (name: string) => page.getByRole('button', { name, exact: true })
  await button('Set up authenticator').click()
  await page.getByLabel('Work password', { exact: true }).fill(password)
  await button('Continue setup').click()
  await expect(page.getByLabel('Setup key', { exact: true })).toHaveValue(secret)
  const qr = page.locator('.work-authenticator-qr svg')
  await expect(qr.locator('path')).toBeVisible()
  if (process.env.SENSEI_QR_FIXTURE_EXPORT) await qr.screenshot({ path: info.outputPath('synthetic-qr.png'), animations: 'disabled', scale: 'css' })
  await fits(page)
  await page.getByLabel('Authenticator code', { exact: true }).fill(pin)
  await button('Verify and enable').click()
  await expect(page.getByText(firstBackup, { exact: true })).toBeVisible()
  await expect(page.getByLabel('Setup key', { exact: true })).toHaveCount(0)
  await expect(button('Done')).toBeDisabled()
  await page.getByRole('checkbox', { name: 'I saved these codes', exact: true }).check()
  await button('Done').click()
  await expect(page.getByText(firstBackup, { exact: true })).toHaveCount(0)
  await page.reload()
  await expect(button('Replace backup codes')).toBeVisible()
  await expect(page.getByText(firstBackup, { exact: true })).toHaveCount(0)

  await button('Replace backup codes').click()
  await page.getByLabel('Authenticator code', { exact: true }).fill(pin)
  await button('Confirm replacement').click()
  await expect(page.getByText(nextBackup, { exact: true })).toBeVisible()
  await expect(page.getByText(firstBackup, { exact: true })).toHaveCount(0)
  await expect(button('Done')).toBeDisabled()
  await page.getByRole('checkbox', { name: 'I saved these codes', exact: true }).check()
  await button('Done').click()
  await expect(page.getByText(nextBackup, { exact: true })).toHaveCount(0)
  await fits(page)
  await page.reload()
  await expect(button('Remove authenticator')).toBeVisible()
  await expect(page.getByText(nextBackup, { exact: true })).toHaveCount(0)

  await button('Remove authenticator').click()
  await page.getByRole('combobox', { name: 'Verification method', exact: true }).selectOption('recovery')
  await page.getByLabel('Backup code', { exact: true }).fill(firstBackup)
  await button('Confirm removal').click()
  await expect.poll(() => mutations.filter(m => m.path === stepUp + '/disable').length).toBe(1)
  await expect(button('Confirm removal')).toBeEnabled()
  await page.getByLabel('Backup code', { exact: true }).fill(nextBackup)
  await button('Confirm removal').click()
  await expect(button('Set up authenticator')).toBeVisible()
  expect(mutations.map(m => m.path)).toEqual(['enroll', 'enroll/confirm', 'recovery-codes', 'disable', 'disable'].map(s => stepUp + '/' + s))
  expect(f.requests.some(request => request.path === '/api/v1/auth/reauthenticate')).toBe(false)
  await fits(page)
})

test('People offboarding requires explicit confirmation, and a denied request is not replayed', async ({ page }) => {
  const pin = '451982'
  let fresh = false
  let posts = 0
  let verifications = 0
  let removed = false
  const employee = { id: 'worker-1', displayName: 'Fixture developer', email: 'developer@example.test' }
  const f = await setup(page, () => ({ employee, removed }))
  await page.route(/\/api\/v1\/auth\/step-up(?:\/verify)?$/, route => {
    if (route.request().method() === 'GET') return route.fulfill({ json: { enabled: true, fresh } })
    expect(route.request().postDataJSON()).toEqual({ method: 'totp', code: pin })
    verifications++
    fresh = true
    return route.fulfill({ status: 204 })
  })
  await page.route('**/employees/' + employee.id + '/offboard', route => {
    expect(route.request().method()).toBe('POST')
    expect(fresh).toBe(true)
    posts++
    fresh = false
    if (posts === 1) return route.fulfill({ status: 403, json: { code: 'access_denied' } })
    removed = true
    return route.fulfill({ status: 204 })
  })

  await page.goto('/work?section=people')
  await page.getByRole('link',{name:'Manage people'}).click()
  await expect(page.getByText(employee.displayName,{exact:true}), 'Fixture People response should render').toBeVisible({timeout:4000})
  await expect.poll(() => f.requests.filter(r => r.path.includes('employees')).map(r => r.path)).toContain('/api/v1/organizations/' + company + '/employees')
  await expect(page.getByText(employee.displayName, { exact: true })).toBeVisible()
  const employeeAction = page.getByRole('button', { name: 'Permanently offboard employee: ' + employee.displayName, exact: true })
  const offboardDialog = page.getByRole('dialog', { name: 'Permanently offboard this Work account?' })
  const factorDialog = page.getByRole('dialog', { name: 'Confirm your account' })
  const prompt = async () => {
    await employeeAction.click()
    await offboardDialog.getByRole('button', { name: 'Permanently offboard employee', exact: true }).click()
    await expect(factorDialog).toBeVisible()
  }
  await prompt()
  await factorDialog.getByRole('button', { name: 'Cancel', exact: true }).click()
  await expect(employeeAction).toBeVisible()
  expect(verifications).toBe(0)
  expect(posts).toBe(0)

  const confirmCode = async () => {
    await factorDialog.getByLabel('Authenticator code', { exact: true }).fill(pin)
    await factorDialog.getByRole('button', { name: 'Confirm and continue', exact: true }).click()
  }
  await prompt()
  await confirmCode()
  await expect(page.locator('[data-tone=error]')).toContainText('Could not save this change.')
  expect(posts).toBe(1)
  await expect(employeeAction).toBeVisible()

  await prompt()
  await confirmCode()
  await expect(page.getByText('Offboarded', { exact: true })).toBeVisible()
  await expect(employeeAction).toHaveCount(0)
  expect(posts).toBe(2)
  expect(verifications).toBe(2)
  expect(f.requests.some(request => ['/api/v1/auth/methods', '/api/v1/auth/reauthenticate'].includes(request.path))).toBe(false)
  await fits(page)
})

test('unenrolled Work account can confirm with its password without changing login', async ({page})=>{
  const f=await setup(page)
  let fresh=false, mutations=0
  await page.route(url=>url.pathname===stepUp,r=>r.fulfill({json:{enabled:false,fresh:false}}))
  await page.route('**/auth/reauthentication',r=>r.fulfill(fresh?{status:204}:{status:403,json:{code:'recent_authentication_required'}}))
  await page.route('**/auth/reauthenticate',r=>{
    expect(r.request().method()).toBe('POST')
    expect(r.request().postDataJSON().password).toBe('synthetic-example-only')
    fresh=true;return r.fulfill({status:204})
  })
  await page.route('**/gitlab/connection',r=>{
    if(r.request().method()!=='DELETE')return r.fallback()
    expect(fresh).toBe(true);mutations++;f.disconnect()
    return r.fulfill({json:{providerRevocationConfirmed:true}})
  })
  await page.goto('/work?section=integrations&integration=gitlab')
  await page.getByRole('button',{name:'Disconnect GitLab',exact:true}).click()
  await page.getByRole('button',{name:'Confirm disconnect',exact:true}).click()
  await page.getByLabel('Account password',{exact:true}).fill('synthetic-example-only')
  await expect(page.getByLabel('Authenticator code',{exact:true})).toHaveCount(0)
  await page.getByRole('button',{name:'Confirm with password',exact:true}).click()
  await expect(page.getByRole('button',{name:'Connect GitLab',exact:true})).toBeVisible()
  expect(mutations).toBe(1)
  expect(f.requests.some(r=>r.path===stepUp+'/verify')).toBe(false)
})
