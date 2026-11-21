# GearShare.Contracts — Message schema v1

This project contains only shared wire contracts, enums, JSON conventions and routing constants. GearShare.Client and GearShare.Admin each have their own database and implement their own logic. Neither app references the other's executable project or database.

## Envelope and serialization

All events are serialized as `MessageEnvelope<TPayload>` using `System.Text.Json` with `MessagingJson.CreateOptions()`.

- JSON properties: camelCase. Enum values: PascalCase strings; numeric enum values forbidden.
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
- Shared limits: category description <= 1000 characters; image URL <= 2048 characters. Inactive equipment disappears from browsing but remains for reservation history. After initial synchronization, avoid hard-deleting mirrored equipment without an agreed tombstone/removal message.

## Inquiry, offer and booking

1. Client sends `RentalInquiryRequested` with at least one unique equipment item and a positive quantity per item.
2. Admin checks its supplier adapter and stock. If none is available, send `RentalInquiryRejected`. Otherwise return `RentalOfferPrepared`: offered quantities, missing quantities, supplier-checked daily rates, line totals, currency and an Admin-generated expiry (15 minutes). Partial offers are allowed.
3. Client accepts **the exact `OfferId`** with `RentalOfferAccepted`, not modified line items. Admin uses its own clock to enforce expiry and rechecks availability before reserving quantities.
4. Admin either rejects with `RentalBookingRejected` or reserves stock and sends `RentalBookingConfirmed` with BookingId, total, currency, PaymentDueAtUtc (30 minutes from confirmation) and initial `Revision`. Initial booking status is `AwaitingPayment`.
5. Successful payment before Admin's deadline => `Paid`. Failed payment => `Cancelled`; unpaid timeout => `Expired`; those closed states release stock. Late successful payment does NOT reopen a closed booking and must be flagged for reconciliation/refund.
6. `PaymentResultRecorded` validates booking amount and currency, and Admin deduplicates by `(BookingId, PaymentAttemptId)`. Its stable `MessageId` additionally supports transport-level Inbox deduplication.
7. `RentalCancellationRequested` can be declined via `RentalCancellationRejected`. Accepted cancellation emits `BookingStatusChanged` with `Cancelled` and an increasing revision.
8. `BookingStatusChanged` and `RentalStatusChanged` revisions must rise monotonically **within their own respective streams**. A Client must ignore stale status revisions. Rental statuses: NotPickedUp, PickedUp, PartiallyReturned, Returned.

## Implementation responsibilities (not part of this project)

Admin owns supplier adapters, stock availability, offer creation, reservation confirmation, deadlines, reconciliation, and authoritative booking status. Client owns customer authentication, browsing, inquiry/offer UX, dummy payment initiation, and local read models. Each app owns its Outbox and Inbox transaction boundaries and error handling.
