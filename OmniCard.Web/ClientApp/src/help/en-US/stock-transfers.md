# Transfers: move stock between your sites

A **transfer** sends stock from one of your sites to another and keeps track of it on the way. The sending site dispatches it, a courier or your own van carries it, and the receiving site counts it in. Open **Transfers** in the sidebar, under **Collection & Inventory**.

You can transfer anything in your stock: single cards, slabs, sealed product, and supplies, games and snacks.

Transfers are part of OmniCard Server and need at least two sites. If you have one, the page says **Configure at least two Sites in Settings to create Inter-Site Stock Transfers**. See [Sites](help:administration#sites). To move stock within one site, use [Locations](help:locations), Collection or Inventory instead.

![The Transfers page with its Incoming, Outgoing, In transit and History tabs](transfers-list.png)

## The tabs

- **Incoming:** transfers on their way to the site picked in the top bar, and requests it made. The number on the tab and in the sidebar counts those on their way.
- **Outgoing:** transfers the site is preparing or has sent, and requests from other sites waiting for it.
- **In transit:** everything on its way between sites.
- **History:** received and cancelled transfers.

Search finds a transfer by its number, courier, tracking number or an item on it. Scan the barcode on a packing slip to open its transfer.

## Send stock

1. Click **New transfer** and leave **Send stock** picked.
2. Pick **From site** and **To site**.
3. In **Add items**, search by name, number or set and click what to send. Or scan a barcode or card label: each scan adds a copy.
4. Set each **Quantity**. **Can send** leaves out copies on orders and copies held for customers.
5. Click **Create transfer**. It's a draft: nothing has left your stock yet, and nothing is set aside for it.
6. When the parcel is packed, click **Dispatch**, check how many of each item really go, fill in the courier, and click **Send**.

You can also start from what you're looking at. On Collection click **Select**, tick cards and click **Transfer to another site**. On [Inventory](help:inventory), open a product and click **Transfer to another site** on a lot.

![The New transfer dialog with a search for sleeves and one item added](transfers-new.png)

> [!NOTE]
> If a copy is listed for sale, OmniCard asks before it sends it. **End listings and send** takes the listing down first, on eBay too. When a copy shares its eBay listing with others that stay, end that listing yourself first.

Click **Packing slip** for a PDF to put in the box, with boxes to tick at both ends and lines to sign.

## Ask another site for stock

Click **New transfer**, pick **Request stock**, choose what you want from the other site and create it. Then click **Send request**. The other site gets a notification, decides how many of each item to send, and dispatches it.

## While it's on its way

Copies in transit belong to neither site's stock. They can't be sold, listed, held or shown to customers until they're received. They still count in your store's total value when **All Sites** is picked.

Inventory and Collection show **in transit** with the number of copies. Click it to see what they are and which transfer they're on.

If a transfer shouldn't have left, click **Call back**. Its copies go back where they came from. This needs its own permission. Listings that were ended stay ended.

## Receive a transfer

Open the transfer at the receiving site.

1. Scan each item, or type how many arrived. If the whole parcel is right, click **Everything arrived**.
2. Pick where each item goes, or pick one location for all of them in **Put everything in**. Only locations at your site that take that kind of item are offered.
3. Click **Complete**. The copies are in your stock with the cost and date they always had. A transfer is never counted as a sale or a purchase.

To stop halfway, click **Save progress**. Your counts are kept, and nothing is in stock until you complete the transfer.

![Receiving a transfer: everything counted, and one Catan missing](transfers-receive.png)

## When something is missing or extra

If fewer copies arrived than were sent, pick **Not in the shipment** or **Damaged on the way** and write what happened. OmniCard shows how many copies will be written off, and **Complete and write off** records them as [shrinkage](help:shrinkage) at their cost, at the sending site.

If more arrived, write a note. The extra copies are taken from what the sending site still has of that item. If it has none left, they are simply added to your stock.

The transfer is then **Received with differences**. Users who may call transfers back get a notification, and **Discrepancy summary** makes a PDF of what didn't match.

> [!TIP]
> Did a missing copy turn up later? Undo its write-off in [Reports ▸ Shrinkage](help:shrinkage) and the copy comes back into the sending site's stock.

## Who can do what

An administrator sets these for each role in **Settings ▸ Roles**. Every one also needs access to the site: write access to the sending site to dispatch or call back, and to the receiving site to request or receive.

| Permission | What it allows |
|---|---|
| **View transfers** | See the transfers of your sites, and what's in transit |
| **Create, request and dispatch transfers** | Make, change, send and cancel transfers that haven't left. You also see the names of all your store's sites, so you can pick where to send stock |
| **Receive transfers** | Count a transfer in. A shortage is written off, even without the permission for shrinkage |
| **Cancel transfers in transit** | Call back a transfer that's on its way |

> [!NOTE]
> A received copy is a new entry in your stock. If you printed a [card label](help:labels) for it before, print a new one: the old label's link stops working.
