# Sales

Sell cards from your collection: list them for sale, pull them for shipping, track orders from creation to completion, and keep a customer list.

## How selling works in OmniCard

Selling usually follows these steps:

1. **List** a card for sale from your collection, setting a price and a sales channel (Manual, TCGplayer or eBay).
2. **Pick** it: pull the card from where it's stored, and optionally move it to your for-sale location.
3. **Record the order** for the buyer and add the cards they bought.
4. **Move the order across the board** as you pack, ship and complete it. When it reaches a shipped lane, OmniCard records the sale and removes the sold cards from your collection.

To sell to a customer standing at your till, use the [Counter](help:counter) instead: it takes payment and records the sale in one step.

The **Sales** group in the sidebar has a page each for **Orders**, **Listings** and **Customers**. If you use the [customer kiosk](help:kiosk), **Kiosk queue** holds the pick lists customers send to the counter. **Customer holds** and **Customer buy lists** keep cards aside for customers who asked for them. See [Customer buy lists and holds](help:customer-holds).

![The Sales page Orders board](sales-orders-board.png)

> [!NOTE]
> If you don't see **Sales** in the menu, or some buttons are missing, ask an administrator for access.

### Sales at more than one site

If you have more than one [site](help:locations), sales belong to sites too:

- A listing belongs to the site its copy is stored in.
- An order belongs to the site it's sold and shipped from.
- A kiosk pick list belongs to the site of the kiosk it came from.

The site selector at the top of the app narrows **Orders**, **Listings** and **Kiosk queue** to one site. Choose **All Sites** to see every site you have access to. You never see listings, orders or pick lists from sites you don't have access to. Sites you can only view show their sales, but you can't change them.

## List cards for sale

You list cards from wherever you view them, not from the Sales page.

### List one card

1. Open a card's details. For example, click a card on the [Collection](help:collection) page or in a location, or open a card's menu in a [binder](help:binders) and choose **Card details**.
2. Click **List for sale**.
3. If you own more than one copy, set **Quantity (you have N)**. Listing fewer than all of them splits those copies off into their own stack, so only the listed copies get picked later. Listing all of them lists the whole stack.
4. Check the **Price**. It starts at the card's market price.
5. Choose a **Channel**: **Manual**, **TCGplayer** or **eBay**.
6. Optionally add a **Note**.
7. Click **List for sale**.

![The List for sale dialog](sales-list-for-sale.png)

Choosing **eBay** adds an eBay section and publishes the listing on eBay. See [eBay](help:ebay).

> [!TIP]
> In a binder, you can also open a card's menu and choose **List for sale** directly.

### List many cards at once

1. On the Collection page or a location page, click **Select** and tick the cards you want.
2. Click **List for sale** in the selection bar.
3. Choose a **Channel** and optionally add a **Note**, then click **List for sale**.

Each selected card is listed as a whole stack at its current market price. Cards that are already listed are skipped. Fine-tune prices afterwards in **Sales ▸ Listings**.

> [!NOTE]
> Bulk listing with the **eBay** channel only marks the cards as listed in OmniCard. It doesn't publish anything on eBay. To publish on eBay, list each card on its own. See [eBay](help:ebay).

A card that's already listed shows **Already listed for sale** in its details. Unlist it from **Sales ▸ Listings** before listing it again.

## Manage listings

**Sales ▸ Listings** shows every active listing in a grid that works like the [Collection](help:collection) list. You can search, sort, group, choose columns and save the layout as a view. Each row also shows the card's current market price, so you can see which listings are priced above or below the market.

![Sales ▸ Listings](sales-listings.png)

| Column | Meaning |
|---|---|
| **Name** | The card name. Hover over it to see the card art. |
| **Game** | The card's game. Shown only when **All Games** is selected. |
| **Set**, **No.**, **Rarity** | The printing |
| **Cond**, **Lang**, **Foil** | The copy's condition, language and finish |
| **Location** | Where the copy is stored |
| **Site** | The site the copy is in. Shown only when you can see more than one site. |
| **Channel** | Manual, TCGplayer or eBay |
| **Status** | **Listed** (waiting to be pulled) or **Picked** (pulled for sale) |
| **Qty** | How many copies are listed |
| **Price** | The listed price per copy |
| **Market** | The card's current market price per copy, from the game's catalog. Blank when the catalog has no price. |
| **vs Market** | The listed price minus the market price, per copy, with the percentage. Orange means you're asking less than market, green means more. |
| **Listed** | The date the card was listed |
| **Note** | The listing's note |
| **Watchers**, **Views**, **Impressions**, **Conversion** | eBay's figures for the listing. Shown only once OmniCard has read them from eBay. See [Watchers, views and offers](help:ebay#watchers-views-and-offers). |

**No.**, **Rarity**, **Lang**, **Listed** and **Note** are hidden at first. Click **Columns** to show, hide or reorder columns.

Above the grid, a summary shows how many listings and copies match, what they're listed for in total and their total market value. The difference between the two follows in brackets.

### Search and filter listings

- Type in the search box and press **Enter**. It uses the same [search syntax](help:search-syntax) as the Collection page, for example `set:lea` or `cond:nm`.
- Use **Channel** and **Status** to show only one channel or status. They add `channel:` and `status:` to the search, so you can also type them. For example, `channel:ebay status:listed` shows eBay listings that haven't been pulled yet. Put `-` in front to exclude one, as in `-channel:manual`.
- For eBay listings, `watchers:3` and `views:20` show listings with at least that many watchers or views, and `drift:25` shows listings priced more than 25% above or below market.

### Sort, group and save the layout

- Click a column header to sort by it. Sorting covers every matching listing, not just the page you're on. Sort by **vs Market** to find the listings furthest below or above market. Listings with no market price always come last.
- Click **Group by** to group rows by **Channel**, **Listing status**, **Set**, **Rarity**, **Condition**, **Language**, **Foil**, **Game** or **Location**. Each group header shows how many copies it holds and their market value.
- Use the view button beside the filters to save the layout. See [Saved views](help:saved-views). Listings views are offered only in **Sales ▸ Listings**.

### Act on several listings at once

1. Click **Select** and tick the listings you want.
2. Click **Mark picked (N)** to mark the ticked listings that are still **Listed** as picked, or **Unlist** to take them all off the market.
3. Click **Done** when you're finished.

### Row buttons

Click a row to edit the listing. Right-click a row and choose **View on TCGplayer** to open the card on TCGplayer.com, for example to compare your price. The buttons at the end of each row:

- **Mark picked (move to sales location)**: the check mark, shown on listings that are still **Listed**. See [Pick listed cards](help:sales#pick-listed-cards).
- **Edit**: change the listing's price, channel, quantity or note.
- **View on eBay**: opens the live eBay listing in a new tab. Shown only for cards published on eBay.
- **Update on eBay**: changes the live eBay listing. Shown only for cards published on eBay. See [eBay](help:ebay).
- **Send an offer to interested buyers**: sends an eBay offer to the listing's watchers. Shown only when eBay allows one. See [Send an offer](help:ebay#send-an-offer).
- **Unlist**: takes the card off the market. The card stays in your collection.

### Edit a listing

1. Click the listing's row, or its **Edit** button.
2. In **Edit listing**, change the **Price**, **Channel**, **Quantity** or **Note**. The card's market price shows under **Price** for reference.
3. A price you type in is kept when you reprice: **Keep this price when repricing** turns on. Turn it off to let [pricing rules](help:pricing-rules) set this listing's price again.
4. Click **Save**.

To set many listing prices at once from rules, use **Reprice**. See [Pricing rules and reprice](help:pricing-rules#reprice-your-listings).

> [!NOTE]
> Editing a listing changes it in OmniCard only. To change a card that's live on eBay, use **Update on eBay**.

## Pick listed cards

Picking means pulling listed cards from storage so they're ready to sell. When you mark a listing picked, its status changes to **Picked**. If your for-sale location is turned on, the card also moves to that location, so OmniCard always knows where it is.

1. On the **Listings** tab, click **Pick list (PDF)** to download a printable list of the cards to pull and where each one is stored. The list follows the game selector and the site selector at the top of the app. When it covers more than one site, each location starts with its site.
2. Pull the cards.
3. Click the check mark on each listing you pulled, or click **Mark all picked (N)** to mark every listed card at once. If you've searched or filtered the grid, **Mark all picked (N)** marks only the listings that match.

If picking fails because no for-sale location is set, an error appears with a link to **Settings**. Set one up as described below.

### Set up the for-sale location

These options are in **Administration ▸ Sales**:

- **For-sale location**: the location picked cards move to. Click **Change** to pick one, or **Clear** to remove it. Each site has its own for-sale location, and picked cards move to the one at their own site, never to another site. With more than one site, choose a site in the site selector first. The box is then labeled **For-sale location at** and the site's name. If a picked card's site has no for-sale location, picking stops and names that site.
- **Move picked cards to the for-sale location**: when on, marking a listing picked moves the card to the for-sale location. When off, picking only changes the status and the card stays where it is.
- **Order card search covers all games**: when on, the add-card search in an order finds listed cards of every game, whatever the game selector is set to. This applies to everyone who edits orders. When off, the search only finds cards of the selected game.

![Administration ▸ Sales](sales-settings-for-sale-location.png)

> [!TIP]
> Create a location called "For Sale" on the [Locations](help:locations) page and choose it here. Your pulled cards then stay together in one place until they ship.

## Work with orders

**Sales ▸ Orders** is a board. Each column, or lane, is a stage of the order, and each order is a card in a lane. A card shows the customer, the channel, the order number, the item count and the order total.

The standard lanes are:

| Lane | What it means |
|---|---|
| **Created** | A new order. You can still edit everything. |
| **Packed** | Packed and ready to ship. You can still edit everything. |
| **Shipped** | Sent. OmniCard records the sale and removes the sold cards from your collection. |
| **Completed** | Finished. |
| **Cancelled** | Called off. Nothing is removed from your collection. |

Each lane's dot and the colored stripe on its order cards help you scan the board at a glance. The number next to a lane's name is how many orders it holds.

> [!NOTE]
> Your board's lanes can be customized for your store, so lane names and colors may differ. Each lane still behaves like one of the stages above.

### Create an order

1. Click **New order**.
2. Choose a **Customer**. If the buyer isn't listed yet, add them in **Sales ▸ Customers** first.
3. Choose the **Channel** and optionally enter an **Order # (optional)**, such as a marketplace order number.
4. If you have more than one site, choose the **Site** the order is sold at. It starts at the site chosen in the site selector, or **Default**. Only sites you can change are offered.
5. Click **Create**. The order's details panel opens so you can add cards.

> [!NOTE]
> An order with no cards yet moves to the site of the first card you add, because that's where its cards come from.

### Add cards to an order

1. In the order's details panel, choose what the search offers:
   - **Listed only** (the default): cards and sealed products listed for sale.
   - **In stock**: everything you own, listed or not. Listed copies are marked with their channel, and selling one marks its listing sold.
2. Type at least two letters in the search box. You can search by name, set code or set name, and add a collector number. For example, `sol ring c21`. With **In stock** you can also type or scan a product's barcode (UPC) or the QR code of a [card label](help:labels) to find that copy. Results follow the game selector at the top of the app, unless an administrator turned on **Order card search covers all games** (see [Set up the for-sale location](help:sales#set-up-the-for-sale-location)).
3. Each result shows the item's name, set, collector number and condition (sealed products show their type instead), plus a price box. The price starts at the listed price. For an unlisted item it starts at the sealed product's shelf price, else the market price. Change it if needed. When more than one copy is free, the result shows how many and a **Qty** box.
4. Set **Qty** if you're selling several copies, then click **+**. One line holds all the copies.

Copies already on another open order (**Created** or **Packed**) or held by a customer at the [kiosk](help:kiosk) aren't offered, so the same copy can't be sold twice. Neither are copies in sites you can only view or can't see.

With more than one site, cards at the order's site come first. Cards at other sites are marked *at* the site's name. Tick **Only cards at this order's site** to leave them out.

The **Items** heading shows the number of items and the order total. To remove a card, click the trash button on its line. A line whose copies already left your collection (the order was shipped before) can't be removed.

![An order's details panel](sales-order-detail.png)

> [!TIP]
> Building a big order? Leave the search text in place and click **+** on each result you need. The list stays open, so you can add several cards in a row.

### Fill in order details

The top of the details panel holds the order's details: **Channel**, **Order #**, **Site** (only when you have more than one site), **Tracking**, **Carrier**, **Ship charged** (what the buyer paid for shipping), **Ship cost** (what shipping cost you), **Fees** (marketplace fees) and **Notes**. Click **Save header** to keep your changes. To move an order to another site, choose it under **Site** and save. You need edit access to both sites.

To fill in **Tracking** from the label, click **Scan label** (the barcode button in that box) and hold the label up to your camera. With a tracking number saved, you can mark the order shipped by scanning its label on the [Ship](help:shipping) page.

### Move an order through the board

Drag an order's card and drop it on another lane. The move saves right away.

When an order enters a shipped lane:

- The sale is recorded, and the sold copies are removed from your collection.
- The listings are marked sold. When copies of a listed stack or sealed product are left, the listing stays up for the copies that remain.
- Any live eBay listing for those cards is ended, so they can't sell twice.

Each line is sold only once. Moving an order back and shipping it again sells only the lines added in between.

### CardNexus orders

This is part of OmniCard Server. Once [CardNexus is connected](help:administration#cardnexus), its orders appear on the board by themselves, in **Created**, with the buyer as a [customer](#manage-customers). The bell at the top tells you about each one. Click **Sync CardNexus orders** to check for new ones now.

The first time, OmniCard only brings in the orders you still have to ship.

- Copies that OmniCard can link to your inventory are reserved, so they can't be sold twice.
- Copies it can't link show as **Unlinked** in the order. [Add them by hand](#add-cards-to-an-order) so their stock is counted. This happens with items you listed on CardNexus yourself.
- If the buyer cancels before you ship, the order moves to **Cancelled** and its copies are free again. If you had already shipped it, you only get a notification.

Open an order to see its **CardNexus order** section: what CardNexus says about it, the ship-by date, the fee and your payout, the address, and the tax number for the customs form if there is one. You also [ship it](#ship-cardnexus-orders) from there. **Refresh from CardNexus** reads it again.

![The CardNexus part of an order: status, ship-by date, tracking number, buttons for the label and packing slip, the fee and payout, and the address](sales-cardnexus-order.png)

> [!NOTE]
> If your CardNexus account isn't in US dollars, OmniCard converts each sale at the exchange rate of the day it was made. The order, your profit and your reports count dollars; the **CardNexus order** section shows the original amounts and the rate. A refund uses the rate of its sale. If the rate can't be looked up, the numbers count unconverted until OmniCard gets it. Prices you [list on CardNexus](help:sales#sell-on-cardnexus) are converted too.

Answer disputes on CardNexus.

### Ship CardNexus orders

Open the order. **Packing slip** opens the slip to print. What comes next depends on who arranges the shipping.

**CardNexus arranges it** (the order says **Shipping (paid to CardNexus)**):

1. Click **Get a label**, pick a service and click **Make the label**. It costs you nothing.
2. Click **Print label**, or **Show QR code** if the drop-off point prints it for you. **Print customs form** appears when the parcel may need one.
3. Hand in the parcel. The order moves to **Shipped** by itself after the carrier first scans it.

**You ship it yourself:**

1. Click **Mark as shipped** and enter the tracking number. It is only optional if the buyer chose untracked shipping.
2. Confirm. CardNexus tells the buyer, the order moves to **Shipped** and its copies leave your stock.

You can also ship these orders the usual way: save the tracking number on the order, then move it on the board or [scan its label](help:shipping). OmniCard then tells CardNexus within a minute. If CardNexus refuses, the order shows **Not shipped on CardNexus** with the reason.

To ship several at once, click **Ship CardNexus orders** above the board, fill in the tracking numbers and confirm. Each order shows whether it worked.

If a tracking number is wrong, click **Correct tracking number** on the shipped order. CardNexus allows this twice, at least 15 minutes apart, and only until the carrier scans the parcel.

### Answer a CardNexus cancellation

When a buyer asks to cancel, the order's card shows **Cancel request** with the time left. Don't ship it. Open the order and click **Accept Cancellation**: CardNexus refunds the buyer in full and the copies are free to sell again.

If the order had already left your stock in OmniCard, **Put the copies back into stock** takes them back and removes the sale from your profit figures. To refuse a request, answer on CardNexus. If nobody answers in time, CardNexus cancels the order.

### Postpone CardNexus pre-orders

Click **Postpone pre-orders** above the board, or **Postpone** in one order. Tick the orders, pick a new ship date up to 90 days ahead and confirm. CardNexus tells the buyers the date. Your reason stays in OmniCard's audit log.

### Sell on CardNexus

This is part of OmniCard Server, and needs a [connected CardNexus account](help:administration#cardnexus).

To list copies:

1. In **Collection** or a location, click **Select**, pick the cards and click **List on CardNexus**. You can also use the button in a card's own panel, or on a lot in **Inventory** for sealed products.
2. Leave the price empty to use OmniCard's price, which is then kept up to date on CardNexus. Or type a CardNexus price that stays as it is, in your CardNexus account's currency.
3. Click **List on CardNexus**.

All free copies are offered. When you sell one at the register or on eBay, hold it for a customer or write it off, CardNexus follows a few seconds later. When one sells on CardNexus, OmniCard reserves it and lowers or ends its eBay listing. If the order is cancelled, the copy goes back on CardNexus, but not on eBay: list it there again yourself.

**Sales ▸ CardNexus** shows everything you list there. **Refused** items say why: for example, OmniCard has no price, or CardNexus doesn't know the product. Pick rows to change their price, try again or take them off.

![Sales ▸ CardNexus with the account, the listed copies and the full replacements](sales-cardnexus-listings.png)

- **Link existing listings** takes over lines on CardNexus that already carry an OmniCard ID, for example after the database was restored. They keep the price they have there.
- **Replace CardNexus stock** sends everything in one file. Use it when quantities have drifted apart.

> [!WARNING]
> A full replacement sets every other line on your CardNexus account to 0, also the ones you added there yourself.

If copies disappear from CardNexus without an order, a buyer may not have paid yet. OmniCard doesn't offer them again for a day, unless you click **Try again now**.

### Answer CardNexus offers

**Sales ▸ CardNexus offers** shows what buyers offer for your copies, and the bell tells you about each new offer. You see the price offered, your listed price, the market value and how many copies are free. People who may see financial reports also see what the copies cost you.

1. Look at the offer. An item marked **Not linked to a copy in OmniCard** was listed on CardNexus by hand, so OmniCard knows no cost for it.
2. Click **Accept**, **Counter** or **Decline**, and confirm. This needs the **Answer CardNexus offers** permission, which only administrators have until someone [gives it to others](help:administration#the-permissions). A counter-offer is one amount for everything together, at least 60% of the listed price.
3. To take back a counter-offer the buyer hasn't answered, click **Cancel offer**.

![An offer with its items, the offered, listed and market prices, and the buttons to answer it](sales-cardnexus-offers.png)

After you accept, the buyer has 48 hours to buy. Nothing is reserved until they do; the order then comes in like any other.

> [!NOTE]
> If the buyer changed the offer while you were looking at it, OmniCard doesn't send your answer. It shows you the new amount first.

### CardNexus financials

**Sales ▸ CardNexus financials** is for people who may see financial reports. It shows:

- **Available balance** and **Pending balance**, and the orders still to ship or on their way.
- **Total sales**, **Seller fees**, **Refunded** and **Net proceeds** for the **Period** you pick.
- **Monthly statements**, with the invoice and a CSV to download. **Fees of orders in OmniCard** is what OmniCard counted for orders paid out that month, to compare.
- **Net proceeds per order**. **Expected** means CardNexus hasn't paid it out yet.

![The CardNexus financials with the balance, the totals of a period and the net proceeds per order](sales-cardnexus-financials.png)

OmniCard reads this every few hours. Click **Refresh from CardNexus** to do it now. If your API key lacks a scope, a message says which one.

When CardNexus refunds a buyer, the money comes off your profit by itself after the order has shipped. If copies come back, still take them back with [Returns and refunds](#returns-and-refunds): the refund isn't counted twice.

### Edit a shipped or completed order

Once an order is past **Packed**, its details panel is locked. A message says that header and line edits are locked until you move the order back to Created or Packed.

To correct a mistake, drag the order back to **Created** or **Packed**, make your changes, then move it forward again. Shipping it again doesn't sell its cards a second time: only lines you added while it was back are sold.

> [!NOTE]
> Moving a shipped order back doesn't return its cards to your collection, and its shipped lines can't be removed. When a buyer sends cards back, take a return instead (see [Returns and refunds](#returns-and-refunds)).

### Record payments

On OmniCard Server, a **Manual** order's details have a **Payments** section. It lists each payment and shows what's **Still to pay**, or **Paid in full**.

1. Pick how the customer paid in **Paid with**: **Cash**, **Card**, **Check**, **Store credit**, **Gift card**, **Reward points** (when the customer has some, see [Reward program](help:rewards)) or **Other**.
2. Type the **Amount**. Leave it empty to record everything that's still to pay.
3. For a card, check or other payment you can add a note, such as the last four digits or the check's number. For a gift card, type or scan its number.
4. Click **Add payment**.

A payment can't be more than what's still to pay. **Store credit** comes off the customer's balance and needs enough of it. **Gift card** comes off the card's balance. Split a payment by adding several.

While the order is in **Created** or **Packed**, click the trash button on a payment to take it off. Store credit, gift card money or reward points go back where they came from. Payments for a shipped or completed order stay. Marketplace orders (TCGplayer, eBay) are paid on the marketplace, and [counter sales](help:counter) take theirs at the till, so you can't add payments to either here. A counter sale's details still list how it was paid.

Payments print on the receipt, with a **Balance due** line while the order isn't fully paid.

### Returns and refunds

On OmniCard Server, a **Shipped** or **Completed** order has a **Return** button (**Return or void** on a counter sale). It opens the return dialog:

1. Type how many copies of each item come back.
2. Leave **Back into stock** ticked and pick where they go in **Put back into**. It starts at the location they were sold from, else the site's intake location. A card sold from a binder goes back into its own pocket while that pocket is still empty. Untick it for copies that are damaged or never came back: only the money comes back for those.
3. Under **Refund**, pick how the money goes back and how much. It starts at what those copies paid, including their tax and discount, and can't be more. For a marketplace order, record the refund you gave on the marketplace (for example as **Other**), or set the amount to 0 if there was none.
4. Click **Take return**.

The order lists each return with what came back, where it went and the refund, and the lines show how many copies were returned. A return has its own receipt: click the receipt button on it. The order's receipt shows the total **Refunded**. Lines with returned copies can't be edited any more. For counter sales, voids and the permission they need, see [Counter](help:counter#returns-and-voids).

### Delete an order

While an order is in **Created** or **Packed**, open it and click **Delete order**, then confirm. Shipped and completed orders can't be deleted, and neither can an order that was shipped before and moved back, or one that has payments (take them off first). Move them to **Cancelled** instead if they didn't go through.

## Print a receipt

1. Click an order on the board to open its details.
2. Click **Print receipt**. A print-ready receipt opens in a new tab, sized for your receipt printer, and your browser's print dialog appears.
3. Or click **PDF** to download the receipt as a PDF file.

An administrator sets the store name, address, logo, paper width, font size, footer text and whether prices are shown. These options are in **Administration ▸ Receipts**. See [Administration](help:administration).

![A printed receipt preview](sales-receipt.png)

## Import orders from a CSV file

Bring in orders from a marketplace export, such as a TCGplayer shipping export, instead of typing them in.

1. In **Sales ▸ Orders**, click **Import CSV**.
2. **Choose file**: click **Choose CSV file…** and pick your file.
3. **Map columns**: tell OmniCard which column in your file holds each order field.
   - Pick a **Template**. **TCGPlayer Shipping Export (built-in)** is selected to start, and it already matches TCGplayer's columns.
   - Choose the **Channel** the orders came from.
   - For each field, pick the matching column from your file, or leave it **— not mapped —**.
   - **Order number** must be mapped. OmniCard uses it to recognize orders you've already imported.
4. Click **Preview**.
5. **Review & import**: check the rows. Untick any you don't want, then click **Import N orders**. The new orders are made at the site chosen in the site selector, or at **Default**. Each one moves to the site of the first card you add to it.

![The Import orders from CSV dialog, mapping step](sales-import-orders-map.png)

The fields you can map are **Full name**, **First name**, **Last name**, **Order number**, **Order date**, **Address line 1**, **Address line 2**, **City**, **State / province**, **Postal code**, **Country**, **Shipping fee paid**, **Item count**, **Value of products**, **Tracking number** and **Carrier**.

In the review step, the **Status** column tells you what will happen to each row:

| Status | Meaning |
|---|---|
| New customer · New order | Creates the order and a new customer |
| Matched customer · New order | Creates the order for an existing customer (matched by name and postal code), and updates that customer's address |
| Already imported | This order number already exists, so the row is skipped |

Warnings, such as a date that couldn't be read, appear above the list. Imported orders start in the **Created** lane.

> [!NOTE]
> Imported orders include the buyer, order number, date, shipping and tracking, but not the individual cards. Open an imported order and add cards from your collection if you want them removed from your collection when it ships.

### Save your own import template

If you import from a source whose columns don't match a template:

1. Map the columns as described above.
2. Enter a **New template name** and click **Save as template**.

Next time, pick your template from the **Template** list. To remove a template you saved, select it and click **Delete this template**. The built-in template can't be deleted.

## Manage customers

**Sales ▸ Customers** lists everyone you sell to, with their **Name**, **Email**, **Phone**, **Location** (city and state) and **Store credit**.

![Sales ▸ Customers](sales-customers.png)

- **Add a customer**: click **New customer**, fill in at least the **Name**, and click **Save**. You can also add email, phone and a full mailing address.
- **Edit a customer**: click the pencil button on their row.
- **Delete a customer**: click the trash button and confirm. A customer who still has store credit or reward points can't be deleted.
- **Tax exempt**: tick **Tax exempt** when editing a customer who pays no tax (a reseller, for example). Their [counter sales](help:counter) charge no tax.
- **Store credit**: click the amount in the **Store credit** column. See [Store credit](#store-credit).
- **Kiosk PIN**: click the PIN icon to give the customer a PIN for the [customer kiosk](help:kiosk#customer-accounts), reset it or remove it.
- **Level** and **Points**: with a [reward program](help:rewards), click the points or the badge button to see the customer's rewards, adjust their points or set their level.
- **Buy list**: click the bookmark button on their row to open the cards the customer is looking for, and the copies held for them. See [Customer buy lists and holds](help:customer-holds).
- **Gifts**: click the gift button on their row to see what was given to them from inventory (gifts, giveaways and prizes), with what it cost and was worth. See [Remove from inventory](help:open-product#remove-from-inventory).

Customers are also created automatically when you import orders from a CSV file.

### Store credit

Store credit is money a customer has with your store. It belongs to that customer: only a sale in their name can use it. A [gift card](help:counter#gift-cards) can be used by whoever has its number, and [reward points](help:rewards) are earned by buying.

A customer gets credit when you buy their cards for trade at [intake](help:intake), or when you refund a return as **Store credit**. They spend it at the [counter](help:counter), at the [register](help:register) or on an order's payments. When a payment or sale paid with credit is voided, the credit comes back by itself. Customers signed in at the [kiosk](help:kiosk) can see their balance and latest changes.

Click a customer's amount in the **Store credit** column to see the balance and the **History**: the date, type, amount, **Balance after**, reason and who did it. Search it, or pick a type to see only those changes. Click a sale in the **Reason** column to open its order.

To change the balance by hand you need the **Adjust store credit and reward points** permission:

1. Pick **Add** or **Deduct**.
2. When adding, pick what it's **For**: **Manual adjustment**, **Trade-in / buylist** or **Return / refund**.
3. Enter the **Amount** and a **Reason**, then click **Add credit** or **Deduct credit**.

> [!NOTE]
> Changes can't be edited or removed. To correct a mistake, make another one the other way. You can't deduct more than the customer has.

## Troubleshooting

- **"Mark picked" shows an error about the for-sale location.** No for-sale location is set, or the one you chose was deleted. Set one in **Administration ▸ Sales**, or turn off **Move picked cards to the for-sale location**.
- **I can't edit an order.** It's past **Packed**. See [Edit a shipped or completed order](help:sales#edit-a-shipped-or-completed-order).
- **A card won't list.** It's already listed. Find it in **Sales ▸ Listings** and click **Unlist** first. Copies held for a customer (marked **Held** in the collection) can't be listed until the hold is fulfilled or released in [Sales ▸ Customer holds](/sales/holds).
- **My search for items to add finds nothing.** Type at least two letters, and check that the game selector at the top of the app is set to the item's game or **All Games**. With **Listed only**, only listed items are offered: switch to **In stock** to sell anything you own. Check the copy isn't already on another open order or held at the kiosk.

For more help, see [Troubleshooting](help:troubleshooting).
