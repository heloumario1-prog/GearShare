## Cinema Edition — new reference direction (November 27, 2026)

The user replaced the pastel mobile reference with a dark cinematic equipment rental website reference. This is a structural redesign rather than a theme tweak.

### Delivered on `feature/maher-uiux-refactor`

- Full-width cinematic Client homepage with a large photographic camera focal point, industrial background `RENT / CREATE / REPEAT` type, small uppercase navigation, overlay left hero copy, scroll anchors and a grounded three-step rental summary.
- Rebuilt Client shared layout with dark header, nav search, signed-in reservation/inquiry links, account/login controls and mobile bottom navigation. The Home view is no longer wrapped in Bootstrap's standard container.
- Featured equipment component now renders real Admin-synchronized listings as a dark photography gallery, with real categories and daily rates. Hero photo is explicitly editorial, not claimed to be rentable stock.
- Replaced equipment catalogue markup with a dark editorial collection masthead, horizontal category chips, large image-led product cards and functional quick-add forms. Reused existing `data-catalog-form`, `data-catalog-results`, `data-catalog-summary` hooks for live browsing.
- Rebuilt product details around a photograph-first gear dossier and integrated live estimate + server-validated quote + authenticated basket actions.
- Created `GearShare.Client/wwwroot/css/cinema-theme.css` as the current design system; `reference-theme.css` remains in the branch for comparison but is no longer loaded.
- Added `GearShare.Client/wwwroot/js/cinema-ui.js` for restrained desktop parallax, a scroll-aware header and reduced-motion support.
- Updated Admin dashboard heading to a dark operational Control Room, and applied `GearShare.Admin/wwwroot/css/cinema-admin.css` to the existing functional sidebar, tables and forms.
- All UTC-to-Lebanon display fixes remain in place. No changes to EF migrations, RabbitMQ contracts, offer/payment/cancellation/pickup/return actions or role restrictions.

### Validation and known caveats

- Source checks confirm the catalog's GET filters and POST basket action, detail GET quote and POST basket action, and their anti-forgery tokens remain.
- JS parses and both new CSS files have balanced rule braces.
- A local .NET build, full test suite, and desktop/mobile browser checks are **still required**. This has not been merged into develop.
- Homepage's cinema-camera photo comes from a free-to-use Unsplash photograph by Levi Stute and requires an internet connection. A dark graphic/text background remains visible if it fails to load; gallery products use actual catalogue images.
- The product detail uses daily pricing only, with an exclusive end date and a preview subject to server confirmation.
- Follow up: real-device checks of long product names, empty catalogue, Identity pages and reservations/returns.
 
## Warm Studio reference experiment — November 27, 2026

The user supplied a premium mobile equipment-rental concept with champagne-beige and peach surfaces, translucent product photography cards and bright yellow actions, and asked to try a GearShare-specific version.

This stage is committed on `feature/maher-uiux-refactor`, without modifying `develop` or `main`.

- `GearShare.Client/wwwroot/css/reference-theme.css`: isolated, reversible warm visual treatment layered after existing styles; responsive catalogue, product-detail, price preview and mobile-specific rules
- `GearShare.Client/Views/Shared/_Layout.cshtml`: new signed-in mobile bottom navigation (Home, Explore, Inquiries, Basket), Account link for guests; theme CSS and estimate script
- `GearShare.Client/Views/Catalog/Index.cshtml`: full-photo category tiles with real product names and **daily prices**, plus existing anti-forgery-protected Add to Basket forms
- `GearShare.Client/Views/Catalog/Details.cshtml`: live daily rental estimate preview beside the retained GET server validation
- `GearShare.Client/wwwroot/js/reference-ui.js`: timezone-safe calendar-day calculation using UTC day numbers, no pricing contract changes
- `GearShare.Client/wwwroot/js/site.js`: ensure redesigned catalogue tiles participate in existing reduced-motion-aware reveals
- Existing `FeaturedEquipmentViewComponent` and original homepage GET search remain the real data source; no invented stock, reviews, hourly/monthly rates or availability

**Verification remaining:** build + test solution locally, inspect real product photo framing, mobile navigation and product prices, manual inquiry and rental form smoke checks. Avoid merging into `develop` until this is reviewed.
 
## Interactive marketplace upgrade — November 27, 2026

Feedback: a restrained theme alone still felt static. The application is ASP.NET Core MVC, but can use progressive enhancement and dynamic server-rendered components.

Implemented on `feature/maher-uiux-refactor`:
- **Data-driven homepage:** `FeaturedEquipmentViewComponent` uses `IEquipmentCatalogService.GetEquipmentAsync`, displaying up to 3 real, active products with catalogue photos, categories and daily rates. No invented listing data.
- **Search-first homepage:** prominent GET search form leads to the existing catalogue route, with no new API or workflow dependency.
- **Progressively enhanced catalogue:** debounce search (330 ms), category chips and async HTML refresh from the existing GET `/Catalog` route; ordinary form submission still works without JavaScript.
- **Subtle animations:** image/card hover, scroll-in reveals using IntersectionObserver; all respect `prefers-reduced-motion`.
- **Admin dashboard refresh:** user-triggered same-origin GET reloads the inventory count, equipment table and stock health sections without navigating, with success/error feedback and Lebanon-local refresh time.
- **Preserved contract:** controllers, EF schema, RabbitMQ workflows, rental forms, authentication rules and UTC-to-Lebanon business timestamp rendering unchanged.

Verification so far: source-level form comparison found no removed catalogue/basket actions or antiforgery tokens; JavaScript parses successfully. **The project still requires a local .NET build, automated tests and browser visual review before merging to develop.**

## Visual direction refresh — November 2026

User feedback: previous teal/navy gradients, oversized motivational copy, fake camera illustration, pill badges and floating cards felt generic and generated.

Implemented a restrained *workwear/editorial* direction:
- Client: warm off-white `#f7f6f3`, near-black `#202329`, cobalt `#3456d1`, subtle copper `#b77646`; text-first wordmark, no glyph emblem.
- Homepage: direct headline, helpful three-step panel and compact benefit rows; no illustrative fake camera, glowing blobs or float overlays.
- Client catalogue, basket and tracking: quieter borders, regular corner radii, legible action hierarchy and nondecorative status labels; existing estimate, forms and lifecycle kept intact.
- Admin: lighter operational sidebar, compact status/stats strip, denser table and actionable shortcuts; same cobalt/neutral palette, semantic green for confirmations.
- Identity account management retains scoped floating-label repair and navigation behavior.
- Existing Lebanon-time display helper and tests untouched by the theme change.

**Verification pending**: local `dotnet build GearShare.slnx`, test suites, browser inspection at 375px / 768px / desktop, account/offer/cancellation/pickup forms. No merge to `develop` until validated.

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
