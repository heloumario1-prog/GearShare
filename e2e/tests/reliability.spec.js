// Controlled outage and recovery: messages wait in durable queues or in the
// SQL Outbox while one side is down, and are delivered after recovery.
// Every test restores the stopped container in `finally`.
const { test, expect } = require('@playwright/test');
const { execSync } = require('child_process');
const path = require('path');
const {
  CLIENT, ADMIN, auditEmail, registerCustomer, loginCustomer, adminCredentials, loginAdmin,
  createSyncedEquipment, submitInquiry
} = require('./helpers');

const admin = adminCredentials();
const rabbit = process.env.GEARSHARE_E2E_RABBITMQ_USER && process.env.GEARSHARE_E2E_RABBITMQ_PASSWORD
  ? { username: process.env.GEARSHARE_E2E_RABBITMQ_USER, password: process.env.GEARSHARE_E2E_RABBITMQ_PASSWORD }
  : null;
const repoRoot = path.resolve(__dirname, '..', '..');

function compose(args) {
  execSync(`docker compose ${args}`, { cwd: repoRoot, stdio: 'pipe' });
}

async function waitHealthy(request, base) {
  await expect.poll(async () => {
    try { return (await request.get(`${base}/health`, { timeout: 5_000 })).status(); } catch { return 0; }
  }, { timeout: 120_000, intervals: [2_000] }).toBe(200);
}

async function queueDepth(request, queue) {
  const auth = 'Basic ' + Buffer.from(`${rabbit.username}:${rabbit.password}`).toString('base64');
  const response = await request.get(`http://localhost:15673/api/queues/%2F/${encodeURIComponent(queue)}`, { headers: { Authorization: auth } });
  expect(response.status()).toBe(200);
  const body = await response.json();
  return body.messages ?? 0;
}

test.describe('RabbitMQ reliability', () => {
  test.skip(!admin || !rabbit, 'Needs GEARSHARE_E2E_ADMIN_* and GEARSHARE_E2E_RABBITMQ_* environment variables.');
  test.setTimeout(420_000);

  let adminPage;
  let equipment;

  test.beforeAll(async ({ browser }) => {
    adminPage = await (await browser.newContext()).newPage();
    await loginAdmin(adminPage, admin);
    const probe = await (await browser.newContext()).newPage();
    equipment = await createSyncedEquipment(adminPage, probe.request, { units: 10 });
  });

  test('E2E-REL-01: Admin offline - inquiry waits in the Admin queue, offer arrives after restart', async ({ browser, request }) => {
    const client = await (await browser.newContext()).newPage();
    const email = auditEmail('rel-admin');
    await registerCustomer(client, email);
    await loginCustomer(client, email);

    compose('stop admin');
    try {
      await submitInquiry(client, equipment.id, `Audit Admin Offline ${Date.now()}`);
      await expect.poll(() => queueDepth(request, 'gearshare.admin.inbox'), { timeout: 30_000 }).toBeGreaterThan(0);
      await client.screenshot({ path: '../audit/screenshots/e2e-rel-admin-offline-client.png', fullPage: true });
      await expect(client.getByRole('button', { name: /Accept This Exact Offer/i })).toHaveCount(0);
    } finally {
      compose('start admin');
    }
    await waitHealthy(request, ADMIN);
    await expect(client.getByRole('button', { name: /Accept This Exact Offer/i })).toBeVisible({ timeout: 120_000 });
    await expect.poll(() => queueDepth(request, 'gearshare.admin.inbox'), { timeout: 30_000 }).toBe(0);
  });

  test('E2E-REL-02: Client offline - catalogue update waits in the Client queue, applied after restart', async ({ request }) => {
    const sku = equipment.sku;
    compose('stop client');
    try {
      // Admin renames the audit equipment while the Client is down.
      await adminPage.goto(`${ADMIN}${equipment.href.replace('/Details/', '/Edit/')}`);
      await adminPage.fill('#Name', `Audit Renamed While Client Offline ${sku}`);
      await adminPage.locator('form[action*="/Equipments/Edit"] button[type=submit]').first().click();
      await expect(adminPage.locator('.validation-summary-errors li, .field-validation-error')).toHaveCount(0);
      await expect.poll(() => queueDepth(request, 'gearshare.client.inbox'), { timeout: 30_000 }).toBeGreaterThan(0);
    } finally {
      compose('start client');
    }
    await waitHealthy(request, CLIENT);
    await expect.poll(async () => (await (await request.get(`${CLIENT}/Catalog/Details/${equipment.id}`)).text()),
      { timeout: 120_000 }).toContain('Audit Renamed While Client Offline');
    await expect.poll(() => queueDepth(request, 'gearshare.client.inbox'), { timeout: 30_000 }).toBe(0);
  });

  test('E2E-REL-03: RabbitMQ down - Outbox keeps the inquiry, health is Degraded, delivery resumes', async ({ browser, request }) => {
    const client = await (await browser.newContext()).newPage();
    const email = auditEmail('rel-broker');
    await registerCustomer(client, email);
    await loginCustomer(client, email);

    compose('stop rabbitmq');
    try {
      await expect.poll(async () => (await (await request.get(`${CLIENT}/health`)).text()), { timeout: 60_000 }).toBe('Degraded');
      // The customer can still use the site and submit; the message stays in the SQL Outbox.
      await submitInquiry(client, equipment.id, `Audit Broker Down ${Date.now()}`);
      await client.screenshot({ path: '../audit/screenshots/e2e-rel-broker-down-client.png', fullPage: true });
    } finally {
      compose('start rabbitmq');
    }
    await expect.poll(async () => (await (await request.get(`${CLIENT}/health`)).text()), { timeout: 180_000, intervals: [3_000] }).toBe('Healthy');
    await waitHealthy(request, ADMIN);
    await expect(client.getByRole('button', { name: /Accept This Exact Offer/i })).toBeVisible({ timeout: 180_000 });
  });
});
