const { expect } = require('@playwright/test');

const CLIENT = process.env.GEARSHARE_CLIENT_URL || 'http://localhost:5080';
const ADMIN = process.env.GEARSHARE_ADMIN_URL || 'http://localhost:5081';

// Test-only password for disposable audit accounts created by these specs.
const AUDIT_PASSWORD = 'Audit-Test-Pass1!';

function auditEmail(tag) {
  return `audit-${tag}-${Date.now()}@gearshare.test`;
}

/** Registers a Client account and confirms it through Identity's link page. */
async function registerCustomer(page, email) {
  await page.goto(`${CLIENT}/Identity/Account/Register`);
  await page.fill('#Input_Email', email);
  await page.fill('#Input_Password', AUDIT_PASSWORD);
  await page.fill('#Input_ConfirmPassword', AUDIT_PASSWORD);
  await page.click('#registerSubmit');
  await expect(page).toHaveURL(/RegisterConfirmation/i);
  await page.click('#confirm-link');
  await expect(page.locator('body')).toContainText(/confirm/i);
}

async function loginCustomer(page, email) {
  await page.goto(`${CLIENT}/Identity/Account/Login`);
  await page.fill('#Input_Email', email);
  await page.fill('#Input_Password', AUDIT_PASSWORD);
  await page.click('#login-submit');
  await expect(page).not.toHaveURL(/Account\/Login/i);
}

function adminCredentials() {
  const email = process.env.GEARSHARE_E2E_ADMIN_EMAIL;
  const password = process.env.GEARSHARE_E2E_ADMIN_PASSWORD;
  return email && password ? { email, password } : null;
}

async function loginAdmin(page, credentials) {
  await page.goto(`${ADMIN}/Identity/Account/Login`);
  await page.fill('#Input_Email', credentials.email);
  await page.fill('#Input_Password', credentials.password);
  await page.click('button[type=submit]');
  await expect(page).not.toHaveURL(/Account\/Login/i);
}

function lebanonDate(offsetDays = 0) {
  const d = new Date(Date.now() + offsetDays * 86_400_000);
  return new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Beirut' }).format(d);
}

/** Creates clearly labelled audit equipment in Admin and returns its id once the Client catalogue has it. */
async function createSyncedEquipment(adminPage, clientRequest, { units = 5, price = '40.00' } = {}) {
  const stamp = Date.now();
  const sku = `AUDIT-${stamp}`;
  await adminPage.goto(`${ADMIN}/Equipments/Create`);
  const category = await adminPage.locator('#CategoryId option:not([value=""])').first().getAttribute('value');
  await adminPage.selectOption('#CategoryId', category);
  await adminPage.fill('#SKU', sku);
  await adminPage.fill('#Name', `Audit E2E Item ${stamp}`);
  await adminPage.fill('#Description', 'Created by the Playwright audit suite.');
  await adminPage.fill('#DailyPrice', price);
  await adminPage.fill('#TotalQuantity', String(units));
  await adminPage.locator('form[action*="/Equipments/Create"] button[type=submit]').first().click();
  await expect(adminPage.locator('.validation-summary-errors li, .field-validation-error')).toHaveCount(0);
  await adminPage.goto(`${ADMIN}/Equipments?search=${sku}`);
  const href = await adminPage.locator('tr', { hasText: sku }).locator('a[href*="/Equipments/Details/"]').first().getAttribute('href');
  const id = href.split('/').pop();
  await expect.poll(async () => (await clientRequest.get(`${CLIENT}/Catalog/Details/${id}`)).status(),
    { timeout: 60_000, message: 'equipment synchronized to the Client catalogue' }).toBe(200);
  return { id, sku, href };
}

/** Puts quantity units in the basket and submits an inquiry for today -> tomorrow. Leaves the page on the inquiry details. */
async function submitInquiry(clientPage, equipmentId, customerName, quantity = 1) {
  await clientPage.goto(`${CLIENT}/Catalog/Details/${equipmentId}`);
  await clientPage.fill('#basketQuantity', String(quantity));
  await clientPage.locator('form[action*="/RentalBasket/Add"] button[type=submit]').click();
  await expect(clientPage).toHaveURL(/\/RentalBasket/i);
  await clientPage.fill('#CustomerName', customerName);
  await clientPage.fill('#CustomerPhone', '+961 70 000 000');
  await clientPage.fill('#StartDate', lebanonDate(0));
  await clientPage.fill('#EndDate', lebanonDate(1));
  await clientPage.click('#submitRentalInquiry');
  await expect(clientPage).toHaveURL(/\/RentalBasket\/Details\//i);
}

/** Reads the visible unread badge (0 when hidden). */
async function unreadCount(page) {
  const badge = page.locator('#gs-unread-count');
  if (await badge.isHidden()) return 0;
  const text = (await badge.textContent()).trim();
  return text === '99+' ? 100 : Number(text);
}

module.exports = {
  CLIENT, ADMIN, AUDIT_PASSWORD, auditEmail, registerCustomer, loginCustomer, adminCredentials, loginAdmin,
  lebanonDate, createSyncedEquipment, submitInquiry, unreadCount
};
