# GearShare.Contracts — Message schema v1

This project contains only shared wire contracts, enums, JSON conventions and routing constants. GearShare.Client and GearShare.Admin each have their own database and implement their own logic. Neither app references the other's executable project or database.

## Envelope and serialization

All events are serialized as `MessageEnvelope<TPayload>` using `System.Text.Json` with `MessagingJson.CreateOptions()`. **Every consumer MUST deserialize inbound envelopes with `MessagingJson.DeserializeEnvelope<TPayload>(...)`** (string or UTF-8 bytes); do not use `JsonSerializer.Deserialize<MessageEnvelope<TPayload>>` directly, because the generic payload and item-list element null checks are then bypassed.

- JSON properties: camelCase and case-sensitive. Enum values: PascalCase strings; numeric enum values forbidden.
- Deserialization is strict: missing non-optional constructor parameters are rejected, quoted numeric values are rejected, and explicit null for non-nullable DTO properties/parameters is rejected. Optional constructor parameters have `= null` defaults. A nullable property does not automatically mean an omitted constructor argument is optional.
- `payload: null` and a `null` root envelope MUST be rejected with `JsonException`. The shared `DeserializeEnvelope<TPayload>` path explicitly checks this because generic `Payload` nullability is not fully covered by `RespectNullableAnnotations`.
- Item lists MUST be present, non-null arrays with **no null entries**. The shared deserialization helper enforces this for `RentalInquiryRequested.Items`, `RentalOfferPrepared.OfferedItems`, `RentalOfferPrepared.MissingItems`, `RentalInquiryRejected.MissingItems`, and `RentalBookingConfirmed.ConfirmedItems`. Do not process such a message if validation fails.
- In particular, omitted `PaymentResultRecorded.Outcome` MUST fail deserialization; never interpret a default enum value as a successful payment. Deserialization validates JSON shape and types; business rules such as positive quantities, sums, deadlines, and non-empty identifiers still require explicit validation by each consumer.
- `messageId` (Guid): unique stable message identifier; reuse across retries.
- `correlationId` (Guid): common trace identifier for one business workflow, typically InquiryId or SyncRequestId; never empty.
- `schemaVersion`: integer 1.
- `occurredAtUtc`: ISO-8601 UTC timestamp (`DateTimeOffset`). Producer and consumer validate the offset is UTC.
- `messageType`: stable `MessageTypes` value.
- `payload`: event-specific structure defined by records in `Events/`.
- `DateOnly`: ISO calendar date `yyyy-MM-dd`. Periods include start and exclude end; end must be greater than start.
- Monetary values: JSON decimal numbers, currency `USD` in v1.
- GUIDs: JSON strings.

Example:

```json
{
  "messageId": "eb7746b0-8f7f-4b12-b398-555c552dfcb7",
  "correlationId": "4ebc6341-aafc-4452-9471-439136f7b28b",
  "schemaVersion": 1,
  "occurredAtUtc": "2026-11-21T10:00:00Z",
  "messageType": "CatalogSyncRequested",
  "payload": { "syncRequestId": "4ebc6341-aafc-4452-9471-439136f7b28b" }
}
```

## RabbitMQ

- Exchange: `gearshare.events` (durable topic).
- Bind durable `gearshare.admin.inbox` to `client.#` and durable `gearshare.client.inbox` to `admin.#`.
- Dead-letter exchange: `gearshare.dead-letter` (durable direct). Admin inbox uses dead-letter routing key `admin`; Client inbox uses `client`. Dead-letter queues are `gearshare.admin.dead-letter` and `gearshare.client.dead-letter`.
- Publish persistent messages with publisher confirms and mandatory routing. Consume with manual acknowledgements and idempotent Inbox processing. Retry transient errors; dead-letter poison messages.
- `MessageType` must agree with the published routing key and payload type. Verify schema version and required fields before processing.

## Catalogue synchronization

- Admin owns equipment and category IDs. Client mirrors these IDs and does not edit the authoritative catalogue.
- `CatalogSyncRequested` identifies a sync batch with `SyncRequestId`.
- Admin publishes category upserts first, then equipment upserts, including inactive records, then `CatalogSyncCompleted`.
- `CatalogSyncCompleted.CategoryCount` and `.EquipmentCount` count **distinct entity IDs emitted for that SyncRequestId**, including inactive records. Repeated delivery must not inflate counts.
- Client tracks IDs received per sync, can receive completion before earlier messages, and marks complete only after receiving at least the expected distinct IDs of each type. Old entity revisions must not overwrite newer data. An equipment event preceding its category is deferred/retried, not filled with an invented category.
- `Revision` must be positive, strictly increasing per equipment/category for changes. `UpdatedAtUtc` is UTC. For ordinary updates, `SyncRequestId` is null.
- Shared limits: category description <= 1000 characters; image URL <= 2048 characters. Equipment AND categories must be deactivated by setting `IsActive = false` and publishing an upsert with a **higher Revision**, not hard-deleted after they have been synchronized. Inactive items disappear from browsing but remain for booking history. Client ignores stale revisions.

## Inquiry, offer and booking

1. Client sends `RentalInquiryRequested` with at least one unique equipment item and a positive quantity per item. `CustomerPhone` is optional: it may be omitted or null.
2. Admin checks its supplier adapter and stock. If none is available, send `RentalInquiryRejected`. Otherwise return `RentalOfferPrepared`: offered quantities, missing quantities, supplier-checked daily rates, line totals, currency and an Admin-generated expiry (15 minutes). Partial offers are allowed.
3. Client accepts **the exact `OfferId`** with `RentalOfferAccepted`, not modified line items. Admin uses its own clock to enforce expiry and rechecks availability before reserving quantities.
4. Admin either rejects with `RentalBookingRejected` or atomically reserves stock and sends `RentalBookingConfirmed` with BookingId, total, currency, PaymentDueAtUtc (30 minutes from confirmation), initial `Revision` and `ConfirmedItems` (EquipmentId, Quantity, DailyRate, LineTotal). **ConfirmedItems must be an immutable snapshot of the exact accepted offer's offered lines**, preserving quantities and daily rates. Do not reprice from the current catalogue. Confirmed Total equals the sum of confirmed line totals and matches the accepted offer. Initial booking status is `AwaitingPayment`. If supplier/stock rechecks cannot honor the exact offer, reject the booking rather than silently changing quantities or prices.
5. Payment processing and the payment-expiry worker must **compete atomically for the single transition out of `AwaitingPayment`** under a database transaction with concurrency protection (e.g. conditional update or rowversion). Check Admin's UTC clock and PaymentDueAtUtc inside that transition: successful payment applied before the deadline => `Paid`; failed payment => `Cancelled`; unpaid timeout => `Expired`. Cancellation/expiry release stock exactly once. Only one transition can win. A successful payment arriving late or after the booking is closed **must never reopen it**; preserve the closed status and record a reconciliation/refund case. Never report a new Paid status for it.
6. Admin validates `PaymentResultRecorded` booking amount and currency against the immutable confirmed booking, and deduplicates by `(BookingId, PaymentAttemptId)`. Its stable `MessageId` additionally supports transport-level Inbox deduplication. A duplicate payment attempt must not trigger another state transition or stock change.
7. `RentalCancellationRequested` can be declined via `RentalCancellationRejected`. Accepted cancellation emits `BookingStatusChanged` with `Cancelled` and an increasing revision.
8. `BookingStatusChanged` and `RentalStatusChanged` revisions must rise monotonically **within their own respective streams**. A Client must ignore stale status revisions. Rental statuses: NotPickedUp, PickedUp, PartiallyReturned, Returned.

## Implementation responsibilities (not part of this project)

Admin owns supplier adapters, stock availability, offer creation, reservation confirmation, deadlines, reconciliation, and authoritative booking status. Client owns customer authentication, browsing, inquiry/offer UX, dummy payment initiation, and local read models. Each app owns its Outbox and Inbox transaction boundaries and error handling.

## Contract regression tests

`GearShare.Contracts.Tests` is a standalone .NET 10 xUnit project intentionally not added to `GearShare.slnx`; run it explicitly:

```powershell
dotnet test GearShare.Contracts.Tests/GearShare.Contracts.Tests.csproj
```

Tests cover missing payment outcomes, quoted decimal amounts, omitted required booking confirmation fields, numeric enum rejection, omitted optional customer phone, null payloads (string and UTF-8 paths), and null list entries in inquiry, offer, and confirmed-booking messages.
