# Open product and remove from inventory

Open sealed product into what was inside, so the packs from a box (and the cards from a pack) carry their share of what you paid. Take copies out of inventory without a sale, such as a gift, a prize or a damaged box, and keep a record of what they cost.

## Open sealed product

Open it from **Open product** under **Collection & Inventory** in the sidebar, or go to [Open product](/open-product/open). You can also click the open-box button (**Open these (record what was inside)**) on a lot in a product's details panel on the [Inventory](help:inventory) page.

1. In **Scan or search**, scan the product's barcode (or type its digits) and press Enter. Click the barcode button to scan with your camera; a USB barcode scanner works in the box too. You can also type part of the name.
2. When the barcode names a product you hold, it opens straight away. Otherwise click the product in the list.
3. Under **Which copies are you opening?**, pick the lot. The oldest lot with a free copy is picked for you. **Free** shows how many copies can be opened (see [Which copies can be opened](#which-copies-can-be-opened)).
4. Set **How many to open**. When the lot has no cost recorded, enter **What one cost** (0 if it was free).
5. Under **What was inside**, list what came out (see below).
6. Check the cost line at the bottom, then click **Open**.

OmniCard takes the opened copies out of their lot and puts what came out into new lots at their share of the cost. A summary shows each row with its cost per item.

Nothing changes until you click **Open**. To give up, click **Cancel**: what you entered is thrown away (it asks first if you changed anything) and you're back at **Scan or search**. To undo an opening you already made, see [History and undo](#history-and-undo).

## Say what was inside

Each row is one of:

- **A product**: click **Add a product** and pick it, for example the set's play booster pack. The search starts with the set code of the product you're opening, with packs first. If it isn't in Inventory yet, click **New product** to make it. Set how many are **In each** copy you're opening and where it **Goes to**: it starts as the location of the copies you're opening. Lanes of a box split into lanes are picked automatically.
- **Cards to scan**: click **Add cards to scan** and enter how many **Cards in each** copy you're opening. No lot is made for them. OmniCard works out what each card cost, so you can give that price to the cards when you scan them.

Quantities are per copy: opening 2 displays of 36 packs is one row of 36 packs, and the row shows **72 in all**. Changing **How many to open** changes the totals, not the rows.

Tick **Remember this as what one of these holds** to save the rows for this product. Next time you open one, the rows are filled in.

Add an optional **Note**, such as "box was short a pack".

## How the cost is shared

Pick how the opened cost is shared at the top of **What was inside**:

| Split | What it does |
|---|---|
| **Split evenly** | Every item that came out costs the same. A $165 display opened into 36 packs makes each pack cost $4.5833. |
| **Split by value** | Each item takes a share in proportion to its **Value each**, so a pricey box topper carries more of the cost than a pack. Each product row starts at its market price; give **Cards to scan** a value yourself. |

Costs are kept to four decimal places, so the new lots add back up to what you paid within a fraction of a cent. Shown amounts are rounded to cents.

> [!TIP]
> Costs carry down: open a case into displays, a display into packs, then a pack into cards, and each step shares the cost of the one before.

## Open a pack and scan its cards

1. Open the pack with one **Cards to scan** row, for example 14 cards.
2. The summary shows the cost of one card, such as **$0.36 per card**.
3. Click **Scan these cards**. The [Scan](help:scanning) page opens with a note naming the pack, and every new scan gets that price as its **Purchase price**.
4. Scan the cards and add them as usual. Close the note (**Stop using this price**) when you're done.

To open a pack whose cards you won't keep, such as one opened for a draft, use [Remove from inventory](#remove-from-inventory) with **Opened, not kept** instead.

## Which copies can be opened

Only free copies can be opened or removed. A copy isn't free while it is:

- on an open order or a pre-order,
- held by a customer at the [kiosk](help:kiosk), or
- listed for sale. End the listing first.

The lot list shows how many copies are on orders or holds and how many are listed. Single cards can't be opened.

## History and undo

**Opening history** (under **Collection & Inventory** in the sidebar) lists every opening at the site picked in the top bar: when, what was opened and its cost, what came out at what cost, and who opened it. On a row with cards, the camera button opens **Scan these cards** again.

Click **Undo** to take an opening back: the new lots are removed and the opened copies go back where they were, at their cost. Undo is offered only while nothing that came out has changed. Once a new lot has been sold, listed, opened, removed or recounted, the opening stays. Cards you already scanned from an opened pack stay in your collection after an undo.

## Remove from inventory

**Remove from inventory** is part of OmniCard Server. OmniCard Personal doesn't have it.

Use **Remove from inventory** when copies leave without a sale. Click the minus button on a lot in a product's details panel on the [Inventory](help:inventory) page, or **Remove from inventory** in a card's details panel in the [collection](help:collection).

1. Set how many copies to remove.
2. Pick **Why are they leaving?**:

| Reason | Use it for |
|---|---|
| **Gift** | Something you gave someone. Pick a customer in **Given to**, type a name, or click **Walk-in**, and say **Why?** |
| **Giveaway or prize** | Event prizes, promotions, giveaways. **Given to** is optional. |
| **Stolen** | Copies someone took. |
| **Lost** | Copies that are gone and you don't know where. |
| **Damaged** | Product you can't sell any more. |
| **Personal use** | Product you kept or played with yourself. |
| **Opened, not kept** | A pack or box opened and not stored, such as for a draft. |
| **Other** | Anything else. Say **Why?** |

3. Set **When it happened** (it starts at now). Reports count the removal on this date.
4. Click **Remove**.

The dialog shows what the copies cost (what the reports count) and what they're worth at market today. Both are kept with the record.

**Stolen**, **Lost** and **Damaged** are shrinkage: their cost comes off your realized profit and they show in **Reports ▸ Shrinkage**. **Record shrinkage** opens the same dialog with only those three reasons, and works on several cards at once from the collection's selection bar. See [Shrinkage](help:shrinkage).

Removed copies are listed:

- in **Reports ▸ Write-offs & gifts** (see [Reports](help:reports#write-offs-gifts)), with totals per reason,
- under the gift button (**Gifts**) on a customer's row in **Sales ▸ Customers**, for gifts and giveaways to that customer, and
- in the audit log as **Removed from inventory** (OmniCard Server).

> [!NOTE]
> A removal made by mistake can be voided from **Reports ▸ Write-offs & gifts** or **Reports ▸ Shrinkage**: the copies go back into stock and the removal stops counting, but stays on record. See [Void a mistake](help:shrinkage#void-a-mistake).

## Permissions

| Permission | What it allows |
|---|---|
| **Open sealed product** (Inventory) | Opening product and undoing openings. The Staff role has it. |
| **Remove from inventory (gifts, damage, losses)** (Inventory) | Removing copies. It gives value away, so it is a permission of its own. |
