# Client cancellation consistency patch for Maher

Admin sends `RentalCancellationRejected` when a pending request is resolved by booking expiration or failed payment, followed by `BookingStatusChanged` for the terminal status. RabbitMQ can deliver these events in either order.

## Change

In `RentalCancellationInboxProcessor.ProcessAsync`, when handling the rejection, always persist `RejectedAtUtc` and `RejectionReason`, even when the current booking status is `Cancelled` or `Expired`. Keep the existing revisioned booking status unchanged. Remove the early terminal-status branch that logs and ignores this rejection. A duplicate equivalent rejection remains idempotent, while a different reason for an already rejected request remains a conflict.

In `Views/RentalBasket/Details.cshtml`, display the terminal booking status before the cancellation-request result. When the booking is `Expired`, show “Booking expired” and explain that the pending cancellation request was closed because payment expired. When the booking is `Cancelled` with a cancellation rejection timestamp and terminal status reason `Payment failed.`, show “Payment failed” and the cancellation request’s resolved reason. Show “Cancellation approved” only when `Cancelled` has no rejection timestamp. This prevents the rejection event from being rendered as an approval.

## Regression tests

Add Client SQL integration tests using the existing disposable SQL pattern for both delivery orders:

1. Apply `RentalCancellationRejected`, then `BookingStatusChanged(Expired)`. Assert the booking remains Expired and the request has rejection fields.
2. Apply `BookingStatusChanged(Expired)`, then `RentalCancellationRejected`. Assert the same persisted state.
3. Render rental details for both orders and assert the page reports expiration and does not report cancellation approval or an active pending request.
4. Repeat the two orders for `Cancelled` after payment failure and verify the cancellation request is resolved while the booking remains Cancelled.

The change should not emit a refund or reopen a terminal booking.
