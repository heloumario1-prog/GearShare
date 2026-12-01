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

## 2:30 – 3:30 · What happens when an app is offline (Mario and Maher)

**Screen:** PowerShell: `docker compose stop admin`. Then Client: submit a new inquiry. Then RabbitMQ Queues: `gearshare.admin.inbox` shows 1 message.

> **Mario:** Now the important part: I'm stopping the Admin application completely.
>
> **Maher:** The customer can still submit an inquiry. The message is published and waits safely in the durable Admin queue. You can see it here in RabbitMQ.

**Screen:** `docker compose start admin`. The queue drains to 0 and the offer appears on the Client.

> **Mario:** When I start the Admin again, the consumer picks the message up, the queue empties, and the offer reaches the customer. Nothing was lost. If RabbitMQ itself goes down, the message stays in the SQL Outbox, and our health endpoint reports "Degraded" until the broker is back.

## 3:30 – 4:15 · Reports and security (Mario)

**Screen:** Admin → Reports → change the date range → Download Excel → open the file.

> **Mario:** Admins and Managers get operations reports: accepted payments, reservations by status, monthly revenue and the most rented equipment. The charts use Chart.js, served locally, and the same figures export to Excel. Security is role-based. Admin, Manager and Staff have different permissions. Staff, for example, can't open reports or manage accounts. Every form has anti-forgery protection, and each app has its own authentication cookie.

## 4:15 – 4:45 · AI recommendations (Maher)

**Screen:** Client → AI Gear Guide → type "I'm filming an indoor interview" → results.

> **Maher:** For the external AI integration, we use Google's Gemini API. The customer describes their project, and we send Gemini the request together with our live catalogue, so it can only recommend equipment we actually have. If Gemini is down or rate-limited, the customer gets a friendly message and renting still works normally.

## 4:45 – 5:00 · Wrap-up (Maher)

**Screen:** Admin dashboard, or the diagram again.

> **Maher:** So GearShare covers both apps with their own databases, two-way RabbitMQ messaging with retries and dead-letter queues, the Outbox pattern, live SignalR updates, reports with Excel export, Gemini and a payment flow. It all runs with Docker Compose and has health checks. We also have over two hundred automated tests, plus browser tests for the full scenario. Thank you.

---

## Questions the examiner may ask (short answers)

| Question | Answer |
| --- | --- |
| Why the Outbox pattern? | Saving to the database and publishing to RabbitMQ are two systems. Writing the message into the same SQL transaction means it's published later even if the app crashes in between. |
| How do you avoid processing a message twice? | Each message has an ID. The consumer stores it in an Inbox table in the same transaction as the business change and skips IDs it has already seen. |
| When is a message dead-lettered? | When it can never succeed: bad JSON, unknown type, wrong routing key, or an impossible state change. Database or network problems are retried instead. On the Client, other errors are retried 10 times and then dead-lettered. |
| Why manual acknowledgements? | With auto-ack, RabbitMQ deletes the message on delivery, so a crash would lose it. We ack only after our transaction commits. |
| Where are the service and repository layers? | Admin: `Services/` (offers, payments, availability…) and `Repositories/` (reporting, dashboard). Client: `Services/` (pricing, cancellation policy, Gemini) and `Repositories/EquipmentCatalogRepository`. |
| How does SignalR know who to notify? | The hubs require authentication. The Client sends events to the specific customer's user ID, and the Admin sends them to all staff. The browser then fetches the data through normal authorised requests. |
| What if the WebSocket drops? | SignalR reconnects automatically, and pages also poll every 10 seconds as a fallback. |
| Why is "delete equipment" a deactivation? | Reservations and rentals reference the equipment, so deleting it would break history. Deactivating hides it from customers and keeps the records. |
