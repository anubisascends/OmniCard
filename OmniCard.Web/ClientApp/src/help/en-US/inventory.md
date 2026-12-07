# Sealed inventory

Track sealed product such as booster boxes, packs, decks and bundles: what you have, what you paid, what it's worth, and where it's stored.

## What the Inventory page is for

The **Inventory** page (titled **Sealed Inventory**) holds unopened product. Individual cards (singles) don't live here. They're in your [collection](help:collection).

Inventory is organized in two levels:

- A **product** is the thing itself, such as "Bloomburrow Play Booster Box". It has a game, a type, set details, a UPC and a market price.
- A **lot** is a batch of that product you own: how many units, what each one cost, where they're stored and where they came from. One product can have many lots, for example a box bought at release and two more bought later at a different price.

Open it from the **Inventory** item in the navigation menu, or go to [Inventory](/inventory).

![The Sealed Inventory page with value totals and the product list](inventory-page.png)

> [!NOTE]
> If you don't see **Inventory** in the menu, ask an administrator for access.

## Read the page

At the top, three totals summarize all your sealed inventory:

| Total | What it shows |
|---|---|
| **Total Units** | How many sealed items you own, across every lot |
| **Cost** | What you paid, based on each lot's unit cost |
| **Market** | What the product is worth at its market price |

Below the totals, the product list shows one row per product:

| Column | Meaning |
|---|---|
| **Product** | The product name |
| **Type** | Case, Box, Pack, Deck, Bundle or Other |
| **Set** | The set code |
| **Qty** | Total units across all of the product's lots |
| **Market** | The market price of one unit |
| **UPC** | The product's barcode number, if you entered one |

Click a column header to sort by it.

### Filter by game

The product list follows the game selector at the top of the app. Pick a game to see only that game's products, or choose **All Games** to see everything. The three totals always cover your whole inventory.

### Filter by site

You only see sealed product stored in sites you have access to. A lot with no location counts as being in the **Default** site. A product whose lots are all in sites you can't see is hidden. A product with no lots at all is shown to everyone.

If you can see more than one site, the site selector at the top of the app narrows the page to one site. **Qty**, the three totals and each product's lots then count only that site. Products stored only at other sites are hidden. Choose **All Sites** to see everything you have access to.

To change or delete a lot you need write access to its site. Deleting a product deletes its lots in every site, so it needs write access to all of them.

## Add a new product

1. Click **New product**.
2. In **New sealed product**, enter a **Name**. It's the only required field.
3. Choose the **Game** and the **Type** (Case, Box, Pack, Deck, Bundle or Other). The game starts as the one picked in the game selector.
4. Optionally fill in **Set name**, **Set code**, **UPC** and **Market price**.
5. Click **Save**.

![The New sealed product dialog](inventory-new-product.png)

A new product has no units yet. Add a lot to record what you own.

> [!TIP]
> Enter the UPC from the box's barcode. It shows in the **UPC** column, so you can find a product by the number printed on the package.

## Add units you own (lots)

1. Click a product in the list. Its details panel opens on the right.
2. In the **Lots** section, click **Add lot**.
3. Fill in the lot:
   - **Quantity**: how many units are in this lot (at least 1).
   - **Unit cost**: what you paid for each one.
   - **Location (optional)**: where the product is stored. Click the box to pick one of your [storage locations](help:locations), or create one with **New location**.
   - **Source (optional)**: where you got it, such as a store name or "Preorder".
4. Click **Save**.

![A product's details panel with its lots](inventory-product-drawer.png)

The product's **Qty** and the page totals update right away.

> [!TIP]
> Bought the same product at different prices? Add a separate lot for each purchase. Your **Cost** total stays accurate, and each lot keeps its own source.

## Edit, move or remove a lot

In the product's details panel, each lot shows its **Qty**, **Cost**, **Location** (with its site underneath when you can see more than one) and **Source**, with buttons on the right.

- **Edit a lot**: click the pencil button, change the fields and click **Save**. Lower the **Quantity** after you open or sell some units.
- **Move a lot**: click the pencil button and pick a different **Location (optional)**. To clear it, click the **×** at the end of the box. The lot then shows as **— none —**, meaning it isn't stored anywhere in particular.
- **Delete a lot**: click the trash button and confirm. This removes the lot and its units for good.

## Edit or delete a product

At the top of a product's details panel:

- Click the pencil button (**Edit product**) to change the name, game, type, set details, UPC or market price.
- Click the trash button (**Delete product**) to delete the product. You're asked to confirm, because **this also deletes all of its lots**.

### Keep market prices current

The **Market price** of a sealed product is a value you enter. To keep the **Market** total meaningful, open **Edit product** and update the price now and then.

## Tips

- Use specific product names, including the set and product type (for example "Duskmourn Collector Booster Box"), so similar products are easy to tell apart.
- Use lots to tell purchases apart, and products to tell different items apart.
- To store sealed product next to your cards, create a location for it on the [Locations](help:locations) page, then choose it on each lot.
- Selling cards rather than sealed product? See [Sales](help:sales) and [eBay](help:ebay).
