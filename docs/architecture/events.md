# Store events

Read before changing events, sign-ups, entry fees or the Google Calendar sync.

**Edition scope: Store only.** Permissions `events.view|checkin|manage` are in `AppEdition.ServerOnlyPermissions`, `EventsController`/`GoogleCalendarController` have `[ServerEditionOnly]`, the nav items and routes `requiresStoreEdition`. The tables exist in both providers.

## Data
`StoreEvent` (one site, one date; a repeated event is a row per date sharing `SeriesId`) and `EventRegistration` (one customer's place). A customer has at most one *active* registration per event (filtered unique index, `EventRegistration.ActiveFilter`); ended ones stay as history. A paid seat's money is on an ordinary counter ticket: an ad-hoc `OrderLine` of the Events department with `EventRegistrationId`, so tax, shifts, credit and reports need nothing special.

Times are stored in UTC and typed in the store's zone (`event-settings.json` ▸ `TimeZoneId`, else the server's; kept on the event as an IANA id). `EventSchedule` (`OmniCard.Collection/Events`) does the zone, recurrence and hold arithmetic; repeats keep the local clock time across daylight saving, and monthly ones the day of the month.

## Seats
**Seats change only through `EventService` → `EventSeats`**, in one transaction under the checkout's lock (`CheckoutService.Paying`), so the register, the kiosk and the sweep can't give one seat away twice. `StoreEvent.Revision` goes up with every seat change; it is a concurrency token for a second process.

- Free: `Registered` at once. With a fee: `PendingPayment` + a parked ticket until `ReservationExpiresAt` (`EventSchedule.HoldUntil`: the hold hours, never past the check-in cutoff). Full: `Waitlisted`, if the event has a waitlist.
- `EventSeats.Fill` promotes the waitlist whenever a seat is free, until check-in closes; after that staff seat people (`SeatFromWaitlist`). Each promotion is an `event.waitlistPromoted` notification.
- `EventSeats.Expire` (from `EventSweepService`, every minute) ends unpaid seats. A ticket with money on it is left alone.
- `CheckoutService`/`ReturnService` call the hooks `RequireSeats`, `Paid`, `Dropped`, `Refunded`. **A new path that pays, throws away, voids or returns a counter ticket must call them.**
- Store credit pays only when the customer asks for it (`KioskEventSignUpRequest.PayWithCredit` with the total they saw).
- Prizes go through `StoreCreditService` as `EventPrize`, kits through `InventoryWriteOffService` as giveaways (`KitGivenAt` marks who has one).
- Cancelling never refunds by itself: paid players are listed as `NeedsRefund` until their order is returned.

## Kiosk and public page
The kiosk lists published future events of the device's site (`GET /api/kiosk/events`, signed out; `…/account/events` adds the customer's own place). Signing up is a `[KioskCustomer]` action and closes with check-in. The contact details shown there are masked by the server (`KioskCustomerAccountDto.ContactEmail`): the kiosk is a shared screen.

`GET /api/public/browse/events` returns `PublicEventDto`: no ids, no prize notes, no names. It is kept for `PublicBrowseService.SnapshotLifetime` like the cards.

## Google Calendar
`GoogleCalendarService` writes one way. A change sets `StoreEvent.SyncPending` in the same save, and `GoogleCalendarSyncWorker` catches up (`Wake()` = now), so events work while Google is away. The copy's id is made here and saved before it is sent: an insert that was cut off is retried under the same id, never doubled. A sign-in Google refuses sets `NeedsReconnect` and stops until an admin connects again.

The client secret and tokens are in `WebCredentialStore` (encrypted, not in the database, where SQL reports could read them); the client id and calendar are in `google-calendar.json`. Neither is carried from Personal, which has no events. The callback checks a one-time `state` and is for signed-in admins. `CatalogSources:GoogleApi`/`GoogleToken` send the requests to the Playwright stub.

## SPA
`pages/EventsPage`, `pages/EventPage`, `components/events/`, `kiosk/EventsButton`, `browse/EventList`, `lib/events.ts`. `/counter?ticket=<id>` opens a parked ticket. An entry line in a cart has no quantity (`CounterLineDto.EventEntry`).
