# Move to OmniCard Server

When one PC isn't enough any more (a shop, a group, phones on the network), move your collection from [OmniCard Personal](help:omnicard-personal) to OmniCard Server. You make a **transfer file** in OmniCard Personal and import it on the server. Everything comes across as it was: the same cards in the same locations, binders, deck boxes, lists, trades and orders.

> [!NOTE]
> The import only works on a server that has **no collection yet**. It fills a new, empty OmniCard Server; it can't add to one that already holds cards.

## What moves across

- Your whole collection: cards and sealed products, locations and their lanes, binders and dividers, deck boxes, lists, the buy list, trades, tags and tag rules.
- Sales: listings, orders, customers and their history.
- Saved views, saved searches, your dashboard and your preferences.
- What OmniCard learned from your scan corrections, so the server matches your scans as well as your PC did.
- Scan pictures, scan batches, trade photos and the receipt logo.
- Your settings (sales, scan badges, scanner profiles, set codes, order import templates and so on). Where the server already has its own, the server's are kept.

What doesn't move:

- **Card data, prices and card art.** The server downloads them again.
- **Watched scan folders.** They're folders on your PC; set them up again on the server if you use them.
- **The eBay connection.** Connect eBay again in [Administration](/settings?tab=ebay) ▸ **eBay** on the server.
- **The update schedule for card data.** The server keeps its own.

## Make the transfer file (OmniCard Personal)

1. Open [Administration](/settings?tab=transfer) ▸ **Move to OmniCard Server**.
2. Choose **Create transfer file**. It takes a moment; a bar shows how far it has got. You can carry on using OmniCard meanwhile.
3. When it's ready, choose **Download** to save the file (it ends in `.omnicard`), or copy it from the `transfer` folder of your data folder.

You can also right-click the OmniCard icon in the taskbar and choose **Create transfer file**. When it's ready, the folder opens with the file selected.

> [!TIP]
> Make the transfer file just before you import it. Anything you change in OmniCard Personal afterwards isn't in it.

## Import it (OmniCard Server)

You need to be an administrator on the server.

1. Set up OmniCard Server and sign in. On a brand-new server the Dashboard asks whether you're moving from OmniCard Personal: choose **Import from OmniCard Personal**. Otherwise open **Administration** ▸ **Import from OmniCard Personal**.
2. Choose **Choose transfer file** and pick the `.omnicard` file.
3. Choose **Import**. The file uploads first, then the server imports it. If the upload stops part-way (the network drops), choose the same file again and **Resume** to carry on from where it got to.
4. When it's done, the server says what it imported. Download the card data for your games in [Administration](/settings?tab=catalog) ▸ **Catalog Data** so your cards show their details and prices.

The server's users and roles stay as they are. Everything that belonged to you in OmniCard Personal (saved views, searches, dashboard, preferences) becomes the importing administrator's.

If the import fails, nothing is imported into the collection and you can try again. If the server isn't empty, it lists what's already there.

> [!NOTE]
> Very large transfer files (over 32 GB) can't be uploaded. The person who runs the server can import them on the server itself with `OmniCard.DbMigrator import-package`; see the README.

Didn't have anything to move? Choose **Start fresh** on the Dashboard to put the offer away.

## Related topics

- [OmniCard Personal](help:omnicard-personal): the single-PC edition
- [Administration](help:administration): every Administration tab
