import { defineConfig, devices } from '@playwright/test';

/**
 * End-to-end tests against a running stack (by default `docker compose up`):
 *   UI  E2E_BASE_URL  (default http://localhost:5173)
 *   API E2E_API_URL   (default http://localhost:8080), used only to read results back.
 */
export default defineConfig({
  testDir: './e2e',
  timeout: 30_000,
  fullyParallel: false,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:5173',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [
    {
      name: 'chromium',
      use: {
        ...devices['Desktop Chrome'],
        // Lets the suite run with an installed Chrome instead of Playwright's download.
        launchOptions: process.env.PW_CHROME_PATH ? { executablePath: process.env.PW_CHROME_PATH } : {},
      },
    },
  ],
});
