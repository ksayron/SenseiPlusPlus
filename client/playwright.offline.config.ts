import { defineConfig, devices } from '@playwright/test'
export default defineConfig({
  testDir: './e2e-offline', outputDir: './test-results/offline', fullyParallel: false, workers: 1,
  timeout: 90_000, expect: { timeout: 12_000 },
  use: { baseURL: 'http://127.0.0.1:4173', trace: 'retain-on-failure', screenshot: 'only-on-failure', channel: process.env.PLAYWRIGHT_CHANNEL },
  projects: [{ name: 'desktop', use: { ...devices['Desktop Chrome'] } }, { name: 'narrow', use: { ...devices['Pixel 7'], defaultBrowserType: 'chromium' } }],
  webServer: [
    { command: 'dotnet run --project ../backend/src/Sensei.Host --no-launch-profile --configuration Release --no-build', url: 'http://localhost:5063/health', reuseExistingServer: false, timeout: 120_000,
      env: { ASPNETCORE_URLS: 'http://localhost:5063', ASPNETCORE_ENVIRONMENT: 'Development', ConnectionStrings__Sensei: process.env.SENSEI_OFFLINE_TEST_POSTGRES ?? 'Host=localhost;Port=15432;Database=sensei;Username=sensei;Password=offline_test_only' } },
    { command: 'npm run preview -- --host 127.0.0.1 --port 4173 --strictPort', url: 'http://127.0.0.1:4173', reuseExistingServer: false, env: { SENSEI_API_PROXY_TARGET: 'http://localhost:5063' } },
  ],
})
