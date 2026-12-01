# GearShare — 5-minute demo video script

Speakers: **Maher** (Client application) and **Mario** (Admin & Reporting application).
Target length: about 5 minutes, roughly 650 spoken words. Each block lists what is on screen, then what to say. Read it naturally; small changes in wording are fine.

## Before recording (10 minutes of preparation)

1. `docker compose up -d`, then confirm all four containers say **healthy** (`docker compose ps`).
2. Open four browser tabs: Client catalogue (http://localhost:5080), Admin dashboard (http://localhost:5081, signed in as Admin), RabbitMQ UI (http://localhost:15673 → Queues), and `docs/ARCHITECTURE.md` on GitHub (the diagram renders there).
3. Sign in on the Client with a demo customer account in a **different browser or a private window**, so both apps are signed in at once.
4. Have one equipment item with stock and a clear name (for example "Canon EOS R6").
5. Record after 7 AM and before 11 PM Lebanon time, so the pickup step works for a rental that starts today.
6. Keep a PowerShell window open in the project folder for the offline test.

---

## 0:00 – 0:30 · Introduction and architecture (Maher)

**Screen:** architecture diagram.

> **Maher:** Hi, I'm Maher, and with Mario we built GearShare, an equipment rental platform. It's two completely separate ASP.NET Core MVC applications: the Client app for customers, which I built, and the Admin and Reporting app for staff, which Mario built. Each app has its own SQL Server database through Entity Framework Core, and the two never call each other or share a database. Everything they exchange goes through RabbitMQ, using message classes from a shared contracts library.

## 0:30 – 1:00 · RabbitMQ setup (Mario)

**Screen:** RabbitMQ UI → Exchanges, then Queues.

> **Mario:** In RabbitMQ we have one topic exchange, `gearshare.events`. Client events use routing keys starting with `client.` and land in the Admin inbox queue. Admin decisions start with `admin.` and go to the Client inbox. Both queues have dead-letter queues for messages that can't be processed. We have seventeen message types in total, six from the Client and eleven from the Admin.

## 1:00 – 2:30 · Full round trip (Maher and Mario)

**Screen:** Client catalogue → equipment details → basket.

> **Maher:** On the Client, a customer browses the catalogue. This catalogue is the Client's own copy, kept in sync by Admin messages. I add the camera to the basket, pick dates and send the inquiry. In the backend, the inquiry and its `RentalInquiryRequested` message are saved in the same database transaction. That's the Outbox pattern. A background service then publishes it with publisher confirms, so even if the app crashed right after saving, the message wouldn't be lost.

**Screen:** stay on the inquiry page; the offer appears by itself.

> **Maher:** The Admin calculates availability and price and sends back an offer. Notice I didn't refresh the page. When our consumer processes the message, SignalR tells my browser to reload the data. I'll accept the offer.

**Screen:** Admin dashboard → the request appears in *Rental activity* without a reload → Review → Approve.

> **Mario:** On the Admin side, the new reservation appears on the dashboard instantly through SignalR. Our consumer is a BackgroundService with manual acknowledgements. It only acknowledges the message after the database transaction commits, and it records each message ID in an Inbox table, so a duplicate delivery is ignored. I'll approve the reservation and set the pickup time. That publishes `RentalBookingConfirmed` back to the Client.

**Screen:** Client → payment step appears → Simulate Successful Payment.

> **Maher:** The customer now has thirty minutes to pay. We use a dummy payment gateway, and the payment result goes to the Admin as a `PaymentResultRecorded` message.

**Screen:** Admin → reservation shows Paid → Record pickup → Rental details → Record return. Client tracker updates.

> **Mario:** Once it's paid, staff can record the pickup and later the return, with damaged quantities if needed. Stock is protected by serializable transactions, so two staff members can't promise the same unit twice. Each step is sent to the Client, and the customer's tracker updates live.

**Screen:** Client bell icon → notification inbox → Mark all as read. Then point to the Request Cancellation button on a booking.

> **Maher:** Every update also lands in the customer's notification inbox, with an unread counter that updates live. Customers can decline an offer, withdraw before approval, or request a cancellation, which staff then approve or reject. Each of those is its own message type.

## 2:30 – 3:30 · What happens when an app is offline (Mario and Maher)

**Screen:** PowerShell: `docker compose stop admin`. Then Client: submit a new inquiry. Then RabbitMQ Queues: `gearshare.admin.inbox` shows 1 message.

> **Mario:** Now the important part: I'm stopping the Admin application completely.
>
> **Maher:** The customer can still submit an inquiry. The message is published and waits safely in the durable Admin queue. You can see it here in RabbitMQ.

**Screen:** `docker compose start admin`. The queue drains to 0 and the offer appears on the Client.

> **Mario:** When I start the Admin again, the consumer picks the message up, the queue empties, and the offer reaches the customer. Nothing was lost. If RabbitMQ itself goes down, the message stays in the SQL Outbox, and our health endpoint reports "Degraded" until the broker is back. Messages that can never be processed, like a corrupted one, go to the dead-letter queue you see here instead of blocking the others. And all of this runs in Docker Compose. Here are the four containers, each with a health check.

**Screen:** RabbitMQ Queues page (point at `gearshare.admin.dead-letter`), then `docker compose ps` showing four healthy containers.

## 3:30 – 4:15 · Management, reports and security (Mario)

**Screen (quick cuts, about 5 s each):** Equipment list → Add equipment form (submit with a negative price to show the validation error) → Categories → Maintenance → Staff accounts. Then Reports → change the date range → Download Excel → open the file.

> **Mario:** The Admin side has full management screens: equipment, categories, maintenance that blocks stock for repairs, and staff accounts. Forms are validated on the client and again on the server. Here, a negative price is rejected. Changing equipment sends an update message, so the Client catalogue stays in sync. Deleting equipment actually deactivates it, so rental history is kept. Admins and Managers also get reports: payments, reservations by status, monthly revenue and the most rented equipment, drawn with Chart.js and exported to Excel. Security is role-based. Staff, for example, can't open reports or manage accounts. Every form has anti-forgery protection.

## 4:15 – 4:45 · AI recommendations (Maher)

**Screen:** Client → AI Gear Guide → type "I'm filming an indoor interview" → results.

> **Maher:** For the external AI integration, we use Google's Gemini API. The customer describes their project, and we send Gemini the request together with our live catalogue, so it can only recommend equipment we actually have. If Gemini is down or rate-limited, the customer gets a friendly message and renting still works normally.

## 4:45 – 5:00 · Wrap-up (Maher)

**Screen:** Admin dashboard, or the diagram again.

> **Maher:** So GearShare covers both apps with their own databases, two-way RabbitMQ messaging with retries and dead-letter queues, the Outbox pattern, live SignalR updates, reports with Excel export, Gemini and a payment flow. It all runs with Docker Compose and has health checks. We also have over two hundred automated tests, plus browser tests for the full scenario. Thank you.

---

## Coverage check: every PDF item and where it appears

Shown = visible on screen; Said = mentioned in the narration; Q&A = covered by the answers below (say it if asked).

| PDF item | Where in the video |
| --- | --- |
| Two apps, separate databases, no direct calls | Shown and said, 0:00 |
| RabbitMQ exchange, queues, routing keys | Shown and said, 0:30 |
| Shared contracts, ≥4 types both directions | Said, 0:00 and 0:30 (17 types) |
| 1 Authentication & roles (Customer / Admin / Staff / Manager) | Shown (two sign-ins); said, 3:30 |
| 2 CRUD | Shown, 3:30 (equipment, categories, maintenance, staff) |
| 3 EF Core + SQL Server per app | Said, 0:00 |
| 4 MVC + service + repository layers | Q&A |
| 5 Publish/consume | Shown, 1:00–2:30 |
| 6 Message contracts | Said, 0:30 and throughout (message names) |
| 7 Manual ack, retry, dead-letter, duplicates | Said, 1:00 and 2:30; dead-letter queue shown |
| 8 BackgroundService consumers | Said, 1:00 |
| 9 SignalR without refresh (admin dashboard + customer) | Shown, 1:00–2:30 |
| 10 Charts, statistics, tables, Excel | Shown, 3:30 |
| 11 Server and client validation, message logging | Shown (negative price), 3:30; logging in Q&A |
| 12 External AI API (Gemini) | Shown, 4:15 |
| 13 Payment, result sent as a message | Shown and said, 1:00–2:30 |
| Bonus: Docker Compose | Shown, 2:30 (`docker compose ps`) |
| Bonus: Outbox pattern | Said, 1:00 and 2:30 |
| Bonus: Health checks + RabbitMQ UI | Shown, 0:30 and 2:30 |
| Bonus: Unit tests for publishers/consumers | Said, 4:45 (238 automated + 22 browser tests) |
| Demo must show a full round trip and an offline app | Shown, 1:00–3:30 |

**Timing tip:** these additions bring the narration to about 5½ minutes. If you run long, shorten the AI section (4:15) to one sentence, and cut the categories and maintenance shots to 2–3 seconds each.

## Questions the examiner may ask (short answers)

| Question | Answer |
| --- | --- |
| Where do you log published, consumed and failed messages? | `OutboxPublisher` logs every publish and every failed attempt with its retry delay. The consumers log every failure, retry and dead-letter decision with the routing key. The logs are visible with `docker compose logs admin` or `docker compose logs client`. |
| Why the Outbox pattern? | Saving to the database and publishing to RabbitMQ are two systems. Writing the message into the same SQL transaction means it's published later even if the app crashes in between. |
| How do you avoid processing a message twice? | Each message has an ID. The consumer stores it in an Inbox table in the same transaction as the business change and skips IDs it has already seen. |
| When is a message dead-lettered? | When it can never succeed: bad JSON, unknown type, wrong routing key, or an impossible state change. Database or network problems are retried instead. On the Client, other errors are retried 10 times and then dead-lettered. |
| Why manual acknowledgements? | With auto-ack, RabbitMQ deletes the message on delivery, so a crash would lose it. We ack only after our transaction commits. |
| Where are the service and repository layers? | Admin: `Services/` (offers, payments, availability…) and `Repositories/` (reporting, dashboard). Client: `Services/` (pricing, cancellation policy, Gemini) and `Repositories/EquipmentCatalogRepository`. |
| How does SignalR know who to notify? | The hubs require authentication. The Client sends events to the specific customer's user ID, and the Admin sends them to all staff. The browser then fetches the data through normal authorised requests. |
| What if the WebSocket drops? | SignalR reconnects automatically, and pages also poll every 10 seconds as a fallback. |
| Why is "delete equipment" a deactivation? | Reservations and rentals reference the equipment, so deleting it would break history. Deactivating hides it from customers and keeps the records. |
