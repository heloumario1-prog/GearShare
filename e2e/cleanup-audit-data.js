// Hides data created by the audit test suite, without deleting anything:
//  - deactivates equipment whose SKU starts with AUDIT- (the Client catalogue
//    is updated through the normal RabbitMQ EquipmentUpserted message)
//  - disables staff accounts whose email starts with audit- and ends with @gearshare.test
// Uses the Admin UI as the seed Admin, so every normal rule and message applies.
// Usage: node cleanup-audit-data.js   (needs GEARSHARE_E2E_ADMIN_EMAIL / _PASSWORD)
const { chromium } = require('@playwright/test');

const ADMIN = process.env.GEARSHARE_ADMIN_URL || 'http://localhost:5081';

(async () => {
  const browser = await chromium.launch();
  const page = await (await browser.newContext()).newPage();
  await page.goto(`${ADMIN}/Identity/Account/Login`);
  await page.fill('#Input_Email', process.env.GEARSHARE_E2E_ADMIN_EMAIL);
  await page.fill('#Input_Password', process.env.GEARSHARE_E2E_ADMIN_PASSWORD);
  await page.click('#login-submit');

  // Equipment
  await page.goto(`${ADMIN}/Equipments?search=AUDIT-&isActive=true`);
  const rows = page.locator('tr', { hasText: 'AUDIT-' });
  const ids = [];
  for (let i = 0; i < await rows.count(); i++) {
    const href = await rows.nth(i).locator('a[href*="/Equipments/Details/"]').first().getAttribute('href');
    if (href) ids.push(href.split('/').pop());
  }
  let deactivated = 0;
  for (const id of ids) {
    await page.goto(`${ADMIN}/Equipments/Delete/${id}`);
    const sku = await page.locator('text=/SKU: AUDIT-/').first().textContent().catch(() => '');
    if (!sku.includes('AUDIT-')) continue; // safety: only audit items
    const button = page.locator('form[action*="/Equipments/Delete"] button[type=submit]');
    if (await button.count() === 0) continue; // already inactive
    await button.click();
    deactivated++;
  }
  console.log(`Equipment deactivated: ${deactivated} of ${ids.length} active AUDIT- items`);

  // Staff accounts
  await page.goto(`${ADMIN}/Staff?search=audit-`);
  let disabled = 0;
  for (;;) {
    const row = page.locator('tr')
      .filter({ hasText: /audit-[a-z-]+-\d+@gearshare\.test/ })
      .filter({ has: page.locator('form[action*="/Staff/SetStatus"] button', { hasText: 'Disable' }) })
      .first();
    if (await row.count() === 0) break;
    await row.locator('form[action*="/Staff/SetStatus"] button', { hasText: 'Disable' }).click();
    await page.waitForLoadState('networkidle');
    await page.goto(`${ADMIN}/Staff?search=audit-`);
    disabled++;
    if (disabled > 50) break;
  }
  console.log(`Audit staff accounts disabled: ${disabled}`);
  await browser.close();
})().catch(error => { console.error(error.message); process.exit(1); });
