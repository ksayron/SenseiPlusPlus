import { defineConfig } from '@playwright/test'
export default defineConfig({
  testDir: './e2e', workers: 1, use: { channel: process.env.PLAYWRIGHT_CHANNEL ?? (process.env.CI ? 'chromium' : 'msedge'), baseURL: 'http://127.0.0.1:5188', locale: 'en-US' },
  webServer: { command: 'npm run dev -- --port 5188 --strictPort', url: 'http://127.0.0.1:5188', reuseExistingServer: false },
})
