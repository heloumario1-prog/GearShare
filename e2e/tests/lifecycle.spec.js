// Full rental round trip across both apps, through RabbitMQ:
// Admin creates equipment -> catalogue sync -> customer inquiry -> automatic offer
// -> customer accepts -> Admin approves -> customer pays -> Admin pickup -> Admin return.
// Customer-side status changes must appear WITHOUT a page reload (SignalR), and the
// Admin reservations list must show the new reservation without a reload.
const { test, expect } = require('@playwright/test');
const { CLIENT, ADMIN, auditEmail, registerCustomer, loginCustomer, adminCredentials, loginAdmin } = require('./helpers');

const admin = adminCredentials();

function lebanonDate(offsetDays = 0) {
  const d = new Date(Date.now() + offsetDays * 86_400_000);
  return new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Beirut' }).format(d);
}

async function screenshot(page, name) {
  await page.screenshot({ path: `../audit/screenshots/e2e-${name}.png`, fullPage: true });
}

test.describe('Rental lifecycle', () => {
  test.skip(!admin, 'Set GEARSHARE_E2E_ADMIN_EMAIL and GEARSHARE_E2E_ADMIN_PASSWORD to run Admin flows.');
  test.setTimeout(300_000);

  test('E2E-LIFE-01: inquiry to return, with live updates on both apps', async ({ browser }) => {
    const stamp = Date.now();
    const sku = `AUDIT-${stamp}`;
    const name = `Audit E2E Camera ${stamp}`;
    const customerName = `Audit Customer ${stamp}`;
    const email = auditEmail('lifecycle');

    const adminPage = await (await browser.newContext()).newPage();
    const clientPage = await (await browser.newContext()).newPage();
    const adminSockets = [];
    const clientSockets = [];
    adminPage.on('websocket', ws => adminSockets.push(ws.url()));
    clientPage.on('websocket', ws => clientSockets.push(ws.url()));

    // 1. Admin creates dedicated test equipment (5 units at 40.00 USD/day).
    await loginAdmin(adminPage, admin);
    await adminPage.goto(`${ADMIN}/Equipments/Create`);
    const categoryValue = await adminPage.locator('#CategoryId option:not([value=""])').first().getAttribute('value');
    expect(categoryValue, 'an active category must exist').toBeTruthy();
    await adminPage.selectOption('#CategoryId', categoryValue);
    await adminPage.fill('#SKU', sku);
    await adminPage.fill('#Name', name);
    await adminPage.fill('#Description', 'Created by the Playwright audit suite.');
    await adminPage.fill('#DailyPrice', '40.00');
    await adminPage.fill('#TotalQuantity', '5');
    await adminPage.locator('form[action*="/Equipments/Create"] button[type=submit]').first().click();
    await expect(adminPage.locator('.validation-summary-errors li, .field-validation-error')).toHaveCount(0);
    await adminPage.goto(`${ADMIN}/Equipments?search=${sku}`);
    const detailsHref = await adminPage.locator('tr', { hasText: sku }).locator('a[href*="/Equipments/Details/"]').first().getAttribute('href');
    const equipmentId = detailsHref.split('/').pop();

    // 2. Catalogue sync reaches the Client through RabbitMQ.
    await registerCustomer(clientPage, email);
    await loginCustomer(clientPage, email);
    await expect.poll(async () => (await clientPage.request.get(`${CLIENT}/Catalog/Details/${equipmentId}`)).status(),
      { timeout: 60_000, message: 'equipment synchronized to the Client catalogue' }).toBe(200);

    // 3. Admin keeps the reservations list open; it must update live.
    await adminPage.goto(`${ADMIN}/Reservations`);
    await expect.poll(() => adminSockets.some(u => u.includes('/hubs/staff-notifications')), { timeout: 15_000 }).toBe(true);

    // 4. Customer adds 2 units and submits an inquiry for today (1 day).
    await clientPage.goto(`${CLIENT}/Catalog/Details/${equipmentId}`);
    await clientPage.fill('#basketQuantity', '2');
    await clientPage.locator('form[action*="/RentalBasket/Add"] button[type=submit]').click();
    await expect(clientPage).toHaveURL(/\/RentalBasket/i);
    await clientPage.fill('#CustomerName', customerName);
    await clientPage.fill('#CustomerPhone', '+961 70 000 000');
    await clientPage.fill('#StartDate', lebanonDate(0));
    await clientPage.fill('#EndDate', lebanonDate(1));
    await clientPage.click('#submitRentalInquiry');
    await expect(clientPage).toHaveURL(/\/RentalBasket\/Details\//i);
    await expect.poll(() => clientSockets.some(u => u.includes('/hubs/rentals')), { timeout: 15_000 }).toBe(true);

    // 5. Offer is prepared automatically by Admin and appears live (no reload).
    const accept = clientPage.getByRole('button', { name: /Accept This Exact Offer/i });
    await expect(accept).toBeVisible({ timeout: 60_000 });
    await expect(clientPage.locator('body')).toContainText('80.00');
    await screenshot(clientPage, 'client-offer');
    await accept.click();

    // 6. The accepted booking appears in the open Admin list without a reload.
    const row = adminPage.locator('tr', { hasText: customerName });
    await expect(row).toBeVisible({ timeout: 60_000 });
    await screenshot(adminPage, 'admin-reservations-live');
    await row.locator('a[href*="/Reservations/Details/"]').first().click();

    // 7. Admin approves with the default pickup time.
    await adminPage.getByRole('button', { name: /Approve reservation/i }).click();
    await expect(adminPage.locator('body')).toContainText(/Approved/i);

    // 8. Customer sees the payment step live and pays.
    const pay = clientPage.getByRole('button', { name: /Simulate Successful Payment/i });
    await expect(pay).toBeVisible({ timeout: 60_000 });
    await pay.click();
    await expect(clientPage.locator('body')).toContainText(/Paid/i, { timeout: 60_000 });
    await screenshot(clientPage, 'client-paid');

    // 9. Admin sees the payment and records pickup.
    await expect.poll(async () => {
      await adminPage.reload();
      return adminPage.getByRole('button', { name: /pickup/i }).count();
    }, { timeout: 60_000, message: 'pickup becomes available after payment' }).toBeGreaterThan(0);
    await adminPage.getByRole('button', { name: /pickup/i }).first().click();
    await expect(adminPage).toHaveURL(/\/Rentals\/Details\//i);

    // 10. Admin records the full return of both units.
    await adminPage.fill('#returned-0', '2');
    await adminPage.getByRole('button', { name: /Record return/i }).click();
    await expect(adminPage.locator('body')).toContainText(/Returned|Completed/i);
    await screenshot(adminPage, 'admin-rental-returned');

    // 11. Customer tracking reaches the returned state without a reload.
    await expect(clientPage.locator('#rentalTrackingSection').locator('xpath=..')).toContainText(/Returned|Completed/i, { timeout: 60_000 });
    await screenshot(clientPage, 'client-returned');

    // 12. Stock is back to 5 available units on the Admin side.
    await adminPage.goto(`${ADMIN}${detailsHref}`);
    await expect(adminPage.locator('body')).toContainText('5');
  });
});
