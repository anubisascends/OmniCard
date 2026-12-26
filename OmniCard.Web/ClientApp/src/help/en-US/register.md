# Register (touch point of sale)

The Register is the till built for a touchscreen: scan items with a barcode scanner without tapping anything first, ring up anything without a stock record by department, and take payment with one big button. It sells through the same sales as the [Counter](help:counter), so everything there (payments, receipts, the register drawer, returns) works the same way.

![The Register: the ticket, the department keypad and the total](register.png)

## How a sale works on the Register

1. Open [Register](/register).
2. Scan each item. It goes onto the **Ticket**.
3. For something without a barcode or stock record, tap its department, type the price on the keypad and tap **Add to ticket**.
4. Choose the customer, or leave it on **Walk-in**.
5. Tap **Pay**, add each way the customer pays, then tap **Complete sale**.
6. Tap **Print receipt** on the banner that appears.

> [!NOTE]
> The Register is part of OmniCard Server, like the Counter. If you don't see **POS Register** under **Sales** in the sidebar, ask an administrator for the **Ring up sales** permission. With more than one site, pick the site you're selling at in the top bar first.

## Scan items

With a USB or Bluetooth barcode scanner, just scan: you don't have to tap a search box first. The Register finds the item by its UPC or by its [card label](help:labels) and puts it on the ticket. The line flashes and a short beep plays. Scanning something already on the ticket adds one more of it, up to the copies that are free to sell.

A scan is only looked up when it isn't typed into a box. While you type in a box (the customer, a note) or a dialog is open, the scanner types into that instead.

When a scan finds nothing, a message says so and the ticket stays as it is. Tap **Search** to look the item up by name, or **Ring up by department** to sell it by department (the barcode is put in the note). When every copy of the item is already on a ticket, an order or held at the [kiosk](help:kiosk), a message says that instead.

To find an item without a barcode, tap **Find an item** and search by name, set, collector number or UPC, the same way as on the [Counter](help:counter#find-and-add-items).

## Ring up by department

Use **Ring up by department** for anything you don't track as stock: drinks, event entries, a box of bulk, an accessory you haven't entered.

1. Tap the department. It stays picked for the next item.
2. Type the price of one item on the keypad. Digits fill in from the right, so 5, 9, 9 is $5.99. Or tap a quick amount such as **$5.00**.
3. Change **Qty** with − and + if you're selling more than one.
4. Optionally type a **Note** (it's printed after the department's name, for example "Snacks & Drinks: Soda").
5. Tap **Add to ticket**.

The item is taxed at its department's own rate when the department has one (the tile shows it), else at the site's rate. Items in **TCG Singles** follow the site's **Tax singles** setting; every other department follows **Tax sealed**. Nothing comes out of stock for these items. On reports they count under their department; they have no cost.

Administrators add, rename and order the departments in **Administration** ▸ **Departments** (see [Departments](help:administration#departments)). Archived departments aren't offered.

## Change the ticket

Every line has big buttons:

- **−** and **+** change the quantity. Tap the number to type it on a keypad.
- **Price** changes the price of one. You can always change the price of an item rung up by department. Changing the price of a stock item needs the **Change prices** permission, as on the Counter.
- **Discount** takes money off the line (needs **Give discounts**).
- **Taxed** / **No tax** turns the line's tax off and on. Taking tax off counts as a discount.
- **Remove** takes the line off. It sits apart on the right so you don't tap it by mistake.

On a register, a cashier without a permission can ask for a [manager's approval](help:counter#manager-approval) instead.

## Customer, discounts and paying

The right-hand side shows the customer, the ticket's name, the totals and the **Pay** button:

- **Customer**: pick a customer, or tap the add-person button to add one. Leave it empty for a walk-in sale.
- **Name this sale**: a name that finds the ticket again when it's parked, such as "Alex's tab".
- **Redeem points**: with a [reward program](help:rewards#pay-with-points), the customer's level and points show here, and this pays with their points on a keypad.
- **% off** and **Amount off**: a discount on the whole sale, typed on a keypad. Tap **No discount** in that keypad to take it off.
- **No tax**: no tax on the whole sale.
- **Pay**: opens the payment dialog, the same as the [Counter's](help:counter#take-payment).

- **Partial payment**: takes part of what's due and leaves the ticket open (see [Customer tabs](#customer-tabs)).
- **Park sale**: puts the ticket aside and starts a new one. Once a ticket was parked before or has a payment on it, the button says **Repark ticket**.

**Void ticket** throws the sale away and frees its copies. It sits alone at the bottom, away from **Pay**.

**Sell a gift card** adds a [gift card](help:counter#gift-cards) to the ticket.

## Customer tabs

A customer can pay for a ticket bit by bit, over as many visits as they like. The items stay off the shelf, and nothing counts as sold until the sale is completed.

![A ticket with two payments on it: the balance due, the payment history and the Repark ticket button](register-tab.png)

### Take a partial payment

1. Tap **Parked** and pick the customer's ticket, or ring up a new one. Pick the customer and give the ticket a name, so it's easy to find again.
2. Add or remove items if you need to. Payments already made stay on the ticket.
3. Tap **Partial payment**.
4. Tap how they pay: **Cash**, **Card**, **Check**, **Store credit**, **Gift card**, **Reward points** or **Other**. Store credit and reward points show when the customer has some.
5. Type the amount, or tap **25%**, **50%**, **75%** or **All** of the balance. When the customer hands over more cash than they're paying, tap **Handed over** and type what you got: the change to give back shows.
6. For a check or a card you can type its number or the last four digits. A gift card needs its number.
7. Tap **Take** with the amount on it.

![The partial payment keypad with half the balance picked](register-partial-payment.png)

The payment is recorded at once, in the register that's open now. Store credit, gift card money and reward points are used at once too. Then tap **Print tab receipt** for the customer's slip, and **Repark ticket** to put the ticket back. When nothing is left to pay, the button is **Complete sale** instead.

You can't take more than what's due. Only cash can be more: the rest is change.

### Apply store credit

With a customer on the ticket, **Available store credit** shows above the **Pay** button. Tap **Apply** with the amount on it to use all of it, or as much as is left to pay. Tap **Other amount** to use part of it. It's recorded as a payment on the ticket at once, and the customer pays the rest any other way. To take it back, **Void** the payment.

![The store credit left and its buttons above Pay, with part of it already on the ticket](register-store-credit.png)

### Find a tab

**Parked** lists every ticket put aside at the site. Type a customer's name, the ticket's name or its number to find one. A ticket with payments on it is marked **Partially paid** or **Paid in full**, and shows what was paid and what's left.

![Parked sales with a partly paid tab, a paid one and an unpaid one](register-parked.png)

A parked ticket with nothing paid on it is thrown away after a day. A tab waits for its customer, however long that takes.

### Payment history and the tab receipt

An open ticket with payments shows its **Payment history**: how each was paid, when, by whom and with what reference. **Print tab receipt** prints a slip headed **OPEN TAB / PARTIALLY PAID**, with the items, the total, every payment with its date, the total paid to date and the remaining balance due.

### Take back a payment

Tap **Void** next to a payment to take it back, then **Void payment**. Cash, card and check money goes back to the customer. Store credit, gift card money and reward points go back where they came from. The payment stays in the history, marked as voided. This needs the **Void sales and refund counter returns** permission, or a [manager's approval](help:counter#manager-approval) on a register.

If you take items off and the ticket comes to less than was paid, it can't be parked or completed until that's settled: add items, or tap **Give back** and pick how the customer gets the difference.

**Void ticket** on a tab first shows every payment that goes back, and asks you to confirm. The voided ticket stays on the [Orders](help:sales) board under **Cancelled**, with its payments.

### When two registers open the same ticket

Only one can change it at a time. If the ticket changed at another register since you opened it, your change is refused and the ticket is loaded again. Check it and try again.

## Receipts, returns and the drawer

After a sale, the banner shows the change to give back and **Print receipt**. **Return or void** opens the [return dialog](help:counter#returns-and-voids). An item rung up by department can be refunded, but there's nothing to put back into stock, so it never goes back on a shelf.

The register strip at the top opens and closes the cash drawer, exactly as on the [Counter](help:counter#the-register).

## Register or Counter?

Both sell the same way and share the same sales: a sale started on one can be finished on the other in the same browser. Use the Register on a touchscreen or with a barcode scanner. Use the [Counter](help:counter) at a desk with a keyboard and mouse, when you mostly search for items, or to hand out [pre-orders](help:preorders). Tap **Counter view** to switch.
