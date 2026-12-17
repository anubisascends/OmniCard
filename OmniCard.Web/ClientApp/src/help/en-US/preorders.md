# Pre-orders

**Pre-orders** let customers reserve sealed product before it arrives: a new set's booster boxes, a bundle, a deck. You book what they want, take a deposit if you like, and when the stock comes in OmniCard sets copies aside for them in the order they booked. They pay the rest when they pick it up at the [Counter](help:counter).

Pre-orders are part of OmniCard Server. OmniCard Personal doesn't have them.

## What you need

- **View pre-orders** to see pre-orders and **Pre-orders by product**.
- **Book and manage pre-orders** to book pre-orders, change them, take deposits, set stock aside and cancel them.
- **Ring up sales** to hand a pre-order over at the counter.
- **Change prices** to book a product at a price other than its shelf price.
- **Void sales and refund counter returns** to give money back when a pre-order is cancelled or was paid for twice.

Pre-orders belong to a site. The page follows the site picked in the top bar, and you can only change pre-orders at sites you can write to.

## Book a pre-order

1. Open **Sales ▸ Pre-orders**. If you have more than one site, pick the site in the top bar first.
2. Click **Book pre-order**.
3. Pick the **Customer**, or click **New customer** beside it to add one. A pre-order needs a name, so it can't be for the walk-in customer.
4. In **Product**, search by name, set code or barcode, set **Qty** and click **Add**. Only sealed products can be pre-ordered. Repeat for each product.
5. **Price each** starts at the product's shelf price. Without the **Change prices** permission you can only type a price when the product has none yet.
6. Optionally take a **Deposit (optional)**: pick how it was paid and type the amount. A deposit can be at most the pre-order's price before tax.
7. Add **Notes** if you like, and click **Book**.

The pre-order opens so you can check it. If free copies are already on hand, they're set aside straight away.

> [!NOTE]
> A pre-order doesn't show on the Orders board of the [Sales](help:sales) page, and its copies can't be sold to anyone else while they're set aside for it.

## Setting stock aside

Stock is given out in the order pre-orders were booked: the first customer to book gets the first copies.

- **Receiving a delivery** on a [purchase order](help:purchasing#receive-a-delivery) sets copies aside by itself. The page then lists who they're for, so you can put those copies to one side.
- **Set aside stock** on the Pre-orders page gives copies already on hand at the site to the pre-orders that are waiting, for example after you add stock by hand.

If set-aside copies go missing, are moved to another site or are sold, the pre-order goes back to waiting for them. When there aren't enough to go round, the pre-orders booked last give theirs up first.

![The Pre-orders page](preorders-list.png)

Each pre-order shows a status:

- **Waiting**: nothing is set aside yet.
- **Partly here**: some copies are set aside, the rest are waiting.
- **Ready**: everything is set aside.
- **Picked up** and **Cancelled**: finished.

Use **Show** to see **Open**, **Ready to pick up**, **Waiting for stock**, **Picked up or cancelled** or **All** pre-orders, and **Find a customer or product** to narrow the list.

## Change a pre-order

Click a pre-order to open it. Under **Items**, each product shows how many are set aside and where, how many are waiting, and how many are on order for the site (with the expected date of the purchase order).

- Change **Qty** or **Price each** and click **Save**, or click **Take off** to remove a product. Add another with **Add a product**.
- Under **Payments**, take a deposit with **Take deposit**, or take a payment off with the trash button.
- When everything is in, tick **Customer told it's in** once you've called them. The list shows a tick for those you've told.
- **Notes** are saved when you click away.

![A pre-order](preorders-drawer.png)

The tax shown is an estimate: tax is charged when the pre-order is picked up, at the site's rate then.

## Pick up at the counter

When the customer comes in, either:

- on the [Counter](help:counter) page, click **Pre-orders** (the number on it is how many are ready at the site) and pick theirs, or
- open the pre-order on the Pre-orders page and click **Pick up**.

The dialog shows what's set aside and where to find it, the total with tax, what was paid already and what's still to pay. Take payment just like a counter sale (see [Take payment](help:counter#take-payment)). With a [reward program](help:rewards), **Reward points** is one of the ways to pay (for everything but the tax), and the pickup earns points.

![Picking up a pre-order at the counter](preorders-pickup.png)

The pre-order becomes a completed counter sale: print its receipt from the banner, and return or void it like any other sale.

- **Not everything is in yet?** The customer takes what's set aside. The rest moves to a new pre-order that keeps its place in the queue, and any money paid beyond this pickup moves with it.
- **Paid more than it costs?** When nothing is left waiting, the extra is given back: pick how (cash, card, store credit or other). This needs the **Void sales and refund counter returns** permission.

If the site's counter only sells while the register is open, open the register first.

## Cancel a pre-order

Open the pre-order and click **Cancel pre-order**. If money was paid, type how much to **Give back** and pick **As** (cash, card, store credit or other). Whatever you don't give back is kept, as a forfeited deposit. Giving money back needs the **Void sales and refund counter returns** permission. Add a **Reason** if you like and click **Cancel pre-order**. The copies set aside go back to free stock.

## By product

**Pre-orders by product** (under **Sales** in the sidebar) adds up the open pre-orders per product and site: how many pre-orders, how many copies are pre-ordered, set aside and waiting, the free copies on hand, what's on order and when it's expected.

**Short** is waiting − free on hand − on order: order that many more to fill every pre-order. In [Buying ▸ Low stock](help:purchasing#low-stock-and-reorder), pre-ordered copies don't count as on hand, so Reorder orders enough for your shelves as well as your pre-orders.

## Related topics

- [Counter](help:counter): taking payment and the register.
- [Purchasing](help:purchasing): ordering and receiving sealed product.
- [Inventory](help:inventory): sealed products and their shelf prices.
