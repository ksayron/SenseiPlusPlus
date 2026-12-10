import { test, expect } from '@playwright/test'

const literal = '<em>Keep this text literal</em>'
const personal = { id: 'security-owner', email: 'security@example.test', displayName: 'Synthetic security test', accountType: 'Personal' }

test('reading blocks escape markup and render only permitted external references', async ({ page }) => {
  const material = { id: 'security-material', title: 'Reading render fixture', summary: 'Synthetic', locale: 'en', concepts: [],
    reading: { lastOpenedAt: null, isRead: false, isBookmarked: false, blockIndex: 0, version: 0 } }
  await page.addInitScript(() => localStorage.setItem('sensei:locale:v1', 'en'))
  await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
  await page.route('**/api/v1/**', route => {
    const path = new URL(route.request().url()).pathname
    if (path === '/api/v1/auth/me') return route.fulfill({ json: personal })
    if (path === '/api/v1/auth/csrf') return route.fulfill({ json: { token: 'csrf' } })
    if (path === '/api/v1/profile') return route.fulfill({ json: { account: personal, focus: { specialization: '', stack: '' }, statistics: { assessedTopics: 0, totalTopics: 0, codeChecks: 0 }, topics: [], recentChanges: [] } })
    if (path === '/api/v1/learning/reading-materials/security-material') return route.fulfill({ json: {
      material, blocks: [
        { kind: 'paragraph', text: literal }, { kind: 'code', text: literal, language: 'html' },
        { kind: 'link', text: 'Unsupported reference', url: 'ftp://example.test/reference' },
        { kind: 'link', text: 'Credential link', url: 'https://fixture:placeholder@example.test' },
        { kind: 'image', text: '', alt: 'Unsupported image', url: 'data:,illustration' },
        { kind: 'link', text: 'Safe reference', url: 'https://example.test/reference' },
      ],
    } })
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
  await page.goto('/learn/materials/security-material', { waitUntil: 'domcontentloaded' })
  const blocks = page.locator('.material-reading-content')
  await expect(page.getByRole('heading', { name: material.title, exact: true })).toBeVisible()
  await expect(blocks.locator('.material-blocks p').filter({ hasText: literal })).toBeVisible()
  await expect(blocks.locator('.material-blocks code').filter({ hasText: literal })).toBeVisible()
  await expect(blocks.locator('.material-blocks em, .material-blocks img')).toHaveCount(0)
  await expect(blocks.locator('.material-blocks a')).toHaveCount(1)
  await expect(blocks.getByRole('link', { name: 'Safe reference' })).toHaveAttribute('rel', 'noreferrer')
})

test('model feedback and quotes in a Work report remain plain text', async ({ page }) => {
  const project = { id: 'project', name: 'Review fixture', summary: 'Synthetic', role: 'Lead', versionToken: 'djE6MQ' }
  const card = { id: 'report', title: 'Review result', summary: 'Synthetic result' }
  await page.addInitScript(() => localStorage.setItem('sensei:locale:v1', 'en'))
  await page.route('**/health', route => route.fulfill({ json: { status: 'healthy' } }))
  await page.route('**/api/v1/**', route => {
    const path = new URL(route.request().url()).pathname
    if (path === '/api/v1/auth/me') return route.fulfill({ json: { ...personal, accountType: 'Work', organizationId: 'company' } })
    if (path === '/api/v1/interviews/access') return route.fulfill({ json: { canConduct: false } })
    if (path === '/api/v1/organizations/current') return route.fulfill({ json: { id: 'company', name: 'Fixture company', isManager: false } })
    if (path === '/api/v1/organizations/company/projects') return route.fulfill({ json: { items: [project], nextCursor: null } })
    if (path === '/api/v1/organizations/company/projects/project') return route.fulfill({ json: project })
    if (path.endsWith('/reports/report')) return route.fulfill({ json: {
      ...card, mode: 'Reviewed', submittedAt: '2026-12-08T10:00:00Z', authorName: 'Fixture developer', detailsExpired: false, authorActive: true, review: {
        revision: 1, rulesRevision: 1, limitations: [`Limitation: ${literal}`],
        findings: [{ id: 'finding', path: 'example.cs', sourceLine: 1, severity: 'Low', confidence: 'Medium',
          message: 'Review finding', reason: 'Synthetic rationale', suggestedAction: 'Consider a clearer name',
          resolution: 'Disputed', explanation: `Model explanation: ${literal}`, limitations: [] }],
      }, questions: [{ id: 'question', prompt: 'What changed?', answer: `Quoted reply: ${literal}`,
        score: .5, feedback: `Feedback: ${literal}`, criterion: 'Describe the change' }],
    } })
    if (path.endsWith('/reports')) return route.fulfill({ json: { items: [card], nextCursor: null } })
    return route.fulfill({ json: { items: [], nextCursor: null } })
  })
  await page.goto('/work?project=project&report=report', { waitUntil: 'domcontentloaded' })
  const report = page.getByRole('article', { name: card.title })
  await expect(report).toContainText(`Model explanation: ${literal}`)
  await expect(report).toContainText(`Limitation: ${literal}`)
  await expect(report).toContainText(`Quoted reply: ${literal}`)
  await expect(report).toContainText(`Feedback: ${literal}`)
  await expect(report.locator('em')).toHaveCount(0)
})
