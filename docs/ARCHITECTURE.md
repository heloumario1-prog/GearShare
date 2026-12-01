# GearShare — Architecture, Message Catalogue and Demo Scenario

GearShare is an equipment rental platform (PDF Option 1: online service and back-office system). Two independent ASP.NET Core MVC applications each own their database and talk to each other **only** through RabbitMQ messages defined in a shared contracts library.

## Architecture diagram

```mermaid
flowchart LR
    subgraph ClientSide["Client application (customers) · :5080"]
        CB[Browser<br/>Razor views + signalr.min.js]
        CM["MVC controllers<br/>Catalog, RentalBasket, RentalOffers,<br/>DummyPayments, RentalCancellations,<br/>Notifications, AiRecommendations"]
        CS["Services + repository<br/>pricing, cancellation policy, Gemini,<br/>EquipmentCatalogRepository"]
        CH[["RentalNotificationHub<br/>/hubs/rentals"]]
        CO[(Client SQL Outbox)]
        CI["CatalogInboxConsumer<br/>(BackgroundService) + 7 inbox processors"]
        CD[("GearShareClient DB<br/>Identity · catalogue copy · inquiries ·<br/>offers · bookings · Inbox/Outbox")]
        CB <--> CM --> CS --> CD
        CS --> CO
        CI --> CD
        CI --> CH --> CB
    end

    subgraph Broker["RabbitMQ · :5673 / UI :15673"]
        EX{{"gearshare.events<br/>(topic exchange)"}}
        QA[["gearshare.admin.inbox<br/>binding client.#"]]
        QC[["gearshare.client.inbox<br/>binding admin.#"]]
        DLX{{"gearshare.dead-letter<br/>(direct)"}}
        DQA[["gearshare.admin.dead-letter"]]
        DQC[["gearshare.client.dead-letter"]]
        EX --> QA
        EX --> QC
        QA -. rejected .-> DLX
        QC -. rejected .-> DLX
        DLX --> DQA
        DLX --> DQC
    end

    subgraph AdminSide["Admin & Reporting application (staff) · :5081"]
        AB[Browser<br/>Razor views + Chart.js + signalr.min.js]
        AM["MVC controllers<br/>Equipment, Categories, Maintenance,<br/>Reservations, Rentals, Staff, Reports, Notifications"]
        AS["Services + repositories<br/>offers, availability, payments, withdrawal,<br/>ReportingRepository, DashboardRepository"]
        AH[["StaffNotificationHub<br/>/hubs/staff-notifications"]]
        AO[(Admin SQL Outbox)]
        AI["AdminInboxConsumer<br/>(BackgroundService) + AdminInboxProcessor"]
        AD[("GearShareAdmin DB<br/>Identity · equipment · reservations ·<br/>rentals · payments · Inbox/Outbox")]
        AB <--> AM --> AS --> AD
        AS --> AO
        AI --> AD
        AI --> AH --> AB
    end

    CO -- "OutboxPublisher<br/>(confirms, backoff)" --> EX
    AO -- "OutboxPublisher<br/>(confirms, backoff)" --> EX
    QA --> AI
    QC --> CI
    CS -. HTTPS .-> G[(Google Gemini API)]
```

Key points to explain in the demo:

- **No shared database, no HTTP between the apps.** Each app has its own connection string and SQL Server database. The only outbound HTTP call is from the Client to Google Gemini.
- **Outbox pattern.** A business change and its outgoing message are saved in the same SQL transaction. `OutboxPublisher` (a BackgroundService) publishes with publisher confirms and `mandatory: true`, and retries with exponential backoff capped at 5 minutes. If the app crashes right after saving, nothing is lost.
- **Inbox pattern and duplicates.** Every consumed message id is recorded in the receiver's database in the same transaction as its effect, so a redelivered message has no second effect.
- **Manual acknowledgements.** `autoAck: false`, prefetch 1. The consumer acks only after the SQL transaction commits.
- **Retry and dead-lettering.** Invalid messages (bad JSON, wrong routing key or schema, impossible state) go straight to the dead-letter queue. Infrastructure failures (database or network) are requeued until they succeed. Other failures are retried up to 10 times on the Client, then dead-lettered (`ClientInboxRetryPolicy`). The Admin side uses `InboxFailurePolicy`.
- **SignalR.** After a consumer commits, it pushes a small "something changed" event to the owning user (customer) or to staff. Browsers then fetch the fresh, authorised data. Every page also polls every 10 s as a fallback, so nothing is lost if a WebSocket drops.
- **Health.** `/health` on each app checks its database (Unhealthy if unreachable) and its RabbitMQ connection (Degraded if down, because the Outbox holds messages). Docker Compose uses it as the container healthcheck.

## Message catalogue

All messages use the shared `MessageEnvelope` (messageId, correlationId, schemaVersion 1, messageType, occurredAtUtc, payload) from `GearShare.Contracts`. **Exchange for every message: `gearshare.events` (topic).**

### Client → Admin (queue `gearshare.admin.inbox`, binding `client.#`, DLQ `gearshare.admin.dead-letter`)

| Message | Routing key | Sent when | Admin effect |
| --- | --- | --- | --- |
| `CatalogSyncRequested` | `client.catalog.sync-requested` | Full catalogue resync requested (development trigger) | Publishes every category and equipment item, then `CatalogSyncCompleted` |
| `RentalInquiryRequested` | `client.rental.inquiry-requested` | Customer submits the basket | Checks availability and prices; replies with `RentalOfferPrepared` or `RentalInquiryRejected` |
| `RentalOfferAccepted` | `client.rental.offer-accepted` | Customer accepts the offer | Creates a `Requested` reservation for staff review |
| `RentalReservationWithdrawalRequested` | `client.rental.reservation-withdraw-requested` | Customer withdraws before approval | Cancels the requested reservation; replies with `RentalReservationWithdrawalResolved` |
| `PaymentResultRecorded` | `client.payment.result-recorded` | Dummy payment succeeds or fails | Records the payment and marks the booking Paid (or flags it for reconciliation) |
| `RentalCancellationRequested` | `client.rental.cancel-requested` | Customer asks to cancel a confirmed booking | Shown to staff for approval or rejection |

### Admin → Client (queue `gearshare.client.inbox`, binding `admin.#`, DLQ `gearshare.client.dead-letter`)

| Message | Routing key | Sent when | Client effect |
| --- | --- | --- | --- |
| `CategoryUpserted` | `admin.catalog.category-upserted` | Category created, edited or deactivated | Updates the local catalogue copy (revision-checked) |
| `EquipmentUpserted` | `admin.catalog.equipment-upserted` | Equipment created, edited or deactivated | Updates the local catalogue copy (revision-checked) |
| `CatalogSyncCompleted` | `admin.catalog.sync-completed` | End of a full sync | Verifies the batch counts |
| `RentalOfferPrepared` | `admin.rental.offer-prepared` | Offer calculated for an inquiry | Shows the offer (15-minute lifetime) live |
| `RentalInquiryRejected` | `admin.rental.inquiry-rejected` | Nothing can be offered | Shows the rejection reason |
| `RentalBookingConfirmed` | `admin.rental.booking-confirmed` | Staff approve the reservation | Creates the booking and opens the 30-minute payment window |
| `RentalBookingRejected` | `admin.rental.booking-rejected` | Staff reject the reservation | Shows the reason |
| `BookingStatusChanged` | `admin.rental.booking-status-changed` | Paid, cancelled or expired | Updates the booking status |
| `RentalCancellationRejected` | `admin.rental.cancel-rejected` | Staff reject a cancellation request | Shows the reason; the booking stays active |
| `RentalReservationWithdrawalResolved` | `admin.rental.reservation-withdraw-resolved` | Withdrawal processed | Marks the inquiry Withdrawn, or explains why it was too late |
| `RentalStatusChanged` | `admin.rental.status-changed` | Pickup, partial return, return | Updates rental tracking |

Totals: 17 message types (6 Client → Admin, 11 Admin → Client). The PDF asks for at least 4 types covering both directions.

## Screenshots

| Client | Admin & Reporting |
| --- | --- |
| ![Home](screenshots/01-client-home.png) | ![Dashboard with live rental activity](screenshots/07-admin-dashboard.png) |
| ![Catalogue](screenshots/02-client-catalogue.png) | ![Reservations](screenshots/08-admin-reservations.png) |
| ![Equipment details](screenshots/03-client-equipment-details.png) | ![Reservation review](screenshots/09-admin-reservation-review.png) |
| ![Basket and inquiry form](screenshots/04-client-basket.png) | ![Reports with charts and Excel export](screenshots/10-admin-reports.png) |
| ![Offer shown live](screenshots/05-client-live-offer.png) | ![Basket on a phone](screenshots/11-client-basket-mobile.png) |
| ![Notification inbox](screenshots/06-client-notifications.png) | |

## Setup and migrations (summary)

Full instructions: [DOCKER_SETUP.md](DOCKER_SETUP.md).

```powershell
copy .env.example .env      # then fill in passwords, admin seed account, optional GEMINI_API_KEY
docker compose up -d sqlserver rabbitmq
./scripts/Initialize-DockerDatabases.ps1   # applies EF Core migrations to both databases
docker compose up -d --build
```

- Client: http://localhost:5080 · Admin: http://localhost:5081 · RabbitMQ UI: http://localhost:15673
- To apply migrations manually: `dotnet ef database update --project GearShare.Client` and `dotnet ef database update --project GearShare.Admin` (each app's `ConnectionStrings:DefaultConnection` must point at its own database).
- `docker compose down` keeps all named volumes (data and keys). Never use `-v` unless you intend to wipe data.

## Testing

| Suite | Command | What it covers |
| --- | --- | --- |
| Unit and integration | `dotnet test GearShare.slnx` | Contracts, Client inbox and policy rules, Admin SQL-backed stock/concurrency tests, HTTP authorization, reports, dashboard |
| Browser end-to-end (development repository) | `cd e2e; npm install; npx playwright install chromium; npm test` | Full lifecycle across both apps, live SignalR updates, notifications, cancellation, RabbitMQ outages, security and Gemini |

## Demonstration scenario (about 5 minutes)

1. **Architecture (30 s).** Show this diagram and the RabbitMQ UI: one topic exchange, two inbox queues, two dead-letter queues.
2. **Catalogue sync (30 s).** In Admin, edit an equipment price; refresh the Client catalogue; the new price is there.
3. **Round trip (2 min).** Client: add to basket, submit an inquiry; the offer appears without reload. Accept. Admin dashboard: the request appears in *Rental activity* without reload. Approve. Client: pay with the dummy gateway. Admin: record pickup, then the return; the Client tracker updates live.
4. **Offline app (1 min).** `docker compose stop admin`. Submit a new inquiry in the Client and show the message waiting in `gearshare.admin.inbox` in the RabbitMQ UI. `docker compose start admin`. The queue drains and the offer appears for the customer.
5. **Reports and AI (1 min).** Admin Reports: charts, date filter, Excel download. Client AI Gear Guide: ask for a camera for an interview.

## Known limitations

- Reports group by UTC day; the rest of the app shows Lebanon time.
- Admin notification links open the Reservations list, not the specific reservation.
- The Client inbox retry counter is kept in memory, so it restarts at zero when the Client app restarts.
- Containers run in `Development` (needed for the dummy payment gateway). A real deployment would run in `Production` behind HTTPS with an email sender.
- Client sign-in has no lockout, and account confirmation uses Identity's on-screen link (no email sender).
