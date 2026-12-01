const { test, expect } = require('@playwright/test');
const { CLIENT, ADMIN, auditEmail, registerCustomer, loginCustomer } = require('./helpers');

test.describe('Infrastructure', () => {
  for (const [name, base] of [['client', CLIENT], ['admin', ADMIN]]) {
    test(`E2E-INF-${name}: /health is anonymous and healthy`, async ({ request }) => {
      const response = await request.get(`${base}/health`);
      expect(response.status()).toBe(200);
      expect(await response.text()).toBe('Healthy');
    });
  }

  test('E2E-INF-assets: SignalR and Chart.js are served locally', async ({ request }) => {
    for (const url of [`${CLIENT}/lib/signalr/signalr.min.js`, `${ADMIN}/lib/signalr/signalr.min.js`, `${ADMIN}/lib/chartjs/chart.umd.js`]) {
      const response = await request.get(url);
      expect(response.status(), url).toBe(200);
    }
  });
});

test.describe('Client authentication and Customer role', () => {
  test('E2E-AUTH-01: anonymous users are sent to login for customer pages', async ({ page }) => {
    for (const path of ['/RentalBasket', '/Notifications', '/AiRecommendations']) {
      await page.goto(`${CLIENT}${path}`);
      await expect(page, path).toHaveURL(/Identity\/Account\/Login/i);
    }
  });

  test('E2E-AUTH-02: a new customer registers, confirms, signs in and reaches customer pages over a live SignalR WebSocket', async ({ page }) => {
    const email = auditEmail('customer');
    const sockets = [];
    page.on('websocket', ws => sockets.push(ws.url()));

    await registerCustomer(page, email);
    await loginCustomer(page, email);

    for (const path of ['/RentalBasket', '/Notifications', '/RentalBasket/History']) {
      const response = await page.goto(`${CLIENT}${path}`);
      expect(response.status(), path).toBe(200);
      await expect(page, path).not.toHaveURL(/AccessDenied|Login/i);
    }

    await expect.poll(() => sockets.some(u => u.includes('/hubs/rentals')), { timeout: 15_000 }).toBe(true);
  });

  test('E2E-AUTH-03: Client and Admin cookies are isolated', async ({ page, context }) => {
    const email = auditEmail('isolation');
    await registerCustomer(page, email);
    await loginCustomer(page, email);

    await page.goto(`${ADMIN}/`);
    await expect(page).toHaveURL(/Identity\/Account\/Login/i);
    const names = (await context.cookies()).map(c => c.name);
    expect(names).toContain('GearShare.Client.Auth');
    expect(names).not.toContain('GearShare.Admin.Auth');
  });
});
