# Final validation
- Build and run both migrations using the Docker setup guide.
- Create Staff and Manager accounts as Admin. Verify Staff cannot access Reports; Manager can, but cannot manage accounts or perform existing Admin-only actions.
- Submit an inquiry with Admin reservations open; verify toast and table refresh. Test empty list transition, focused form preservation, reconnect and polling.
- Filter reports by UTC dates. Compare accepted USD payment totals against BookingPaymentRecords excluding reconciliation. Open XLSX and compare totals. Verify no-data periods and invalid dates.
- Stop Admin, submit an inquiry, inspect queued message, restart Admin, verify processing and response. Repeat in reverse. Replay duplicate and test dead-letter behavior in a disposable environment.
- Verify Gemini recommendations and dummy payment flow.
- Capture screenshots, finalize message catalogue and prepare 3–5 minute demo.
Known limitations: reporting uses native HTML bar charts rather than Chart.js; accepted payments are not net revenue. Repository extraction covers Client catalogue and Admin reporting, not every controller. Dashboard refresh is best effort and preserves focused forms. No runtime verification performed.
