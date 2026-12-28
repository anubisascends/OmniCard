# Events

**Events** are your tournaments, prereleases, league nights and open play. Publish an event and customers see it at the [kiosk](help:kiosk), where they sign up with their own account. On the day, you check players in, take entry fees at the [counter](help:counter) and give prizes as store credit.

Events are part of OmniCard Server. OmniCard Personal doesn't have them. OmniCard doesn't make pairings or keep standings: copy the roster into your tournament program.

## What you need

- **View events and rosters** to see events and who signed up.
- **Sign up and check in players** to sign customers up, check them in, and remove or release seats.
- **Create and manage events** to add, change, publish, start, complete and cancel events.
- **Remove from inventory (gifts, damage, losses)** to hand out kits, **Adjust store credit and reward points** to give prizes, and **Ring up sales** to take an entry fee.

Events belong to a site. The page follows the site picked in the top bar, and you can only change events at sites you can write to.

## Add an event

1. Open **Sales ▸ Events**. If you have more than one site, pick the site in the top bar first.
2. Click **New event** and type a **Title**. Pick a **Type** and, if you like, a **Game**.
3. Set when it **Starts** and **Ends**. Times are in the store's time zone.
4. Under **Seats**, leave **No limit on players** on, or turn it off and type **Most players**. With **Waitlist when full**, customers can queue for a seat.
5. Type the **Entry fee**, or leave it empty for a free event. **Charge tax on the entry fee** uses the tax rate of the Events department.
6. Optionally add a **Description, format and rules** for customers, and **Prize support** for staff only.
7. Click **Publish**. **Save as draft** keeps it hidden from customers until you publish it.

![The Events page](events-list.png)

### Repeat an event

**Repeat** adds the same event **Every week**, **Every two weeks** or **Every month**, for a number of dates or until a day. Each date is an event of its own with its own players. When you edit or cancel one, you can include the later dates of the series.

**Duplicate** on an event's page starts a new event with the same details.

### Check-in time

**Check-in closes, minutes before the start** sets when players must be checked in. At that time the kiosk stops taking sign-ups, unpaid seats end and the waitlist stops moving up by itself. Empty means at the start.

## Sign players up

Customers sign up at the kiosk (see [Events at the kiosk](help:kiosk#events-at-the-kiosk)). To add someone yourself, open the event, click **Sign up a customer**, pick or add the customer and type their **Player ID (optional)**.

- **Free events:** the seat is theirs at once.
- **Events with a fee:** the seat is reserved, and the fee goes on a parked ticket in the customer's name. The seat is kept for 24 hours, or until check-in closes if that's sooner. If it isn't paid by then, the seat is free again and the fee comes off the ticket. A ticket with part of the money on it is kept.
- **Full events:** the customer joins the waitlist. When a seat is free, the first in line gets it, and the bell in the top bar tells you so you can let them know.

![An event and its players](events-roster.png)

### Take an entry fee

Click **Take payment** beside the player. Their ticket opens at the counter, where you can add other items and take any payment. Once it's paid, the player shows as **Paid**.

> [!NOTE]
> Store credit is never used by itself. It pays an entry fee only when the customer chooses it at the kiosk, or when you pick it at the counter.

## Run the event

1. Click **Check in** beside each player who arrives. **Not Checked In** under **Show** lists who is missing.
2. After check-in closes, click **Release Unchecked-In Spots** to free the seats of players who didn't come. Click **Give a seat** beside anyone on the waitlist who is there.
3. Click **Start event**. If the event has a kit, OmniCard asks to hand one out to each player.
4. Click **Complete event** when it's over. Unpaid seats and the waitlist end.

> [!WARNING]
> Releasing a seat doesn't refund it. A player who paid and didn't come shows as a no-show, and their order keeps the entry fee until you return it.

### Get the roster out

**Download CSV** and **Copy roster** give each player's name, email, player ID, payment and check-in status. Paste the copy into a spreadsheet or your tournament program.

### Hand out kits

Pick a sealed product as **Kit for each player** when you edit the event, such as a prerelease pack. When you start or complete the event, OmniCard offers to take one out of the site's inventory for each player who is checked in or has paid. Players who already have one are skipped. Kits are recorded as giveaways in [write-offs](help:open-product).

### Give prizes

After you complete the event, click **Give prizes**, type each winner's amount and click **Give**. It goes on their store credit right away as **Event prize**. You can give more later.

## Refunds and cancelled events

- To refund a player, open their order from the roster and return the entry fee there. That takes them off the event too, and their seat goes to the next in line.
- **Remove from event** takes a player off. If they paid, you choose between opening their order and keeping the entry fee.
- **Cancel event** ends every seat. Players who paid show **Owed a refund** until you refund their order.

## Put events in Google Calendar

Published events can be copied to a Google Calendar that you share or put on your website. It goes one way: changes made in Google Calendar aren't read back. Only administrators can connect it.

1. Open [Settings ▸ Google Calendar](/settings/google-calendar).
2. In the Google Cloud console, turn on the Google Calendar API and create an OAuth client of type *Web application*. Give it the redirect URI shown on the page (**Copy redirect URI**).
3. Paste the **Client ID** and **Client secret** and click **Save client**.
4. Click **Connect Google Calendar** and sign in to Google.
5. Pick the **Calendar**.

Then turn on **Add to Google Calendar once published** for each event. Players' names are never sent.

If Google can't be reached, the event still works and OmniCard tries again later. An event that shows **Google Calendar failed** says why: click **Retry sync** to try at once.

## Settings

Administrators set these in [Settings ▸ Events](/settings/events):

- **Time zone**: the one event times are typed and shown in. Empty uses the server's.
- **Hours an unpaid seat is kept**: for new events. You can change it on each event.
- **Show events at the kiosk** and **Show events on the public browsing page**.

## See also

- [Customer kiosk](help:kiosk): customer accounts and the public browsing page.
- [Counter](help:counter): parked tickets, payments and returns.
