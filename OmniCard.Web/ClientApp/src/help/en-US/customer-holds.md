# Customer buy lists and holds

Keep a list of the cards each customer is looking for. When one of those cards comes in, OmniCard sets the copy aside for the customer, tells you who wants it, and helps you get in touch. The copy stays held until the customer has it or you let it go.

Customer buy lists and holds are part of OmniCard Server. OmniCard Personal doesn't have them.

## How it works

1. You add cards to a customer's buy list.
2. A card comes in: you scan it, import it, buy it through intake, add it to a location, or a customer returns it.
3. If a customer is waiting for it, a **Hold a card for a customer?** window opens.
4. You click **Hold**. The copy is now held for the customer, and its time starts.
5. You contact the customer. **Contact** writes the message for you.
6. The customer buys the card (**Fulfill**), or you let it go (**Release**). A released copy goes to the next customer waiting.

While a copy is held, nothing else can take it. It can't be listed for sale, put on another order or held on the kiosk.

> [!TIP]
> Customers can add cards themselves at the [customer kiosk](help:kiosk#customer-accounts) once they have an account there. Those requests are marked **Added at kiosk** and work like the ones you add.

> [!NOTE]
> Customer buy lists are separate from the store's own [Buy List](help:buy-list). The Buy List is cards the store wants to buy. A customer's buy list is cards to hold for that person.

## Add cards to a customer's buy list

Open [Sales ▸ Customers](/sales/customers) and click the bookmark button on the customer's row. Its badge shows how many copies are held for them, or how many cards they want. You can also open a list from [Sales ▸ Customer buy lists](/sales/customer-buy-lists): pick the customer and click **Open buy list**.

The customer's buy list has three tabs:

- **Wanted**: the cards the customer is looking for.
- **Held**: copies held for them now, with the hold actions.
- **History**: holds that ended.

To add cards:

- **Add card**: search the catalog and pick a printing. Choose:
  - **Printing**: **Any printing**, or only the printing you picked.
  - **Finish**.
  - **Priority**: **Normal**, **High** or **Grail**.
  - **Also take graded copies (slabs)**: hold a graded copy too. Off, only raw copies are held. See [Graded cards](help:slabs#wanted-cards).
  - How many the customer wants.
- **Paste a list**: one card per line, like a decklist (`4 Lightning Bolt`). A line with a set and number (`1 Sol Ring (C21) 263`) asks for that printing only. Lines that aren't recognized stay in the box so you can fix them.

Adding a card the customer already wants (same printing choice and finish) raises the quantity instead of adding a second line.

Click a card's edit button to change it:

- **Condition**: only copies in this condition or better are held.
- **Highest price**: copies priced above it aren't held.
- **Also take graded copies (slabs)**: the condition and highest price don't apply to slabs.
- **Site**: only copies at that site are held (shown when you have more than one site).
- **Wanted until**: the date after which the request stops matching.
- **No longer wanted**: closes the request and releases any copies held for it.

### Hold copies already in stock

Click a card's **In stock** button. It lists the free copies the request would take. Tick the ones you want and click **Hold for customer**. These copies are held at once, with no confirmation step.

## When cards come in

Every way cards come in checks the customer buy lists:

- scanning and scan batches
- imports
- **Add card** on a location or binder
- intake
- cards from opening sealed product
- returns put back in stock
- putting a list away

When a customer wants one of the new copies, the copy is set aside and the **Hold a card for a customer?** window opens. It shows the card, the customer and where the copy is. In the window:

- **Hold**: confirms the ticked cards. Their time starts. If your site has a hold location, you can also move the copies there.
- **Don't hold**: lets the copies go to the next customer waiting.
- **Later**: closes the window. The copies stay set aside, marked **To confirm**, in [Sales ▸ Customer holds](/sales/holds).

Who gets a copy:

1. **Grail** requests come first, then **High**, then **Normal**.
2. Among requests with the same priority, the one added first wins.

A request for 4 copies can be filled a copy at a time. Each copy is held for one customer only.

## Customer holds

[Sales ▸ Customer holds](/sales/holds) lists every copy held for customers, grouped by customer. Each group shows the customer's email and phone. Customers with something to do come first: copies to confirm, or holds past their time. The sidebar badge counts both.

Each hold shows:

- where the copy is: location, lane, binder page and pocket
- its price
- its status: **To confirm**, **Held** or **Contacted**
- how long it has left (**Ending soon** holds are highlighted)
- when the customer was last contacted

Tick some holds to act on just those, or leave them all unticked to act on the customer's whole group:

- **Confirm hold**: starts the time on copies marked **To confirm**. You can choose an end time, and move the copies to the hold location.
- **Contact**: opens the contact helper. See [Contact the customer](#contact-the-customer).
- **Extend**: adds 24 hours, 48 hours or a week, or holds until a time you choose.
- **Fulfill**: the customer is buying the cards. With **Put the cards on an order**, OmniCard makes an open order for the customer at the held prices, one per site, and the copies stay reserved until it ships. Without it, the hold just ends. Use this for cards sold some other way.
- **Release**: lets the copies go to the next customer waiting. The customer keeps the card on their list but isn't offered these copies again. Tick **The customer no longer wants these cards** to take the cards off their list as well.

Turn on **Show ended holds** to see fulfilled, released and cancelled holds.

If a held copy is sold, traded, marked missing or deleted some other way, its hold is cancelled. If a stack has fewer copies than are held, the newest holds give way first.

## Contact the customer

**Contact** writes a message listing the cards, their prices and how long they're held. You can edit the message before you use it:

- **Copy message**: copies it to paste into a text or chat.
- **Open in email**: opens your email app with the message ready to send to the customer's email address.

Then type what you did (for example, "left a voicemail") and click **Mark as contacted**. The hold shows when the customer was contacted and how many times.

## Hold settings

Administrators set how holds work in [Administration ▸ Customer holds](/settings/customer-holds):

- **Hold for**: how long a held copy waits for its customer: 24 hours, 48 hours, 72 hours, 7 days, a custom number of hours, or **No expiry**.
- **Time starts**:
  - **When the hold is confirmed**.
  - **When the customer is contacted**: a hold never runs out before the customer has been told.
- **Release expired holds on their own**: expired holds are released every few minutes, and the copies go to the next customer waiting. When this is off, expired holds stay marked **Expired** until someone acts.
- **Ending soon**: holds with less time left than this are highlighted.
- **Hold location**: where held copies can be moved when a hold is confirmed, one per site. Leave it empty to keep held copies where they are.

## Who can do what

Two permissions, under **Sales · Customer holds** in roles:

- **View customer buy lists and holds**.
- **Edit customer buy lists and manage holds**: add and change requests, and act on holds. **Fulfill** with an order also needs permission to create orders.

Administrators and Staff have both. Viewers can only view.

You only see holds at sites you can read, and you can only act on holds at sites you can change.
