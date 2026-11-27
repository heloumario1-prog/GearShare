# GearShare UI/UX refactor roadmap

Working branch: `feature/maher-uiux-refactor` (branched from `develop` after Client/Admin integration).

## Guiding principles
- Preserve all existing ASP.NET Core route names, model bindings, POST actions, validation summaries, anti-forgery tokens, role restrictions, and event contracts.
- One recognizable GearShare visual language across Client and Admin: navy, teal, light surfaces, clear status colors, restrained shadows and responsive grids.
- Accessible headings, labels, focus indicators, keyboard navigation, contrast and reduced-motion support.
- Mobile-first layout; no external UI libraries or network fonts required.
- Never change rental-policy, payment, inventory, messaging or database semantics as part of a visual change.

## Milestone 1 — Foundations (implemented)
- Client responsive navigation, footer and site-wide design tokens.
- Home landing page with real catalogue/inquiry links.
- Catalogue discovery cards, search/category filtering and basket actions.
- Basket and inquiry layout preserving all submit fields.
- Admin visual polish: sidebar, workspace, tables, form controls and status badges.

## Milestone 2 — Client rental lifecycle (in progress)
- [x] Catalogue item detail and rental estimate presentation (no invented real-time availability).
- [x] Inquiry history cards and high-level lifecycle progress; existing offer actions and detailed status sections preserved.
- [x] Reservation overview layout and summary; [ ] further refinement of cancellation/withdrawal/decline action hierarchy within inquiry details.
- [ ] Refine all empty, loading, success, rejection and expired states consistently.
- [x] Date-aware basket estimate: daily subtotal, rental-day count and live total; warn about unsaved quantity edits.
- [x] Identity Manage Account visual refresh via scoped CSS (Identity pages remain built-in, no PageModel changes).
- Payment simulator visibly identified as development-only.

## Milestone 3 — Admin workflows (in progress)
- [x] Dashboard action priorities and inventory snapshot hierarchy.
- [x] Standardize displayed Admin reservation/rental timestamps to Lebanon time using a DST-aware formatter; retain UTC storage.
- [x] Update payment-page expectations and add winter/summer/SQL Server UTC-kind regression tests.
- Inventory/categories/maintenance form and table consistency.
- Reservations approval, payment deadlines, cancellation decisions, pickup and return screens.
- Accessible role-specific actions; avoid implying Staff can approve Admin-only cancellation decisions.

## Verification gate for each milestone
1. `dotnet build GearShare.slnx`
2. `dotnet test GearShare.Admin.Tests/GearShare.Admin.Tests.csproj`
3. `dotnet test GearShare.Client.Tests/GearShare.Client.Tests.csproj`
4. `dotnet test GearShare.Contracts.Tests/GearShare.Contracts.Tests.csproj`
5. Manual checks at desktop + mobile widths, keyboard-only navigation and screen-reader labels.
6. Live smoke tests: catalogue search, basket add/update/remove, inquiry submit, offer accept/decline, admin approval, payment, withdrawal, cancellation, pickup/return.

## Known non-visual follow-up
- Verify exact scheduled pickup-time enforcement in the Admin pickup handler separately from the UI work.
- Live partial-return integration smoke test has not yet been completed. Automated Admin tests cover partial/full returns.

Keep all UI changes on `feature/maher-uiux-refactor` until their verification gates pass; do not merge unverified UI changes into `develop`.
