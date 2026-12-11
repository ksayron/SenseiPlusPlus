import { expect, type Page } from '@playwright/test'
import { randomUUID } from 'node:crypto'

export async function learner(page: Page) {
  await page.addInitScript(() => localStorage.setItem('sensei:locale:v1', 'en'))
  const csrf = async () => (await (await page.request.get('/api/v1/auth/csrf')).json()).token as string
  const response = await page.request.post('/api/v1/auth/register', {
    headers: { 'X-CSRF-Token': await csrf() },
    data: { email: `learner-${randomUUID()}@example.test`, password: 'Browser-Test-Password1!', displayName: 'Browser learner', uiLocale: 'en', answerLanguage: 'en', timeZone: 'UTC' },
  })
  await expect(response).toBeOK()
  const account = await response.json()
  return { 'X-CSRF-Token': await csrf(), 'X-Expected-Owner': account.id as string }
}
