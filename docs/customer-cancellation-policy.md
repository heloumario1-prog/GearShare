# GearShare — Cancellation, decline and withdrawal policy (2026-11-25)

## Rules
- An **unaccepted** offer can be declined by its owner in Client. No Admin reservation or stock hold exists, so only the Client inquiry is marked `OfferDeclined`.
- After the customer **accepts** an offer, but **before Admin approval**, they can request withdrawal. Client shows `WithdrawalPending` until Admin acknowledges it; Client must not assume approval was prevented.
- Admin responds with `RentalReservationWithdrawalResolved`. Success marks the Client inquiry `Withdrawn` and cancels an Admin `Requested` reservation if present. A durable `RentalOffer.WithdrawnAtUtc` marker prevents delayed `RentalOfferAccepted` from creating a reservation.
- If Admin already approved the reservation, withdrawal is rejected and the customer can submit a normal confirmed-booking cancellation request. The Client can receive booking confirmation and withdrawal denial in either order.
- After approval, the deadline is the earlier of **confirmation + 24 hours** for a rental lasting 2+ days, **confirmation + 12 hours** for a 1-day rental, and **scheduled pickup**. Deadline is exclusive; the customer must request cancellation *before* it.
- After pickup, booking expiry or a terminal booking cancellation, no further self-service cancellation is allowed.
- The Admin remains authoritative for approval/rejection of post-confirmation cancellation. No refunds are automated.

## RabbitMQ
- Client → Admin: `RentalReservationWithdrawalRequested(InquiryId, OfferId)`, routing key `client.rental.reservation-withdraw-requested`.
- Admin → Client: `RentalReservationWithdrawalResolved(InquiryId, OfferId, Withdrawn, Reason)`, routing key `admin.rental.reservation-withdraw-resolved`.
- Both use the existing schema v1 `MessageEnvelope`, Inbox/Outbox, durable queues and idempotent processing.
- Admin offer and reservation changes happen atomically with the Inbox record and response Outbox message.

## Required migration
- New Admin EF migration `20261125140000_AddOfferWithdrawal` adds nullable `RentalOffers.WithdrawnAtUtc`.
- Do not run the new application code against an Admin database until the migration has been applied.
- No new Client tables or migrations are required.

## Local verification (on a non-production development DB)
1. On the feature/integration branch, build the full solution.
2. Run Contracts, Client and Admin test projects. The Client database-backed tests require `GEARSHARE_TEST_SQLSERVER_CONNECTION` set privately to a test SQL instance with create/drop database rights. The Admin test fixture creates its own disposable database.
3. Run `dotnet ef database update --project GearShare.Admin --startup-project GearShare.Admin` while Admin is stopped.
4. Restart both apps. Verify distinct Client/Admin authentication cookies and RabbitMQ connections.
5. Receive an offer and click **Decline Offer**; verify `OfferDeclined` and no Admin reservation.
6. On a new inquiry, accept the offer then click **Withdraw Request Before Admin Approval**; verify Admin response and a cancelled/absent reservation. Replay the request and verify no re-created reservation.
7. On a separate new inquiry, allow Admin approval to win and verify that Client retains `BookingConfirmed` even if its withdrawal result arrives first.
8. Verify 24h for 2+ rental days, 12h for one day, exact boundary exclusion and earlier scheduled pickup. Verify pickup/terminal states disallow requests.
9. Repeat existing successful payment, partial return, full return, duplicate delivery and RabbitMQ-recovery tests.

## Notes
- Withdrawal does not bypass Admin authorization or confirmed-booking cancellation.
- The current policy is based on time since confirmation; it intentionally replaces the old `pickup - 24h` rule.
- Review/test before merging into `develop`; the branch also brings forward the previously merged Client cancellation-race fix.
