import { defineConfig } from '@playwright/test'

export default defineConfig({
  testDir: './e2e-connected',
  outputDir: './test-results/practice-connected',
  workers: 1,
  timeout: 180_000,
  use: { baseURL: 'http://127.0.0.1:5173', channel: process.env.PLAYWRIGHT_CHANNEL ?? 'msedge', trace: 'retain-on-failure', screenshot: 'only-on-failure' },
  webServer: [
    {
      command: 'dotnet run --project ../backend/src/Sensei.Host --no-launch-profile --no-build',
      url: 'http://localhost:5062/health', reuseExistingServer: false, timeout: 90_000,
      env: {
        ASPNETCORE_URLS: 'http://localhost:5062', ASPNETCORE_ENVIRONMENT: 'Development',
        ConnectionStrings__Sensei: process.env.SENSEI_PRACTICE_TEST_CONNECTION ?? '',
        Database__SeedDevelopmentOwner: 'false', PracticeRunner__Enabled: 'true',
        Authentication__External__PublicOrigin: 'http://127.0.0.1:5173/',
        Authentication__External__AllowInsecureLoopback: 'true',
        AgentOAuth__Issuer: 'http://127.0.0.1:5173/', AgentOAuth__WebOrigin: 'http://127.0.0.1:5173/', AgentOAuth__AllowInsecureLoopback: 'true',
      },
    },
    { command: 'npm run dev -- --host 127.0.0.1 --strictPort', url: 'http://127.0.0.1:5173', reuseExistingServer: false },
  ],
})
