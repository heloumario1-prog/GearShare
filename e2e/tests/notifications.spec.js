// Persistent notification inboxes on both apps: live unread counters, history,
// mark all as read, per-staff read state and customer isolation.
const { test, expect } = require('@playwright/test');
const {
  CLIENT, ADMIN, AUDIT_PASSWORD, auditEmail, registerCustomer, loginCustomer, adminCredentials, loginAdmin,
  createSyncedEquipment, submitInquiry, unreadCount
} = require('./helpers');

const admin = adminCredentials();

test.describe('Notifications', () => {
  test.skip(!admin, 'Set GEARSHARE_E2E_ADMIN_EMAIL and GEARSHARE_E2E_ADMIN_PASSWORD to run Admin flows.');
  test.setTimeout(240_000);

  test('E2E-NOTIF-01..06: live counters, history, mark all, per-staff state, customer isolation', async ({ browser }) => {
    const stamp = Date.now();
    const adminPage = await (await browser.newContext()).newPage();
    const staffPage = await (await browser.newContext()).newPage();
    const customerA = await (await browser.newContext()).newPage();
    const customerB = await (await browser.newContext()).newPage();

    await loginAdmin(adminPage, admin);

    // A second staff member, to prove read state is per user.
    const staffEmail = auditEmail('staff');
    await adminPage.goto(`${ADMIN}/Staff/Create`);
    await adminPage.fill('#Email', staffEmail);
    await adminPage.selectOption('#Role', 'Staff');
    await adminPage.fill('#Password', AUDIT_PASSWORD);
    await adminPage.fill('#ConfirmPassword', AUDIT_PASSWORD);
    await adminPage.locator('form[action*="/Staff/Create"] button[type=submit]').click();
    await expect(adminPage.locator('.validation-summary-errors li, .field-validation-error')).toHaveCount(0);
    await loginAdmin(staffPage, { email: staffEmail, password: AUDIT_PASSWORD });

    // Both staff start from a clean slate.
    for (const page of [adminPage, staffPage]) {
      await page.goto(`${ADMIN}/Notifications`);
      await page.getByRole('button', { name: /Mark all as read/i }).click();
      await expect.poll(() => unreadCount(page)).toBe(0);
    }

    const { id } = await createSyncedEquipment(adminPage, customerA.request);

    const emailA = auditEmail('notif-a');
    await registerCustomer(customerA, emailA);
    await loginCustomer(customerA, emailA);
    const emailB = auditEmail('notif-b');
    await registerCustomer(customerB, emailB);
    await loginCustomer(customerB, emailB);
    await customerB.goto(`${CLIENT}/Notifications`);

    // E2E-NOTIF-01: customer A's inquiry raises staff counters live, with no reload.
    await adminPage.goto(`${ADMIN}/Reservations`);
    await staffPage.goto(`${ADMIN}/Reservations`);
    await submitInquiry(customerA, id, `Audit Notif ${stamp}`);
    await expect.poll(() => unreadCount(adminPage), { timeout: 60_000 }).toBeGreaterThan(0);
    await expect.poll(() => unreadCount(staffPage), { timeout: 60_000 }).toBeGreaterThan(0);

    // E2E-NOTIF-02: customer A's counter rises live when the automatic offer arrives.
    await expect.poll(() => unreadCount(customerA), { timeout: 60_000 }).toBeGreaterThan(0);

    // E2E-NOTIF-03: customer B sees nothing of A's.
    await customerB.reload();
    await customerB.waitForLoadState('networkidle');
    expect(await unreadCount(customerB)).toBe(0);
    await expect(customerB.locator('body')).not.toContainText(`Audit Notif ${stamp}`);

    // E2E-NOTIF-04: history persists and mark all clears the customer counter.
    await customerA.goto(`${CLIENT}/Notifications`);
    await expect(customerA.getByRole('button', { name: /View inquiry/i }).first()).toBeVisible();
    await customerA.getByRole('button', { name: /Mark all as read/i }).click();
    await expect.poll(() => unreadCount(customerA)).toBe(0);
    await customerA.reload();
    await expect(customerA.getByRole('button', { name: /View inquiry/i }).first()).toBeVisible();
    await customerA.waitForLoadState('networkidle');
    expect(await unreadCount(customerA)).toBe(0);

    // E2E-NOTIF-05: Admin marks all read; the other staff member keeps unread items.
    await adminPage.goto(`${ADMIN}/Notifications`);
    await adminPage.getByRole('button', { name: /Mark all as read/i }).click();
    await expect.poll(() => unreadCount(adminPage)).toBe(0);
    await staffPage.reload();
    // The badge is filled by the feed request after load, so poll for it.
    await expect.poll(() => unreadCount(staffPage), { timeout: 15_000 }).toBeGreaterThan(0);
    await adminPage.reload();
    await adminPage.waitForLoadState('networkidle');
    expect(await unreadCount(adminPage)).toBe(0);
    await staffPage.screenshot({ path: '../audit/screenshots/e2e-staff-unread-after-admin-read.png' });

    // E2E-NOTIF-06: customer B cannot open customer A's notification by id.
    const notificationIdA = await customerA.locator('form[action*="/Notifications/Open"] input[name="id"]').first().getAttribute('value');
    const token = await customerB.locator('input[name="__RequestVerificationToken"]').first().getAttribute('value');
    const response = await customerB.request.post(`${CLIENT}/Notifications/Open`, {
      form: { id: notificationIdA, __RequestVerificationToken: token }, maxRedirects: 0
    });
    expect(response.status()).toBe(404);
  });
});
