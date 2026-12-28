# Counter (selling in the store)

Ring up a sale at the till: find or scan what the customer brings, adjust the sale, take payment in one or more ways, and print the receipt. Sold items leave your stock the moment the sale is paid.

## How a counter sale works

1. Open [Counter](/counter).
2. Search or scan each item. It goes into the sale on the right.
3. Choose the customer, or leave it on **Walk-in**.
4. Give any discounts, then click **Pay**.
5. Add each way the customer pays, then click **Complete sale**.
6. Click **Print receipt**.

> [!NOTE]
> The counter is part of OmniCard Server. If you don't see **Counter** under **Sales** in the sidebar, ask an administrator for the **Ring up sales** permission.

> [!TIP]
> On a touchscreen, use the [Register](help:register) instead: the same sales, with big buttons, scanning without tapping a box, and items rung up by department.

### Selling at more than one site

If you have more than one site, choose the site you're selling at in the site selector at the top of the app. The counter only offers that site's stock, each site charges its own tax, and the sale belongs to that site. With **All Sites** chosen, the counter asks you to pick a site first. You need permission to change cards at that site to ring up a sale.

## Find and add items

Type in the search box at the top of the page. It finds singles and sealed products by name, set or collector number, and by UPC. It also finds a copy by its [card label](help:labels).

- **With a USB barcode scanner**, scan a UPC or a card label. When the scan finds exactly one item, it goes straight into the sale. The scan is looked up even when the search box isn't selected, as long as you aren't typing in another box.
- **With a camera**, click the barcode button at the right end of the search box and hold the barcode up to it.
- **By typing**, click **Add to sale** on a row of the results.

Each result shows where the copy is kept, how many copies are free, and its price:

- A listed copy sells at its listed price. Its row says **Listed on** and the channel; selling it at the counter takes it off that listing.
- A single that isn't listed sells at the price your [pricing rules](help:pricing-rules) give it. With no rule for it, it sells at its market price, adjusted for its condition (an administrator sets the percentages).
- A sealed product that isn't listed sells at its shelf price, or its market price when it has none.
- An item with no price at all comes in at $0.00, and anyone who can sell may type its price.

Copies already in another sale, on an open order or held at the [kiosk](help:kiosk) aren't free, so the same copy can never be sold twice.

## Adjust the sale

Each line in the sale has:

- **Qty**: how many copies.
- **Each**: the price of one copy. Changing a price needs the **Change prices** permission, but anyone who can sell may price an item that has no price yet. A changed price is marked **Price changed**.
- **Discount**: money off the whole line. This needs the **Give discounts** permission.
- **Tax**: whether the line is taxed. Taking the tax off a line needs the **Give discounts** permission.

Each line also shows its department. When a department has its own tax rate (tournament entries tax-free, snacks at a lower rate), that line is taxed at that rate, and the totals show one tax line per rate. See [Department tax rates](help:administration#department-tax-rates).

![A sale with a single at the site's rate, a tax-free tournament entry and a soda at 5%: the totals show Sales tax (5%) and Sales tax (8.25%)](counter-department-tax.png)

Below the lines, **Discount on the whole sale** takes a percentage or an amount off everything (gift cards excepted), and **Charge no tax on this sale** takes the tax off. Both need the **Give discounts** permission. The totals at the bottom show what the receipt will show.

If an administrator set a **Discount limit**, a sale whose discounts add up to more than that share of its price also needs the **Give discounts over the limit** permission.

On a [register](#registers-and-pins), a cashier without one of these permissions can still do it with a manager's approval (see [Manager approval](#manager-approval)).

### The customer

Leave the customer on **Walk-in** for a quick sale, or pick one from the list. After buying a customer's cards at [intake](help:intake#buy-the-cards), **Start a sale** opens the counter with that customer already on a new sale. Click the person button to add a new customer with a name and, if you like, a phone number and email. Picking a customer shows their **Available store credit** above the **Pay** button, with a button to [apply it](help:register#apply-store-credit) and, with a [reward program](help:rewards), their level and points. A customer marked **Tax exempt** pays no tax.

### Park a sale

Click **Park sale** to put a sale aside, for example while the customer keeps shopping, and start the next one. Its items stay off the shelf. Click **Parked** to pick it up again: type a customer's name, the sale's name or its number to find it. Give a parked sale a name in **Name this sale** to find it easily. A sale nobody has touched for a day is thrown away and its items go back on sale, unless something was paid on it.

Click **Discard sale** to throw a sale away. If something was paid on it, you see what goes back to the customer and confirm first.

### Customer tabs

Click **Partial payment** to take part of what's due and keep the sale open, then **Repark ticket** to put it back for the customer's next visit. Click **Parked** to open it again, add items, take another payment or pay the rest. It works the same as on the Register: see [Customer tabs](help:register#customer-tabs) for partial payments, the payment history, the tab receipt and giving money back.

## Take payment

Click **Pay** and add each way the customer pays: **Cash**, **Card**, **Check**, **Store credit**, **Gift card** or **Other**. Each button adds a payment for whatever is still to pay, and you can change the amount. Add several to split the payment.

- **Cash**: type what the customer handed over, or click one of the quick amounts. Anything over the total is shown as **Change due**. Only cash can be more than what's due.
- **Card**, **Check** and **Other**: optionally note the last four digits, an approval code, the check's number, or what the payment was.
- **Store credit**: available when the sale has a customer with credit. It can't be more than their balance. It isn't a **Gift card**, which needs a card number and no customer.
- **Gift card**: type or scan the card's number. OmniCard shows the card's balance and uses no more than it holds.

With a [reward program](help:rewards#pay-with-points), a customer can also pay with points: click **Redeem points** in the sale before you click **Pay**. The points pay first, and **Pay** takes the rest.

Click **Complete sale** when nothing is left to pay. If a price or an item changed since you opened the sale (for example someone else sold the last copy), the sale is refused and reloaded so you can check it.

After the sale, the page shows the change due. Click **Print receipt** for a receipt with each item, the discounts, the tax, how the customer paid and the change, plus any reward points earned.

If something was rung up wrong, click **Return or void** on the same banner (see [Returns and voids](#returns-and-voids)).

## Pre-orders

When a customer comes to pick up a [pre-order](help:preorders), click **Pre-orders** at the top of the page. The number on it is how many pre-orders have stock set aside at the site. Pick theirs, check what's set aside and where, and take what's still to pay like any sale (see [Pick up at the counter](help:preorders#pick-up-at-the-counter)).

## Event entry fees

A customer who signs up for an [event](help:events) with an entry fee has a parked ticket with the fee on it. Resume it like any [parked sale](#park-a-sale), or click **Take payment** on the event's page. Paying the ticket confirms the seat. Taking the entry fee off the ticket gives the seat up, and so does returning it later.

## Gift cards

### Sell a gift card

1. Click **Sell a gift card**.
2. Choose **A card from the counter** and scan or type the number printed on the card, or choose **Make a new number**.
3. Type the **Amount** and click **Add to sale**.

The gift card is a line in the sale. It's never taxed or discounted, and it's loaded when the sale is paid. Selling a card that already exists tops it up. Gift cards don't expire.

### Check a balance

Click **Gift card balance**, type or scan the number, and click **Check**. You see the balance and every time the card was loaded or used. Administrators can also correct the balance (with a reason) or turn a card off: a disabled card can't be used or topped up.

## Returns and voids

Open the sale from the [Sales](help:sales) page's **Orders** board and click **Return or void**. Right after a sale, the **Return or void** button on the Counter page's banner opens the same dialog.

### Void a sale

A sale made today, with nothing returned yet, can be voided in one step: click **Void sale** and confirm. On a register, a cashier without **Void sales and refund counter returns** is asked for a [manager's approval](#manager-approval). Every copy goes back into stock and every payment goes back the way it was paid: cash and card are refunded, store credit goes back to the customer, gift card payments go back onto the card, and [reward points](help:rewards#returns-and-voids) go back to the customer. A gift card the sale loaded is unloaded again, so a sale whose new gift card has already been spent can't be voided. A return receipt opens for printing.

### Take a return

1. Under **What's coming back**, type how many copies of each item come back in **Return** (or click **Everything**).
2. Leave **Back into stock** ticked and check **Put back into**: it starts at the location the copies were sold from, else the site's intake location. In a box with lanes they go back into the lane they came from, or the first lane that takes them. A card sold from a binder goes back into its own pocket while that pocket is still empty, else it goes into the binder unplaced. Untick **Back into stock** for a copy that is damaged, kept by the customer or never came back: then only the money comes back.
3. Optionally type a **Reason**.
4. Under **Refund**, pick where the money goes in **Refund to**: **Cash**, **Card**, **Check**, **Store credit** (the customer's balance; not for walk-in sales), **Gift card** (type or scan its number) or **Other**. What was paid with [reward points](help:rewards#returns-and-voids) goes back as **Reward points**. The amount starts at what those copies paid, including their tax and their share of any discount. You can give back less (a restocking fee, for example), never more. Click **Split the refund** to give it back in more than one way.
5. Click **Take return**. A return receipt opens for printing.

Copies that come back are part of your stock again at what they cost you. Your realized profit loses the refunded money, and the cost of copies that went back into stock. A copy that wasn't restocked still counts as sold at its cost.

The order then lists its **Returns**: what came back, where it went, and how much was refunded and how. Click the receipt button on a return to print its receipt again. Gift cards can't be returned.

## Registers and PINs

A browser at the counter can be set up as a **register**. A register shows a lock screen where cashiers sign in by tapping their name and typing their PIN, so they can switch quickly between sales without typing passwords.

### Set up a register

1. On the browser at the counter, sign in as an administrator and open the Counter page.
2. Click **Set up as register**, give it a **Register name** (for example *Front counter*) and click **Set up**.

The register belongs to the site picked in the top bar. The header then shows **Register:** and its name; click it and choose **Stop using as register** to turn the browser back into an ordinary one. Administrators see every register, and can rename, move or remove one, on the **Administration** page, **Counter** tab (see [Set up the counter](#set-up-the-counter)).

### Sign in with a PIN

Each cashier sets their own PIN on their [Account](help:account#set-a-register-pin) page. Only people who can **Ring up sales** and have a PIN are listed on the lock screen.

1. Tap your name.
2. Type your PIN and tap **OK**.

A PIN only opens the counter (with pre-orders and help). Click **Sign in with a password** on the lock screen to use the rest of OmniCard. After five wrong PINs in a row, the person is locked out for 15 minutes; an administrator can clear a forgotten PIN on the **Users** tab.

Click **Lock** in the top bar when you step away. The register also locks itself after the minutes set in **Lock a register after** with nobody using it.

### Manager approval

On a register, a cashier who lacks the permission for something can ask a manager instead of being refused: changing a price, giving a discount or taking tax off, a discount over the limit, and voids and refunds. A **Manager approval** dialog opens: the manager taps their name and types their PIN, and the action goes ahead. The approval counts for that one action only.

Only people with the permission and a PIN are listed. Every approval is recorded in the [audit log](help:administration#audit-log) with both names.

## The register

The register keeps track of the cash drawer. Open it when you start selling, with the cash you start the day with, and close it when you stop, by counting the drawer. Every payment taken at the site while the register is open belongs to it: counter sales, partial payments on parked tickets, payments on manual orders, and refunds. A [tab](help:register#customer-tabs) paid over several days puts each payment in the shift that took it.

A strip at the top of the Counter page shows whether the register is open. Opening and closing it needs the **Open and close the register** permission.

![The register strip on the Counter page](counter-register.png)

1. Click **Open register**, type the **Opening float** (the cash in the drawer to start with) and click **Open register**.
2. While it's open, the strip shows when it opened, who opened it, the float and the number of sales.
3. Click **Cash in / out** to record cash that isn't a sale: a **Payout (paid from the drawer)** (say what it was for), a **Drop (to the safe or bank)** or **Paid in (cash added)**.
4. Click **X report** to print what's been taken so far. The register stays open.
5. Click **Close register**, count the cash in the drawer, type it in **Cash counted**, add **Notes** if you like, and click **Close register**.

![Closing the register with the cash counted](counter-register-close.png)

You count the drawer blind: the Counter page doesn't show the cash the drawer should hold until the register is closed. (Managers with the **Sales and stock reports** permission see it on the X report and on the Reports page.) Then the page tells you whether the drawer balances, or how much it's over or short, and the **Z report** opens for printing. The Z report lists the shift's sales, discounts, returns, net sales and tax, the payments by kind, and the drawer: the opening float, cash taken, cash refunds, cash paid in, payouts and drops, the cash expected, the cash counted and the difference. It prints on the receipt printer, like a receipt.

![A Z report](counter-z-report.png)

The cash expected is the opening float, plus cash taken (change already given back), minus cash refunds, plus cash paid in, minus payouts and drops. A closed shift keeps its figures. A site has one register: only one shift can be open at a time.

> [!TIP]
> Managers with the **Sales and stock reports** permission see every shift, with its count, on the [Reports](help:reports#register-shifts) page.

The register is optional. To make a site's counter sell only while its register is open, an administrator ticks **Open register to sell** for the site (see [Set up the counter](#set-up-the-counter)). Then the counter takes no payment, and gives no cash back, while the register is closed.

## Counter sales on the Sales page

A completed counter sale appears on the **Orders** board of the [Sales](help:sales) page as a **Completed** order. Click it to see who rang it up, its totals and how it was paid, and to print the receipt again. Its **Payments** list each payment with its date, who took it and its reference. Sales still in progress or parked only show on the Counter and the Register.

## Set up the counter

Administrators set the counter up in **Administration ▸ Counter**:

- **Sales tax**: each site's **Rate**, the **Name on the receipt**, whether **Prices include tax** (the shelf price already contains the tax, as with VAT), and whether singles and sealed products are taxed (**Tax singles**, **Tax sealed**). A department can charge its own rate instead of the site's: see [Departments](help:administration#departments).
- **Open register to sell**: in the same table, the sites whose counter sells only while the [register](#the-register) is open.
- **Singles' shelf price by condition**: the percentage of the market price an unlisted single sells for, per condition.
- **Registers and staff**: **Lock a register after** (minutes with nobody using it; 0 never locks) and the **Discount limit** (a percentage; bigger discounts need **Give discounts over the limit**; leave it empty for no limit).
- **Registers**: every browser set up as a register, with its site, when it was set up and when it was last used. Change a name or site here, or click **Remove** to stop it being a register (whoever is using it is signed out).

Roles get six permissions under **Sales · Counter**: **Ring up sales**, **Give discounts**, **Change prices**, **Void sales and refund counter returns**, **Open and close the register** and **Give discounts over the limit**. Without **Void sales and refund counter returns**, a user who can change orders can take copies back from a counter sale but can't give money back. See [Administration](help:administration#the-permissions).
