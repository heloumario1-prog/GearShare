// Browser end-to-end tests against the running Docker stack.
// Start it first: docker compose up -d   (see docs/DOCKER_SETUP.md)
// Run: cd e2e; npm install; npx playwright install chromium; npm test
// Admin specs need GEARSHARE_E2E_ADMIN_EMAIL / GEARSHARE_E2E_ADMIN_PASSWORD
// in the shell environment; they are never printed or written to disk.
const { defineConfig } = require('@playwright/test');

module.exports = defineConfig({
  testDir: './tests',
  timeout: 60_000,
  expect: { timeout: 15_000 },
  fullyParallel: false,
  workers: 1,
  reporter: [['list']],
  use: {
    headless: true,
    trace: 'off',
    screenshot: 'only-on-failure',
  },
});
