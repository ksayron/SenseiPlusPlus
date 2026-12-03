import { defineConfig } from '@playwright/test'

export default defineConfig({
  testDir: './e2e', outputDir: './test-results', fullyParallel: true, timeout: 30_000,
  use: { baseURL: 'http://127.0.0.1:5175', channel: process.env.PLAYWRIGHT_CHANNEL ?? (process.env.CI ? 'chromium' : 'msedge'), trace: 'retain-on-failure' },
  projects: [
    { name: 'desktop', use: { viewport: { width: 1440, height: 1050 } } },
    { name: 'tablet', use: { viewport: { width: 768, height: 1024 } } },
    { name: 'mobile', use: { viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true } },
  ],
  webServer: { command: 'npm run dev -- --strictPort', url: 'http://127.0.0.1:5175', reuseExistingServer: !process.env.CI },
})
