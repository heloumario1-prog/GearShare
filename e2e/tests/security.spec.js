// Role permissions with real sign-ins, ownership, antiforgery, output encoding,
// server-side validation, error exposure and Gemini graceful behaviour.
const { test, expect } = require('@playwright/test');
const {
  CLIENT, ADMIN, AUDIT_PASSWORD, auditEmail, registerCustomer, loginCustomer, adminCredentials, loginAdmin,
  createSyncedEquipment, submitInquiry, lebanonDate
} = require('./helpers');

const admin = adminCredentials();

async function createStaff(adminPage, role) {
  const email = auditEmail(role.toLowerCase());
  await adminPage.goto(`${ADMIN}/Staff/Create`);
  await adminPage.fill('#Email', email);
  await adminPage.selectOption('#Role', role);
  await adminPage.fill('#Password', AUDIT_PASSWORD);
  await adminPage.fill('#ConfirmPassword', AUDIT_PASSWORD);
  await adminPage.locator('form[action*="/Staff/Create"] button[type=submit]').click();
  await expect(adminPage.locator('.validation-summary-errors li, .field-validation-error')).toHaveCount(0);
  return email;
}

async function customer(browser, tag) {
  const page = await (await browser.newContext()).newPage();
  const email = auditEmail(tag);
  await registerCustomer(page, email);
  await loginCustomer(page, email);
  return page;
}

test.describe('Validation and security', () => {
  test.skip(!admin, 'Set GEARSHARE_E2E_ADMIN_EMAIL and GEARSHARE_E2E_ADMIN_PASSWORD to run Admin flows.');
  test.setTimeout(240_000);

  let adminPage;
  let equipment;

  test.beforeAll(async ({ browser }) => {
    adminPage = await (await browser.newContext()).newPage();
    await loginAdmin(adminPage, admin);
    const probe = await (await browser.newContext()).newPage();
    equipment = await createSyncedEquipment(adminPage, probe.request, { units: 3 });
  });

  test('E2E-SEC-01: Staff and Manager permissions with real sign-ins', async ({ browser }) => {
    const staff = await (await browser.newContext()).newPage();
    await loginAdmin(staff, { email: await createStaff(adminPage, 'Staff'), password: AUDIT_PASSWORD });
    for (const path of ['/Reports', '/Staff', '/Equipments/Create', '/EquipmentCategories/Create', '/Maintenance/Create']) {
      await staff.goto(`${ADMIN}${path}`);
      await expect(staff, `Staff -> ${path}`).toHaveURL(/AccessDenied/i);
    }
    for (const path of ['/Reservations', '/Equipments', '/Rentals', '/Notifications']) {
      const response = await staff.goto(`${ADMIN}${path}`);
      expect(response.status(), `Staff -> ${path}`).toBe(200);
    }

    const manager = await (await browser.newContext()).newPage();
    await loginAdmin(manager, { email: await createStaff(adminPage, 'Manager'), password: AUDIT_PASSWORD });
    expect((await manager.goto(`${ADMIN}/Reports`)).status()).toBe(200);
    await manager.screenshot({ path: '../audit/screenshots/e2e-manager-reports.png', fullPage: true });
    for (const path of ['/Staff', '/Equipments/Create']) {
      await manager.goto(`${ADMIN}${path}`);
      await expect(manager, `Manager -> ${path}`).toHaveURL(/AccessDenied/i);
    }
  });

  test('E2E-SEC-02: a customer cannot read another customer\'s inquiry', async ({ browser }) => {
    const a = await customer(browser, 'owner-a');
    await submitInquiry(a, equipment.id, `Audit Owner ${Date.now()}`);
    const inquiryUrl = a.url();
    const b = await customer(browser, 'owner-b');
    const response = await b.goto(inquiryUrl);
    expect(response.status()).toBe(404);
  });

  test('E2E-SEC-03: POSTs without an antiforgery token are rejected', async ({ browser }) => {
    const c = await customer(browser, 'csrf');
    const response = await c.request.post(`${CLIENT}/RentalBasket/Add`, { form: { equipmentId: equipment.id, quantity: '1' }, maxRedirects: 0 });
    expect(response.status()).toBe(400);
    const adminResponse = await adminPage.request.post(`${ADMIN}/Notifications/MarkAll`, { maxRedirects: 0 });
    expect(adminResponse.status()).toBe(400);
  });

  test('E2E-SEC-04: customer-supplied text is encoded on the Admin side', async ({ browser }) => {
    const c = await customer(browser, 'xss');
    const payload = `<img src=x onerror="window.__gsXss=1">Audit XSS ${Date.now()}`;
    await submitInquiry(c, equipment.id, payload);
    // Reservations reach the Admin list once the customer accepts the offer.
    const accept = c.getByRole('button', { name: /Accept This Exact Offer/i });
    await expect(accept).toBeVisible({ timeout: 60_000 });
    await accept.click();
    await adminPage.goto(`${ADMIN}/Reservations`);
    // Inquiries reach Admin via RabbitMQ; wait for the row, then check nothing executed.
    await expect.poll(async () => {
      await adminPage.reload();
      return adminPage.getByText(payload, { exact: false }).count();
    }, { timeout: 60_000 }).toBeGreaterThan(0);
    expect(await adminPage.evaluate(() => window.__gsXss)).toBeUndefined();
    expect(await adminPage.locator('img[src="x"]').count()).toBe(0);
  });

  test('E2E-SEC-05: server-side validation rejects invalid equipment and inquiry input', async ({ browser }) => {
    // Negative price, zero stock, duplicate SKU (client-side validation bypassed with novalidate).
    await adminPage.goto(`${ADMIN}/Equipments/Create`);
    await adminPage.evaluate(() => document.querySelectorAll('form').forEach(f => f.setAttribute('novalidate', '')));
    const category = await adminPage.locator('#CategoryId option:not([value=""])').first().getAttribute('value');
    await adminPage.selectOption('#CategoryId', category);
    await adminPage.fill('#SKU', equipment.sku);
    await adminPage.fill('#Name', 'Audit invalid');
    await adminPage.fill('#DailyPrice', '-5');
    await adminPage.fill('#TotalQuantity', '-1');
    await adminPage.evaluate(() => { if (window.jQuery) window.jQuery('form').each(function () { const v = window.jQuery(this).data('validator'); if (v) v.settings.ignore = '*'; }); });
    await adminPage.locator('form[action*="/Equipments/Create"] button[type=submit]').first().click();
    await expect(adminPage).toHaveURL(/\/Equipments\/Create/i);
    const errors = await adminPage.locator('.field-validation-error, .validation-summary-errors li').allTextContents();
    expect(errors.join(' | ')).toMatch(/SKU/i);
    expect(errors.length).toBeGreaterThanOrEqual(3);
    await adminPage.screenshot({ path: '../audit/screenshots/e2e-admin-validation.png', fullPage: true });

    // Inquiry with the end date before the start date.
    const c = await customer(browser, 'dates');
    await c.goto(`${CLIENT}/Catalog/Details/${equipment.id}`);
    await c.fill('#basketQuantity', '1');
    await c.locator('form[action*="/RentalBasket/Add"] button[type=submit]').click();
    await c.evaluate(() => document.querySelectorAll('form').forEach(f => f.setAttribute('novalidate', '')));
    await c.fill('#CustomerName', 'Audit Dates');
    await c.fill('#CustomerPhone', '+961 70 000 000');
    await c.fill('#StartDate', lebanonDate(3));
    await c.fill('#EndDate', lebanonDate(1));
    await c.click('#submitRentalInquiry');
    await expect(c).not.toHaveURL(/\/RentalBasket\/Details\//i);
    await expect(c.locator('.field-validation-error, .validation-summary-errors, .text-danger').first()).toBeVisible();
  });

  test('E2E-SEC-06: error responses do not leak stack traces', async ({ browser }) => {
    const c = await customer(browser, 'errors');
    for (const url of [`${CLIENT}/RentalBasket/Details/not-a-guid`, `${CLIENT}/RentalBasket/Details/${crypto.randomUUID()}`, `${ADMIN}/Reservations/Details/not-a-guid`]) {
      const page = url.startsWith(ADMIN) ? adminPage : c;
      const response = await page.goto(url);
      expect(response.status(), url).toBeGreaterThanOrEqual(400);
      const body = await page.content();
      expect(body, url).not.toMatch(/at GearShare\.|StackTrace|System\.\w+Exception/);
    }
  });

  test('E2E-AI-01: Gemini recommendations either return catalogue items or fail gracefully', async ({ browser }) => {
    const c = await customer(browser, 'ai');
    await c.goto(`${CLIENT}/AiRecommendations`);
    await c.fill('#CustomerRequest', 'I am filming a short interview indoors and need a camera.');
    await c.locator('form[data-ai-form] button[type=submit]').click();
    await expect(c.locator('[data-ai-results], .gs-ai-message, .gs-ai-validation').first()).toBeVisible({ timeout: 45_000 });
    expect((await c.content())).not.toMatch(/StackTrace|System\.\w+Exception/);
    await c.screenshot({ path: '../audit/screenshots/e2e-ai-recommendations.png', fullPage: true });
    // Core rental flow does not depend on Gemini: the catalogue still answers.
    expect((await c.goto(`${CLIENT}/Catalog`)).status()).toBe(200);
  });
});
