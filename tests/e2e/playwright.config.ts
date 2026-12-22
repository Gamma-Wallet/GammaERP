import { defineConfig, devices } from '@playwright/test';
import { browserChannel } from './specs/support';

/**
 * Gamma ERP in the browser, against the Docker stack (stack.mjs) on a fresh database: the screens and the API on one address. The specs
 * share the company the global setup makes (create-company), so they run one at a time, in file order; each test makes its own rows (named
 * with the run's stamp), so a failure doesn't stop the tests after it. E2E_BROWSER=msedge or chrome uses an installed browser instead of
 * Playwright's Chromium (handy on Windows, where its download can stall).
 */
export default defineConfig({
  testDir: './specs',
  globalSetup: './global-setup.ts',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  timeout: 60_000,
  expect: { timeout: 10_000 },
  reporter: [['list'], ['html', { open: 'never', outputFolder: 'report' }]],
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://127.0.0.1:8091',
    viewport: { width: 1440, height: 1000 },
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    acceptDownloads: true,
    actionTimeout: 10_000,
    navigationTimeout: 20_000,
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'], channel: browserChannel(), viewport: { width: 1440, height: 1000 } } }],
});
