// Captures the major pages of both apps for the UI/UX audit.
// Usage: node capture-screens.js <label>   (for example "before" or "after")
// Needs GEARSHARE_E2E_ADMIN_EMAIL / GEARSHARE_E2E_ADMIN_PASSWORD and a running stack.
// Uses an existing audit customer when GEARSHARE_E2E_CUSTOMER_EMAIL is set,
// otherwise registers a new audit customer.
const { chromium } = require('@playwright/test');
const fs = require('fs');
const path = require('path');

const CLIENT = process.env.GEARSHARE_CLIENT_URL || 'http://localhost:5080';
const ADMIN = process.env.GEARSHARE_ADMIN_URL || 'http://localhost:5081';
const PASSWORD = 'Audit-Test-Pass1!';
const label = process.argv[2] || 'before';
const outDir = path.resolve(__dirname, '..', 'audit', 'screenshots', label);
const viewports = { desktop: { width: 1440, height: 900 }, mobile: { width: 390, height: 844 } };

async function shoot(page, name) {
  for (const [kind, size] of Object.entries(viewports)) {
    await page.setViewportSize(size);
    await page.waitForTimeout(300);
    await page.screenshot({ path: path.join(outDir, `${name}-${kind}.png`), fullPage: true });
    // Horizontal overflow is a layout bug at any width.
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    if (overflow > 1) console.log(`OVERFLOW ${name} ${kind}: ${overflow}px`);
  }
}

async function visit(page, url, name) {
  const response = await page.goto(url);
  await page.waitForLoadState('networkidle').catch(() => {});
  console.log(`${response ? response.status() : '---'} ${name} ${url.replace(/^https?:\/\/[^/]+/, '')}`);
  await shoot(page, name);
}

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const browser = await chromium.launch();
  const theme = process.env.GEARSHARE_CAPTURE_THEME; // 'light' or 'dark' (Client only)
  const newPage = async () => { const ctx = await browser.newContext({ viewport: viewports.desktop }); if (theme) await ctx.addInitScript(t => { try { localStorage.setItem('gs-theme', t); } catch {} }, theme); return ctx.newPage(); };

  // Anonymous Client pages.
  const anon = await newPage();
  await visit(anon, `${CLIENT}/`, 'client-home-anon');
  await visit(anon, `${CLIENT}/Catalog`, 'client-catalog');
  const firstItem = await anon.locator('a[href*="/Catalog/Details/"]').first().getAttribute('href');
  if (firstItem) await visit(anon, `${CLIENT}${firstItem}`, 'client-catalog-details');
  await visit(anon, `${CLIENT}/Identity/Account/Login`, 'client-login');
  await visit(anon, `${CLIENT}/Identity/Account/Register`, 'client-register');

  // Signed-in customer.
  const customer = await newPage();
  let email = process.env.GEARSHARE_E2E_CUSTOMER_EMAIL;
  if (!email) {
    email = `audit-screens-${Date.now()}@gearshare.test`;
    await customer.goto(`${CLIENT}/Identity/Account/Register`);
    await customer.fill('#Input_Email', email);
    await customer.fill('#Input_Password', PASSWORD);
    await customer.fill('#Input_ConfirmPassword', PASSWORD);
    await customer.click('#registerSubmit');
    await customer.click('#confirm-link');
  }
  await customer.goto(`${CLIENT}/Identity/Account/Login`);
  await customer.fill('#Input_Email', email);
  await customer.fill('#Input_Password', PASSWORD);
  await customer.click('#login-submit');
  await visit(customer, `${CLIENT}/RentalBasket`, 'client-basket-empty');
  if (firstItem) {
    await customer.goto(`${CLIENT}${firstItem}`);
    await customer.fill('#basketQuantity', '1');
    await customer.locator('form[action*="/RentalBasket/Add"] button[type=submit]').click();
    await visit(customer, `${CLIENT}/RentalBasket`, 'client-basket-item');
  }
  if (firstItem && process.env.GEARSHARE_CAPTURE_INQUIRY === '1') {
    // Submit one labelled audit inquiry so the inquiry pages have content.
    const today = new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Beirut' }).format(new Date(Date.now() + 2 * 86_400_000));
    const after = new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Beirut' }).format(new Date(Date.now() + 4 * 86_400_000));
    await customer.goto(`${CLIENT}/RentalBasket`);
    await customer.fill('#CustomerName', 'Audit Screens');
    await customer.fill('#StartDate', today);
    await customer.fill('#EndDate', after);
    await customer.click('#submitRentalInquiry');
    await customer.getByRole('button', { name: /Accept This Exact Offer/i }).waitFor({ timeout: 60_000 }).catch(() => {});
    await shoot(customer, 'client-inquiry-offer');
  }
  await visit(customer, `${CLIENT}/RentalBasket/History`, 'client-inquiries');
  const inquiry = await customer.locator('a[href*="/RentalBasket/Details/"]').first().getAttribute('href').catch(() => null);
  if (inquiry) await visit(customer, `${CLIENT}${inquiry}`, 'client-inquiry-details');
  await visit(customer, `${CLIENT}/Reservations`, 'client-reservations');
  await visit(customer, `${CLIENT}/Notifications`, 'client-notifications');
  await visit(customer, `${CLIENT}/AiRecommendations`, 'client-ai');
  for (const [p, n] of [['', 'profile'], ['/Email', 'email'], ['/ChangePassword', 'password'], ['/TwoFactorAuthentication', '2fa'], ['/PersonalData', 'personal-data']]) {
    await visit(customer, `${CLIENT}/Identity/Account/Manage${p}`, `client-account-${n}`);
  }
  if (process.env.GEARSHARE_CAPTURE_CLIENT_ONLY === '1') { await browser.close(); console.log(`Saved to ${outDir}`); return; }

  // Admin.
  const admin = await (await browser.newContext({ viewport: viewports.desktop })).newPage();
  await visit(admin, `${ADMIN}/Identity/Account/Login`, 'admin-login');
  await admin.fill('#Input_Email', process.env.GEARSHARE_E2E_ADMIN_EMAIL);
  await admin.fill('#Input_Password', process.env.GEARSHARE_E2E_ADMIN_PASSWORD);
  await admin.click('#login-submit');
  for (const [p, n] of [['/', 'admin-dashboard'], ['/Equipments', 'admin-equipment'], ['/Equipments/Create', 'admin-equipment-create'],
    ['/EquipmentCategories', 'admin-categories'], ['/Maintenance', 'admin-maintenance'], ['/Maintenance/Create', 'admin-maintenance-create'],
    ['/Reservations', 'admin-reservations'], ['/Rentals', 'admin-rentals'], ['/Staff', 'admin-staff'], ['/Notifications', 'admin-notifications'],
    ['/Reports', 'admin-reports']]) {
    await visit(admin, `${ADMIN}${p}`, n);
  }
  await admin.goto(`${ADMIN}/Equipments`);
  const equipmentId = (await admin.locator('a[href*="/Equipments/Details/"]').first().getAttribute('href')).split('/').pop();
  for (const action of ['Details', 'Edit', 'Delete']) {
    await visit(admin, `${ADMIN}/Equipments/${action}/${equipmentId}`, `admin-equipment-${action.toLowerCase()}`);
  }
  await admin.goto(`${ADMIN}/Reservations`);
  const reservation = await admin.locator('a[href*="/Reservations/Details/"]').first().getAttribute('href').catch(() => null);
  if (reservation) await visit(admin, `${ADMIN}${reservation}`, 'admin-reservation-details');
  await admin.goto(`${ADMIN}/Rentals`);
  const rental = await admin.locator('a[href*="/Rentals/Details/"]').first().getAttribute('href').catch(() => null);
  if (rental) await visit(admin, `${ADMIN}${rental}`, 'admin-rental-details');

  await browser.close();
  console.log(`Saved to ${outDir}`);
})().catch(error => { console.error(error.message); process.exit(1); });
