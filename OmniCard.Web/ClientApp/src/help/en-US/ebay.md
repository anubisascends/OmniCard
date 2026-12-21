# eBay

Connect OmniCard to your eBay seller account and publish cards from your collection as live eBay listings, without retyping anything on eBay.

## What the eBay integration does

With eBay connected, you can:

- Publish a card from your collection to eBay from the **List for sale** dialog, with a suggested title, description, condition and category.
- See which listings are live on eBay, open them, and update their price and details from **Sales ▸ Listings** (see [Sales](help:sales)).
- End eBay listings automatically when you unlist a card or ship an order that includes it, and lower or end them when a copy sells in the store.
- Bring eBay orders into OmniCard by themselves, with the buyer as a customer, eBay's fees and the copies they bought reserved. See [eBay orders come in by themselves](help:ebay#ebay-orders-come-in-by-themselves).
- Follow eBay payouts to your bank in **Sales ▸ eBay payouts**. See [eBay payouts](help:ebay#ebay-payouts).
- See how many people watch and view each listing, and send an offer to interested buyers. See [Watchers, views and offers](help:ebay#watchers-views-and-offers).

OmniCard connects to **one eBay seller account** for your whole OmniCard site. Everyone who lists on eBay publishes under that account.

Before you can list on eBay, an administrator sets things up once:

1. [Connect your eBay account](help:ebay#connect-your-ebay-account).
2. [Enter your seller settings](help:ebay#enter-your-seller-settings).
3. [Run seller setup](help:ebay#run-seller-setup).

> [!NOTE]
> The eBay options are in **Administration ▸ eBay** in the sidebar. Some messages call this **Settings ▸ eBay**. If you can't see it, or its buttons and fields are greyed out, ask an administrator for access.

## Connect your eBay account

1. Go to **Administration ▸ eBay**.
2. Check the **Status**:
   - **Connected**: you're all set.
   - **Not connected**: continue below.
   - **Not configured**: the OmniCard server isn't set up for eBay yet. The message lists what's missing. Ask whoever installed OmniCard to add the server's eBay app credentials, then reload the page.
3. Click **Connect to eBay**. You're taken to eBay.
4. Sign in to your eBay seller account and agree to give OmniCard access.
5. eBay brings you back to OmniCard, which shows **Connected to eBay.**

![Administration ▸ eBay with the connection status and seller settings](administration-ebay-connected.png)

If you see **eBay connection failed. Please try again.**, click **Connect to eBay** again and finish signing in on eBay.

### If eBay doesn't bring you back

If, after you agree, you land on a page titled **Almost done**, or a page that can't be reached, you can finish by pasting:

1. Copy the whole address from that tab's address bar. Copy it even if the page says it can't be reached, because the address holds the sign-in code OmniCard needs. The **Almost done** page also shows the address in a box you can copy from.
2. In OmniCard, go to **Administration ▸ eBay** and click **Paste a code instead**.
3. Paste the address into **Address from the eBay tab** and click **Finish connecting**.

> [!WARNING]
> eBay's sign-in code expires after about 5 minutes. If you see **eBay didn't accept that code.**, connect again and paste the new address right away.

### Servers with their own eBay app keys

If your OmniCard server was set up with its own eBay app keys, clicking **Connect to eBay** opens a **Connect to eBay** window instead:

1. Click **Open eBay sign-in**. eBay opens in a new tab. Sign in and agree to give OmniCard access.
2. Copy the whole address of the page eBay moves that tab to, even if it can't be reached.
3. Paste it into **Address from the eBay tab** and click **Finish connecting**.

To skip the paste step on such a server, the window shows this server's return address, which ends in `/api/ebay/callback`. If the server has an `https://` address, whoever manages the eBay developer account can enter it as the RuName's accepted URL in the eBay developer portal. After that, the window closes by itself once you're connected.

To stop using eBay, click **Disconnect**. Your existing listings in OmniCard stay as they are.

## Enter your seller settings

eBay needs an address for where your items ship from, plus shipping and return policies. Enter them under **Seller settings** in the same section.

### Inventory location address

- **Location name**: a label for this address, for example your store name.
- **Address line 1**, **City**, **Postal code** and **Country (ISO-2, e.g. US)** are required. Use a two-letter country code, such as `US`.
- **Address line 2**, **State / province** and **Phone** are optional.

Until the address is complete, a warning reminds you that eBay needs it.

### Shipping policy

- **Free shipping**: turn this on to offer free shipping, or off to charge a **Flat shipping cost**.
- **Handling time (days)**: how soon you ship after a sale.
- **Shipping service**: USPS Priority, USPS Ground Advantage, USPS First Class or USPS Media Mail.

### Return policy

- **Accept returns**: turn this on to accept returns.
- **Return window (days)**: how long buyers have to return an item.
- **Return shipping paid by**: **Buyer** or **Seller**.

When you're done, click **Save seller settings**. Then run seller setup, as described next.

## Run seller setup

Seller setup creates your shipping location and your shipping, payment and return policies on eBay, using the seller settings you saved.

1. Make sure the status is **Connected** and your seller settings are saved.
2. Click **Run seller setup**.
3. Wait for **Seller setup complete.** If you see **Seller setup failed.**, read the details after the message, fix the problem (often an incomplete address), and run it again.

The **Setup status** section shows the result:

| Item | What it tells you |
|---|---|
| **Inventory location created** | Whether eBay has your shipping location |
| **Business policies created** | How many of the three policies (shipping, payment, returns) exist, for example 3/3 |
| **Setup last completed** | When setup last finished successfully |

> [!TIP]
> Changed your address or shipping options? Click **Save seller settings**, then **Run seller setup** again so eBay gets the new details. It's safe to run more than once.

## List a card on eBay

1. Open a card's details, for example by clicking it on the [Collection](help:collection) page or in a location, and click **List for sale**. In a [binder](help:binders), you can also open a card's menu and choose **List for sale**.
2. If you own more than one copy, set the **Quantity**. Listing fewer than all of them splits those copies off into their own stack.
3. Set the **Price**. It starts at the card's market price.
4. Choose **eBay** as the **Channel**. An **eBay listing** section appears, already filled in from the card:
   - **Listing title**: built from the card's name, set, number, foil, language and condition. Up to 80 characters, and a counter shows how many you've used.
   - **Description**: a short summary of the card. Edit it freely.
   - **Condition**: NM, LP, MP, HP or DMG. It starts at the card's condition.
   - **Listing type**: **Fixed price** or **Auction**. For an auction, also choose the **Auction duration** (1, 3, 5, 7 or 10 days).
   - **eBay category**: the category for individual collectible cards is selected. **Default (trading card singles)** works too.
5. Optionally add a **Note**. It stays in OmniCard and isn't sent to eBay.
6. Click **List on eBay**.

![The List for sale dialog with the eBay listing section filled in from the card, shown before eBay is connected so List on eBay is greyed out](collection-list-for-sale.png)

When it works, the dialog closes. The card shows in **Sales ▸ Listings** with the **eBay** channel, plus a **View on eBay** button that opens the live listing. OmniCard uses the card's picture from the card catalog as the listing photo.

> [!NOTE]
> If eBay isn't connected, the dialog shows "Not connected to eBay. Connect and run seller setup in Settings ▸ eBay before listing." and **List on eBay** stays disabled.

### Listing another copy of a card that's already on eBay

eBay doesn't allow two identical listings from the same seller. If you list a copy of a card that already has a live eBay listing in the same condition, OmniCard adds it to that listing and raises the listing's quantity. It doesn't create a second listing. The existing listing keeps its current price.

## If the eBay listing fails

OmniCard always lists the card in OmniCard first. If eBay then rejects the listing, the dialog stays open with **Listed locally, but the eBay push failed:** followed by eBay's reason. Click **Close**.

The card now shows in **Sales ▸ Listings** with the **eBay** channel, but it isn't live on eBay. There's no **View on eBay** button for it. To try again:

1. Fix the cause. Common causes are an incomplete seller setup, a disconnected account, or a title eBay doesn't accept.
2. In **Sales ▸ Listings**, click **Unlist** on the card.
3. List the card again with the **eBay** channel.

## Update a live eBay listing

1. In **Sales ▸ Listings**, find the card and click **Update on eBay**.
2. In **Update eBay listing**, change the **Price**, **Listing title**, **Description**, **Condition**, **Listing type** or **eBay category**.
3. Click **Update on eBay**.

The change is published to eBay, and the price in OmniCard updates to match. If eBay rejects the change, you see **eBay update failed:** with the reason, and the live listing stays as it was.

## End an eBay listing

- **Unlist a card**: in **Sales ▸ Listings**, click **Unlist**. If it was the last copy on that eBay listing, the listing is ended on eBay. If other copies of the same card are still listed, the eBay listing's quantity goes down instead.
- **Sell a card through an order**: when an order containing the card moves to a shipped lane, OmniCard ends the card's eBay listing so it can't sell twice. See [Sales](help:sales#move-an-order-through-the-board).
- **Sell a copy in the store**: when a copy that's also on eBay sells at the [Counter](help:counter) or [Register](help:register), the eBay listing's quantity goes down to the copies left, or the listing ends when none are left.
- **Copies that went missing**: if copies are written off, lost in an audit or removed by hand, the next listing refresh lowers or ends the eBay listing so eBay never offers more copies than you have.

> [!WARNING]
> Ending a listing on eBay can occasionally fail, for example if eBay is unavailable. After shipping an order, check that the item no longer shows as live on eBay, and end it there yourself if it does.

## What you can and can't list on eBay

- **Singles only.** You can publish individual cards from your collection. Sealed product on the [Inventory](help:inventory) page can't be listed on eBay from OmniCard.
- **One card at a time.** Publishing happens only from the **List for sale** dialog for a single card. Listing many cards at once with the **eBay** channel, or switching an existing listing's channel to **eBay** with **Edit**, only marks them for eBay in OmniCard. Nothing is published on eBay.
- **Listings made on eBay itself aren't brought in.** OmniCard knows the listings it published. An eBay order for something listed straight on eBay still comes in, but its lines can't be matched to copies. See [Items OmniCard couldn't match](help:ebay#items-omnicard-couldn-t-match).

## Order sync

Once eBay is connected, OmniCard checks eBay on its own for new orders, payouts and listing activity. The **Order sync** card in **Administration ▸ eBay** controls it:

- **Sync with eBay**: turn this off to stop checking eBay. Listing and updating cards still work.
- **Check for orders every (minutes)**: how often OmniCard asks eBay for new and changed orders, from 1 to 240. Payouts are checked about every hour, watchers and views every few hours.
- **Send tracking numbers to eBay when an order ships**: when an eBay order moves to a shipped lane with a tracking number, OmniCard gives eBay the carrier and number, so the buyer can follow the parcel and eBay marks the order shipped.
- **Warn when an eBay price drifts from market** and **Drift alert at (%)**: OmniCard warns you when eBay listings are priced further than this from the card's market price, either way.

Click **Save** to keep your changes and **Sync now** to check eBay straight away. The card also shows when orders, payouts and listing activity were last read, how many eBay orders are waiting to ship, and any error from the last check. **Show log** lists what each check did.

> [!WARNING]
> If the card says to **connect eBay again to allow the newer permissions**, OmniCard was connected before it could read payouts and listing traffic. Click **Disconnect**, then **Connect to eBay** and agree again. Your listings and orders stay as they are.

### eBay notifications

Checking on a schedule always works, even on a server that only your own network can reach. eBay can also tell OmniCard about new orders and payouts the moment they happen, but only when the server has an address eBay can reach over `https://`.

1. Enter the address in **Public notification address**. It's this server's address as the internet sees it, ending in `/api/ebay/notifications`. Leave it blank to keep checking on a schedule only.
2. Click **Save**.
3. Click **Turn on notifications**. OmniCard tells eBay where to send notifications and which ones it wants. Each one shows as a chip, green when eBay accepted it.
4. Click **Send a test** to check that eBay can reach the server. The test shows in the log when it arrives.

OmniCard checks every notification's eBay signature and ignores any that doesn't check out. It still reads the order from eBay itself before changing anything. OmniCard Personal checks on a schedule only.

## eBay orders come in by themselves

When someone buys on eBay, OmniCard adds the order to **Sales ▸ Orders** in the **Created** lane, on the eBay channel:

- The copies they bought are reserved, so they can't sell twice in the store or at the kiosk. A listing whose copies are all sold is marked sold.
- The buyer becomes a customer, found again by their eBay username next time, so one buyer is never two customers. See [Buyers as customers](help:ebay#buyers-as-customers).
- The order carries what the buyer paid, eBay's fees and the shipping charged. eBay's fees follow eBay until someone types fees on the order by hand.
- The bell at the top of the app and a short message tell you about the new order. The **Orders** item in the sidebar shows how many eBay orders are waiting to ship.

Pack and ship the order as usual. Moving it to a shipped lane takes the copies out of your collection and, with **Send tracking numbers to eBay when an order ships** on, sends the tracking number to eBay.

### The eBay section of an order

Open an eBay order to see its **eBay order** section: the buyer, the date to ship by, and whether it came from a best offer or an ad. It also shows the money, line by line:

| Line | Meaning |
|---|---|
| **Items**, **Shipping charged**, **Discount**, **Tax** | What the buyer was charged |
| **Tax eBay collected and paid** | Sales tax eBay collects and pays for you. It isn't yours, so it isn't in the order's tax |
| **Buyer paid** | The total |
| **eBay fees**, **Shipping label** | What eBay kept |
| **Refunded** | Money eBay gave back to the buyer |
| **Due to you**, **Net** | What reaches you, and what's left after fees and labels |

A chip shows the payout: **Pending payout**, **Payout on its way**, **Paid out** or **Payout failed**. Once paid out, the bank reference shows too.

- **Send tracking to eBay** sends the tracking number again, for example after you fixed a typo.
- **Refresh from eBay** reads the order from eBay now.
- **View on eBay** opens the order on eBay.

### Items OmniCard couldn't match

An order line OmniCard can't match to a copy, for example something listed straight on eBay, comes in with a warning on the order and a notification. Add the sold copy to the order yourself, as in [Add cards to an order](help:sales#add-cards-to-an-order).

### Cancellations and returns

- **Cancelled before it shipped**: the order moves to **Cancelled** and its copies are free again.
- **Cancelled after it shipped**: OmniCard tells you but changes nothing. Copies go back into stock only when you take a return on the order with **Return**, once the parcel is back (OmniCard Server). See [Returns and refunds](help:sales#returns-and-refunds).
- **Refunds**: OmniCard tells you when eBay refunds a buyer and shows the refund on the order.

## Buyers as customers

Each eBay buyer is one customer, matched by eBay username. Their name, email, phone and address come from the order. eBay hides a buyer's details about 90 days after an order; OmniCard never lets those hidden details (shown by eBay as `****`) or an older order overwrite what it already has. A name typed in OmniCard is kept.

**Sales ▸ Customers** shows an **eBay** column with each buyer's username, how many eBay orders they placed and what they spent, once any customer came from eBay.

## eBay payouts

**Sales ▸ eBay payouts** follows the money from eBay to your bank. You need access to reports to see it.

- **Waiting for payout**: what eBay owes you for orders not yet paid out.
- **Available**, **Processing**, **On hold** and **eBay funds**: your eBay balance, as of the time shown.
- **Payouts**: each payout with its date, status, amount, number of transactions and orders, the bank reference and the account it went to.

The bell tells you when a payout is on its way, reaches your bank or fails. **Sync now** reads payouts from eBay straight away. Each order's fees, shipping label and net amount feed the profit on the [Dashboard](help:dashboard) and in [Reports](help:reports).

## Watchers, views and offers

When OmniCard has read listing activity from eBay, **Sales ▸ Listings** adds these columns for eBay listings:

| Column | Meaning |
|---|---|
| **Watchers** | How many people watch the listing |
| **Views** | Views of the listing over the last 30 days. Hover to see where they came from: search results, direct, your eBay store, other eBay pages or off eBay |
| **Impressions** | How often the listing was shown in search results and on other pages |
| **Conversion** | The share of views that became a sale |

> [!NOTE]
> These are counts only. eBay never says who is watching or viewing a listing.

Sort by any of them, or search with `watchers:3` (at least 3 watchers), `views:20` (at least 20 views) or `drift:25` (priced more than 25% away from market).

### Send an offer

eBay lets you send an offer to buyers who watched a listing or left it in their cart. When a listing can take one, its row shows **Send an offer to interested buyers**:

1. Click it. **Send an offer** shows the listing's price and watchers.
2. Set the **Discount (%)**, from 5 to 90. The offer price shows below it.
3. Choose how long the **Offer lasts**, from 1 to 7 days, and optionally add a **Message**.
4. Click **Send offer**. eBay says how many buyers it reached.

eBay chooses who gets the offer, and doesn't say who they are. You need permission to manage eBay to send one.

## Troubleshooting

- **The status says "Not configured".** The OmniCard server doesn't have eBay app credentials yet. This is set up on the server by whoever installed OmniCard, not on this page.
- **After clicking Connect to eBay, you see "eBay isn't configured on the server yet".** Same cause: the server's eBay setup is incomplete. Ask whoever installed OmniCard to finish it.
- **After agreeing on eBay, the page can't be reached or times out.** Copy the address from that tab anyway, and finish as described in [If eBay doesn't bring you back](help:ebay#if-ebay-doesn-t-bring-you-back).
- **"That address doesn't contain an eBay sign-in code."** You copied the address before agreeing on eBay, or only part of it. Agree on eBay first, then copy the whole address of the page it sends you to.
- **"Seller setup failed."** Check that the address has **Address line 1**, **City**, **Postal code** and a two-letter **Country**, click **Save seller settings**, then run setup again.
- **The eBay listing failed.** See [If the eBay listing fails](help:ebay#if-the-ebay-listing-fails).
- **There's no "Update on eBay" button.** The card isn't live on eBay. It may have failed to publish, or been listed in bulk.
- **eBay orders don't come in.** Check **Order sync** in **Administration ▸ eBay**: **Sync with eBay** must be on, and the card shows the last error. If it asks you to connect again, do so.
- **Turn on notifications fails.** The **Public notification address** must be an `https://` address eBay can reach from the internet. Polling keeps working meanwhile.
- **No watchers or views show.** OmniCard reads them every few hours, and only for listings it published. Connect eBay again if the card asks for the newer permissions.

For more help, see [Troubleshooting](help:troubleshooting).
