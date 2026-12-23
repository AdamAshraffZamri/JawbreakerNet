# NexScholar.Web prototype: plan (revised)

Branch: `wildan-part`. Source of truth: team SRS, SDD and Q&A (Report doc).

## Purpose

A clickable prototype that gives an overview of the whole system: all six modules (M1 to M6) and all four roles, running on seeded sample data. It is for demos and for agreeing on screens and rules before the real build with SQL Server.

## Constraints

- **C# only.** ASP.NET Core MVC on .NET 10 (`global.json` pins SDK 10) with Razor views. All logic runs on the server, and no custom JavaScript is written.
  - The seat hold page shows the time left and refreshes itself with an HTML refresh tag.
  - The queue page refreshes every 5 seconds the same way.
- **Bootstrap 5 only for the UI.** It is bundled in `wwwroot/lib`, with no CDN and no custom CSS. Dashboard charts are Bootstrap progress bars, cards and tables.
- **One C# package:** QRCoder, which draws the QR ticket image on the server.
- **No database.** `MockDataStore` holds everything in memory. It is seeded at start-up and reset when the app restarts or from the Demo console.
  - Entities in `Models/Entities.cs` mirror the SDD 4.2 tables, so a DbContext can replace the store later.
  - All changes go through one lock, so two people can never take the same last seat.

## What each role sees

| Role | Screens |
|---|---|
| Participant | Workshop list (search, trainer, free/paid, open only), workshop details with the right button, seat hold with time left and Pay Now, queue rules, My Bookings with next step, queue number, leave queue, refund status, QR ticket, materials, feedback, certificate (print to PDF) |
| Organiser | Dashboard, my workshops, create/edit (draft or publish, assign trainer), workshop dashboard (confirmed, holds, queue, payments, check-ins), close registration, cancel with reason, QR check-in, payments report for own workshops |
| Trainer | Assigned workshops, upload materials (file checked, not stored), anonymous feedback summary |
| Administrator | Dashboard with cross-event review and ratings, user management, webhook log, refunds (retry failed), financial report, Demo console |
| Public | Certificate verification |

## QR check-in

- The participant's ticket page shows a QR code. The QR holds the check-in link `/checkin/scan/{ticket code}`.
- The organiser scans it with their phone's normal camera. The link opens NexScholar, where the organiser is logged in, and records attendance once.
- Scanning the same code again shows the first check-in time.
- A wrong code, or a ticket for someone else's workshop, is refused.
- The check-in page also lets the organiser type a ticket code, or click a name in the list.

## Payment gateway

- The gateway is a set of pages under `/gateway`, inside the same app but styled as a separate site. In the real system this is NexScholar.PaymentGateway.
- It has its own tables (PaymentSessions, GatewayTransactions, GatewayRefunds).
- It signs each result with HMAC-SHA256 and delivers it to `WebhookService`, which checks the signature, amount, currency, booking reference and duplicate event ID.
- Refunds go through the gateway's refund call and come back as a signed `refund.completed` notification.

## Demo console (Administrator)

The brief's scenario runs on the Research Writing Masterclass (30 seats at RM50: 29 confirmed, 1 held by `participant@`, 5 paid in the queue):

1. The hold expires, so queue #1 is confirmed and the others move up.
2. The holder pays after the hold ended. The booking stays Expired and they get a LatePayment refund.
3. A tampered notification is Rejected.
4. A repeated notification is logged as Duplicate.
5. Registration closes, and the 4 left in the queue are refunded.

End state: **30 confirmed, RM1,750 received, RM250 refunded, RM1,500 net.**

The console also has two switches, Gateway offline and Refunds fail, plus a Reset button.

## Simplified for the prototype

| Area | Prototype |
|---|---|
| Background worker (30 s) | Expired holds, deadline closing, finishing completed events and reminders are all handled whenever a page loads |
| Separate gateway process | Gateway pages inside the same app |
| PDF certificate | A page laid out for printing; the browser's Print saves it as PDF |
| Material file storage | Type and size are checked, only the details are kept, and downloads return a placeholder file |
| Notifications | In-app only |

## Gaps found in the SRS

1. **No status for a queue booking waiting for payment.** The prototype keeps it Queued with an empty QueuedAt, so it isn't counted in the queue, and sets it to Expired if the payment fails.
2. **UC007 contradicts UC005.** UC007 still says "banking information" and allows a retry on the same hold. The prototype follows UC005 Alt flow 2: card only, the hold ends at once, and the participant must book again.
3. **Paid vs Succeeded.** UC005 says the payment is "recorded as Paid", but the SDD Payments status is Succeeded. The prototype uses Succeeded.
4. **Table name.** SRS 2.5.2 calls the log table "PaymentWebhookLogs", but the SDD calls it WebhookEvents. The prototype uses WebhookEvents.
5. **Refund timing.** Q&A A4 has no answer. Refunds complete immediately unless the Refunds fail switch is on.
6. **Checkout session expiry.** The gateway's PaymentSessions table has ExpiresAt, but no length is set. Sessions stay open, which is how late payment is shown.
7. **Cancellation reason.** UC003 asks for a reason when cancelling, but the Events table has no column for it. The prototype adds `CancellationReason`.
8. **Logging rejected notifications.** WebhookEvents.GatewayEventId is unique, but a rejected notification can arrive with an event ID that is later accepted. The prototype checks for duplicates against Accepted rows only; the real table needs a different unique rule.
