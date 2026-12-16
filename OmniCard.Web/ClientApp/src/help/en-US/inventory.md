# Sealed inventory

Track sealed product such as booster boxes, packs, decks and bundles: what you have, what you paid, what it's worth, and where it's stored.

## What the Inventory page is for

The **Inventory** page (titled **Sealed Inventory**) holds unopened product. Individual cards (singles) don't live here. They're in your [collection](help:collection).

Inventory is organized in two levels:

- A **product** is the thing itself, such as "Bloomburrow Play Booster Box". It has a game, a type, set details, a UPC, a market price and, if you like, your own shelf price. Link it to the sealed catalog and its market price keeps itself up to date.
- A **lot** is a batch of that product you own: how many units, what each one cost, where they're stored and where they came from. One product can have many lots, for example a box bought at release and two more bought later at a different price.

Open it from **Sealed & Lots** under **Collection & Inventory** in the sidebar, or go to [Inventory](/inventory).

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
| **Market** | The market price of one unit. A link icon means the price comes from the sealed catalog. |
| **Shelf price** | What you sell one for, if you set one |
| **UPC** | The product's barcode number, if you entered one |

Click a column header to sort by it.

### Filter by game

The product list follows the game selector at the top of the app. Pick a game to see only that game's products, or choose **All Games** to see everything. The three totals always cover your whole inventory.

### Filter by site

You only see sealed product stored in sites you have access to. A lot with no location counts as being in the **Default** site. A product whose lots are all in sites you can't see is hidden. A product with no lots at all is shown to everyone.

If you can see more than one site, the site selector at the top of the app narrows the page to one site. **Qty**, the three totals and each product's lots then count only that site. Products stored only at other sites are hidden. Choose **All Sites** to see everything you have access to.

To change or delete a lot you need write access to its site. Deleting a product deletes its lots in every site, so it needs write access to all of them.

## The sealed catalog

The sealed catalog is TCGplayer's list of sealed products for every game: booster boxes, packs, bundles, decks and cases, with their market prices. Linking one of your products to it fills in the product's details and picture, and keeps its market price current.

The catalog is downloaded per game in **Administration ▸ Catalog Data**, with **Sealed products**. Ask an administrator to run it, and to tick **Sealed products and their prices** under **Automatic updates** so prices stay current. See [Administration](help:administration#catalog-data).

## Add a new product

1. Click **New product**.
2. Click **Find in catalog**. In **Find in sealed catalog**:
   - Type part of the name or set, for example `bloomburrow collector`, or
   - Type or scan the barcode on the package. Click the barcode button to scan it with your camera, or use a USB barcode scanner in the **Search** box.
   - Change **Game** to search another game.
3. Click the product. OmniCard fills in the **Name**, **Type**, set details and **UPC**, and shows the product's market price. When you found it by scanning, the barcode you scanned is the one kept.
4. Optionally pick a **Department**. Left on **By type (TCG Sealed)**, the product counts under TCG Sealed. A department groups the product in [Reports ▸ Departments](help:reports#departments) and can give it its own tax rate at the counter.
5. Optionally enter a **Shelf price (optional)**: what you sell one for. Leave it blank to sell at the market price. A shelf price you type in is kept when you [reprice](help:pricing-rules#reprice-sealed-shelf-prices) unless you turn off **Keep this shelf price when repricing**.
6. Click **Save**.

![The New sealed product dialog with a Department picked](inventory-new-product.png)

If the product isn't in the catalog, skip **Find in catalog** and fill in the fields yourself: a **Name** is the only required field. Choose the **Game** and the **Type** (Case, Box, Pack, Deck, Bundle or Other), and optionally fill in **Set name**, **Set code**, **UPC** and **Market price**.

> [!TIP]
> If you scan a barcode the catalog doesn't know, OmniCard looks it up in a public barcode database and lists catalog products with a similar name.

A new product has no units yet. Add a lot to record what you own. Its details panel opens after you save. If the game selector at the top of the app is set to another game, a message says the product is hidden; click **Show** to switch to its game.

Each item is one product. If another product is already linked to the same catalog product, or already has the same barcode, **Save** is refused and names that product. Click **Open it**, then add a lot to it instead.

## Link products you already have

Products you added before the catalog was downloaded can be linked in one go.

1. Click **Link to catalog**.
2. Each of your unlinked products is listed beside the catalog product it most likely is. **Same barcode** means the UPCs match; **Name** and a percentage show how closely the names match. Weaker name matches start unticked.
3. Untick any wrong match, then click the **Link** button (it shows how many products it will link).

To link or change a single product, open it, click the pencil button (**Edit product**) and use **Find in catalog** or **Change**. **Unlink** stops the catalog from updating its price; the market price then becomes a value you enter again.

**Link to catalog** never suggests a catalog product that another of your products is already linked to.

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

- **Edit a lot**: click the pencil button, change the fields and click **Save**. Use it to correct a count. To record that you opened units, use **Open** instead.
- **Open units**: click the open-box button (**Open these (record what was inside)**). The [Open product](help:open-product) page opens with this lot picked, so you can say what was inside (packs, cards) and share its cost among them.
- **Remove units without a sale**: click the minus button (**Remove from inventory**) for a gift, a prize, damage or a loss. OmniCard keeps a record of who got it and why, at what it cost. See [Remove from inventory](help:open-product#remove-from-inventory).
- **Move a lot**: click the pencil button and pick a different **Location (optional)**. To clear it, click the **×** at the end of the box. The lot then shows as **— none —**, meaning it isn't stored anywhere in particular.
- **Delete a lot**: click the trash button and confirm. This removes the lot and its units for good.

## Sell sealed product

- **List a lot for sale**: click the price-tag button (**List for sale**) on a lot. Set how many units to list, the price (it starts at the shelf price, else the market price) and the channel, **Manual** or **TCGplayer**, then click **List for sale**. Listing part of a lot splits the listed units into a lot of their own. A listed lot shows its channel, units and price, and appears on the **Listings** tab of [Sales](help:sales#manage-listings). Sealed product can't be listed on eBay from here.
- **Sell without listing**: in an order, switch the add search to **In stock** and find the product by name, set or barcode. See [Add cards to an order](help:sales#add-cards-to-an-order). Set **Qty** to sell several units on one line.

When the order ships, the units leave the lot. A listing stays up for the units that are left.

## Order more from a supplier

To order sealed product from a distributor, receive it at what it really cost, and see what's running low, use [Purchasing](help:purchasing). A product's details panel shows its **Reorder levels** when you have a Purchasing permission.

## Edit or delete a product

At the top of a product's details panel:

- Click the pencil button (**Edit product**) to change the name, game, type, set details, UPC, market price (only when not linked) or shelf price, or to link the product to the catalog.
- Click the trash button (**Delete product**) to delete the product. You're asked to confirm, because **this also deletes all of its lots**.

### Keep market prices current

A product linked to the sealed catalog gets TCGplayer's market price every time the catalog's **Sealed products** update runs. Its details panel says when the price was last updated and shows its **Price history**: the market and low prices recorded at each update that changed them while you held units of it.

The market price of a product that isn't linked is a value you enter. To keep the **Market** total meaningful, link the product, or open **Edit product** and update the price now and then.

## Tips

- Use specific product names, including the set and product type (for example "Duskmourn Collector Booster Box"), so similar products are easy to tell apart.
- Use lots to tell purchases apart, and products to tell different items apart.
- To store sealed product next to your cards, create a location for it on the [Locations](help:locations) page, then choose it on each lot.
- Selling cards rather than sealed product? See [Sales](help:sales) and [eBay](help:ebay).
