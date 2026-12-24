# Purchasing

**Purchasing** is where you order sealed product from your distributors and receive it into stock. Each copy goes in at what it really cost, shipping and fees included. Set reorder levels on products and Purchasing shows what's running low, then puts the right quantities on draft orders for you. Its pages are **Purchase orders**, **Low stock** and **Suppliers**, under **Buying** in the sidebar.

Purchasing is part of OmniCard Server. OmniCard Personal doesn't have it.

## What you need

- **View purchase orders and low stock** to see orders, low stock and suppliers.
- **Manage suppliers, purchase orders and reorder points** to make and change orders, suppliers and reorder levels.
- **Receive deliveries** to receive stock on an order.

Purchase orders belong to a site. They follow the site picked in the top bar, and you can only change orders at sites you can write to. Suppliers are shared by every site. Only sealed products can be ordered: singles come in through [Intake](help:intake) and [Scanning](help:scanning).

## Suppliers

In **Buying ▸ Suppliers**, click **Add supplier** and enter its **Name**. **Contact name**, **Email**, **Phone**, **Account number** and **Notes** are optional. Click a supplier to edit it. A supplier that has purchase orders can't be deleted.

## Make a purchase order

1. In **Buying ▸ Purchase orders**, click **New purchase order**.
2. Pick the **Supplier**, or click **New supplier** to add one. If you have more than one site, pick the **Site** the stock is for.
3. Pick the **Receiving location**, where deliveries go unless you pick another place when receiving. You can leave it empty and pick a place each time.
4. Optionally enter a **Reference** (the distributor's order or invoice number), the **Expected** date, **Shipping**, **Fees** and **Notes**, then click **Save**.

The order opens as a **Draft**. Under **Lines**, search for a product by name, set code or barcode in **Add a product**, set **Qty** and **Unit cost**, and click **Add**. The unit cost starts at the last price you paid for the product. Adding a product that's already on the order adds to its line. Not in Inventory yet? Click **New product** to create it (you can link it to the sealed catalog there), and it's picked for you.

![A purchase order with lines and a delivery](purchasing-order.png)

When you've sent the order to the supplier, click **Mark ordered**. Use the pencil button on a line to change its quantity or unit cost, and the trash button to remove it.

### Landed cost

Shipping and fees are shared over the lines by value. The **Landed** column shows what each copy really costs: its unit cost plus the same percentage of shipping and fees as every other line. For example, 60 shipping on an order worth 1,000 adds 6% to every copy. Received copies go into stock at their landed cost, so your margins in [Reports](help:reports) are right.

## Receive a delivery

When a delivery arrives, open the order. You can receive in two ways:

- **Scan barcodes**: in **Receive**, put the cursor in **Scan or type a barcode** and scan each product with a USB scanner, or click the barcode button to use the camera. Each scan receives the **Qty** beside it on the line with that barcode.
- **Receive a line**: click the inbox button (**Receive**) on a line, set **Qty** and click **Receive**.

**Put into** starts at the order's receiving location; pick another place to put this delivery somewhere else. The place must be at the order's site and take the product's game; a box with lanes puts it in the right lane.

Each delivery is listed under **Deliveries** with when it arrived, how many, the unit cost, where it went and who received it. If customers have [pre-ordered](help:preorders) the product, the delivery's copies are set aside for them in the order they booked, and the page lists who they're for. The copies become a lot of the product, shown in [Inventory](help:inventory) with the source "PO #" and the supplier. More copies of the same line into the same place join that lot.

The order's status moves along by itself: **Partly received** when some copies have arrived, **Received** when all of them have. Receiving on a draft also marks it ordered.

> [!NOTE]
> More copies than ordered? You're asked first. Click **Receive anyway** to take them in.

### Short deliveries and cancelled orders

- If the rest is never coming, click **Close** on a partly received order. The missing copies stop counting as on order.
- **Cancel order** cancels a draft or ordered order that nothing has arrived on. **Delete** removes a draft or cancelled order that nothing has arrived on.
- Once an order is received or cancelled, only its notes can change.

## Reorder levels

Open a sealed product in [Inventory](help:inventory). Under **Reorder levels** there's a row for each site with what's **On hand** and **On order** there. Set:

- **Reorder at**: when stock at the site falls to this number or below, the product is low.
- **Order up to**: how many you want after reordering. It must be more than **Reorder at**.
- **Supplier**: who to reorder from. Leave **Whoever it was last bought from** to use the supplier of the last purchase order the product was on.

Click **Set** to save, or **Stop watching** to remove the levels for that site. A low product shows **Low**.

## Low stock and Reorder

**Buying ▸ Low stock** lists every product at or below its **Reorder at** level, fewest on hand first. **Suggested** is **Order up to** − **On hand** − **On order**, so copies already on an open order (draft included) aren't ordered twice. Copies customers have [pre-ordered](help:preorders) don't count as on hand: the **Pre-ordered** column shows them, and Suggested orders enough for them too.

![Low stock](purchasing-low-stock.png)

Click **Reorder** to order everything suggested, or tick some rows first and click **Reorder selected**. Each supplier gets one draft order per site, at the last price paid. If a draft to that supplier is already open, the lines are added to it. A new draft delivers to where that supplier's last order went. Products with no supplier yet are left out and named: set a supplier on their reorder level, or order them once by hand.

Check the drafts, then click **Mark ordered** on each one when you send it.

You can also put a **Low stock** widget on the [Dashboard](help:dashboard#add-a-widget).

## Related topics

- [Inventory](help:inventory): sealed products, lots and the sealed catalog.
- [Pre-orders](help:preorders): customers reserving sealed product before it arrives.
- [Reports](help:reports): sales, margins and sealed stock.
- [Administration](help:administration#the-permissions): who can do what.
