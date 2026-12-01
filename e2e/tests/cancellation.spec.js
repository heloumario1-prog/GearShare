// Decline, withdrawal before approval, and post-approval cancellation
// (approved and rejected), including duplicate-request protection.
const { test, expect } = require('@playwright/test');
const {
  CLIENT, ADMIN, auditEmail, registerCustomer, loginCustomer, adminCredentials, loginAdmin,
  createSyncedEquipment, submitInquiry
} = require('./helpers');

const admin = adminCredentials();

async function newCustomer(browser, tag) {
  const page = await (await browser.newContext()).newPage();
  const email = auditEmail(tag);
  await registerCustomer(page, email);
  await loginCustomer(page, email);
  return page;
}

async function acceptOffer(clientPage) {
  const accept = clientPage.getByRole('button', { name: /Accept This Exact Offer/i });
  await expect(accept).toBeVisible({ timeout: 60_000 });
  await accept.click();
}

async function openAdminReservation(adminPage, customerName) {
  await adminPage.goto(`${ADMIN}/Reservations?search=${encodeURIComponent(customerName)}`);
  const row = adminPage.locator('tr', { hasText: customerName });
  await expect.poll(async () => {
    await adminPage.reload();
    return row.count();
  }, { timeout: 60_000, message: `reservation for ${customerName} reaches Admin` }).toBeGreaterThan(0);
  await row.locator('a[href*="/Reservations/Details/"]').first().click();
}

async function approve(adminPage, customerName) {
  await openAdminReservation(adminPage, customerName);
  await adminPage.getByRole('button', { name: /Approve reservation/i }).click();
  await expect(adminPage.locator('body')).toContainText(/Approved/i);
}

// The inquiry page shows one stage panel at a time; open the one we need.
async function openStage(clientPage, preferredStage, button) {
  await expect.poll(async () => {
    for (const stage of [preferredStage, 2, 3, 4, 5]) {
      await clientPage.click(`#gs-stage-tab-${stage}`);
      if (await button.isVisible()) return true;
    }
    return false;
  }, { timeout: 60_000, message: 'stage control becomes available' }).toBe(true);
}

async function requestCancellation(clientPage) {
  const button = clientPage.getByRole('button', { name: /Request Cancellation/i });
  await openStage(clientPage, 3, button);
  await clientPage.fill('#cancellationReason', 'Audit test: plans changed.');
  await button.click();
}

test.describe('Cancellation and withdrawal', () => {
  test.skip(!admin, 'Set GEARSHARE_E2E_ADMIN_EMAIL and GEARSHARE_E2E_ADMIN_PASSWORD to run Admin flows.');
  test.setTimeout(240_000);

  let adminPage;
  let equipment;

  test.beforeAll(async ({ browser }) => {
    adminPage = await (await browser.newContext()).newPage();
    await loginAdmin(adminPage, admin);
    const probe = await (await browser.newContext()).newPage();
    equipment = await createSyncedEquipment(adminPage, probe.request, { units: 10 });
  });

  test('E2E-CANC-01: declining an offer creates no Admin reservation', async ({ browser }) => {
    const name = `Audit Decline ${Date.now()}`;
    const client = await newCustomer(browser, 'decline');
    await submitInquiry(client, equipment.id, name);
    const decline = client.getByRole('button', { name: /Decline Offer/i });
    await expect(decline).toBeVisible({ timeout: 60_000 });
    await decline.click();
    await expect(client.locator('body')).toContainText(/Declined/i, { timeout: 30_000 });

    await adminPage.goto(`${ADMIN}/Reservations?search=${encodeURIComponent(name)}`);
    await expect(adminPage.locator('tr', { hasText: name })).toHaveCount(0);
  });

  test('E2E-CANC-02: withdrawal before approval cancels the Admin reservation', async ({ browser }) => {
    const name = `Audit Withdraw ${Date.now()}`;
    const client = await newCustomer(browser, 'withdraw');
    await submitInquiry(client, equipment.id, name);
    await acceptOffer(client);
    const withdraw = client.getByRole('button', { name: /Withdraw Request Before Admin Approval/i });
    await openStage(client, 2, withdraw);
    await withdraw.click();
    await expect(client.locator('body')).toContainText(/Withdrawn/i, { timeout: 60_000 });
    await client.screenshot({ path: '../audit/screenshots/e2e-client-withdrawn.png', fullPage: true });

    await adminPage.goto(`${ADMIN}/Reservations?search=${encodeURIComponent(name)}`);
    const rows = adminPage.locator('tr', { hasText: name });
    if (await rows.count() > 0) {
      await expect(rows.first()).toContainText(/Cancel/i);
    }
  });

  test('E2E-CANC-03: approved cancellation releases the booking; repeat requests are blocked', async ({ browser }) => {
    const name = `Audit Cancel ${Date.now()}`;
    const client = await newCustomer(browser, 'cancel');
    await submitInquiry(client, equipment.id, name);
    await acceptOffer(client);
    await approve(adminPage, name);
    await requestCancellation(client);
    await expect(client.getByRole('button', { name: /Request Cancellation/i })).toHaveCount(0, { timeout: 30_000 });

    await openAdminReservation(adminPage, name);
    await expect.poll(async () => {
      await adminPage.reload();
      return adminPage.getByRole('button', { name: /Approve cancellation/i }).count();
    }, { timeout: 60_000 }).toBeGreaterThan(0);
    await adminPage.fill('#customerCancellationReason', 'Audit test: approved.');
    await adminPage.getByRole('button', { name: /Approve cancellation/i }).click();
    await expect(adminPage.locator('body')).toContainText(/Cancelled/i);

    await expect(client.locator('body')).toContainText(/Cancelled/i, { timeout: 60_000 });
    await client.screenshot({ path: '../audit/screenshots/e2e-client-cancelled.png', fullPage: true });
  });

  test('E2E-CANC-04: rejected cancellation keeps the booking and tells the customer', async ({ browser }) => {
    const name = `Audit Reject ${Date.now()}`;
    const client = await newCustomer(browser, 'reject');
    await submitInquiry(client, equipment.id, name);
    await acceptOffer(client);
    await approve(adminPage, name);
    await requestCancellation(client);

    await openAdminReservation(adminPage, name);
    await expect.poll(async () => {
      await adminPage.reload();
      return adminPage.getByRole('button', { name: /Reject request/i }).count();
    }, { timeout: 60_000 }).toBeGreaterThan(0);
    await adminPage.fill('#customerCancellationReason', 'Audit test: rejected.');
    await adminPage.getByRole('button', { name: /Reject request/i }).click();

    await expect(client.locator('body')).toContainText(/Audit test: rejected\./, { timeout: 60_000 });
    await expect(client.locator('body')).not.toContainText(/Booking status:\s*Cancelled/i);
  });
});
