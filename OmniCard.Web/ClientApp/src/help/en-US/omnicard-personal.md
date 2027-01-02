# OmniCard Personal

OmniCard Personal is OmniCard for one person on one PC. It keeps your collection in files on your computer, so you don't need SQL Server or a sign-in. OmniCard Server is the version a shop or a group runs for many users.

## What's different

OmniCard Personal has the same collection, scanning, locations, binders, deck boxes, lists, trades, sales, eBay and [graded card](help:slabs) tools as OmniCard Server. These are left out because they only make sense with more than one person, or in a store:

- **Users and roles.** You are the only user, and you can do everything. There is no sign-in and no account menu.
- **Sites, and transfers between them.** Everything is in one place.
- **Intake, store credit, the reward program and the customer kiosk with its public browsing page.** Buying cards over the counter, customer points and letting customers browse are shop features.
- **Events.** Tournaments, sign-ups and their Google Calendar are for stores.
- **The register, the counter and pre-orders.** You can still sell with [orders and listings](help:sales).
- **Purchasing.** Purchase orders, low stock, reorder levels and suppliers are for stores that order from distributors. You add sealed product on the [Inventory](help:inventory) page.
- **Customer buy lists and holds.** Your own [Buy List](help:buy-list) is still there.
- **Shrinkage, and write-offs and gifts.** To take a card or box out of your collection, delete it. Your realized profit counts sales only.
- **The accounting export and the sales tax report.** Journals for QuickBooks or Xero and a tax summary to file are for stores. The other [reports](help:reports) are all there.
- **CardNexus.** Its connection, its orders, shipping them, listing copies on it, its offers and its financials are part of OmniCard Server. [eBay](help:ebay) works in both.
- **Correcting location movements.** You can see [what moved where](help:locations#location-movements), but not change the record.
- **SQL dashboard widgets.** The other [Dashboard](help:dashboard) widgets all work.

> [!NOTE]
> Did you use purchasing, customer buy lists or write-offs in an earlier version of OmniCard Personal? Those records are still in your data and come along when you [move to OmniCard Server](help:move-to-server). Copies that were held for a customer are free again.

OmniCard Personal only answers on this PC. Other computers and phones on your network can't open it.

When something goes wrong, the details are in the `logs` folder of your data folder.

## Install it

1. Download `OmniCard-Personal-…-Setup.exe` from the [OmniCard releases](https://github.com/anubisascends/OmniCard/releases) page.
2. Run it. It installs for your Windows account only, so it doesn't ask for an administrator.
3. OmniCard starts and opens in your browser.

> [!NOTE]
> The installer isn't signed yet, so Windows may say it "protected your PC". Choose **More info**, then **Run anyway**.

Prefer not to install? Download the `…-portable.zip` instead, unzip it anywhere and run `OmniCard.Personal.exe`.

## The OmniCard icon

While OmniCard is running, its icon sits in the notification area of the taskbar (you may need the **^** arrow to see it). Click it to open OmniCard in your browser. Right-click it for:

- **Open OmniCard**
- **Back up now**: makes a backup straight away (see [Backups](#backups)).
- **Create transfer file**: packs your collection to [move to OmniCard Server](help:move-to-server).
- **Open data folder**: shows where your collection is kept.
- **Check for updates**
- **Start with Windows**: starts OmniCard in the background when you sign in to Windows, so it's ready when you open it.
- **Quit**: stops OmniCard. Your browser tab stops working until you start it again.

Starting OmniCard again while it's running just opens it in your browser.

> [!TIP]
> In Edge or Chrome, use the browser's **Install** option (in the address bar or the menu) to give OmniCard its own window and a Start menu entry.

## Updates

OmniCard checks for a new version shortly after it starts and once a day after that, and downloads it in the background. When it's ready, a notification says so. The update installs the next time you quit OmniCard, or straight away if you choose **Restart to update** from the icon's menu. Your collection is backed up before an update changes it.

To remove OmniCard, use **Apps** in Windows Settings. Your data folder is kept, so reinstalling picks up where you left off; delete the folder yourself if you want it gone.

## First start

The first time you open OmniCard Personal, it has no card data yet, so it offers to download it:

1. Tick the games you collect.
2. Leave **Keep card data and prices up to date** on to update them every day at 6:00, or turn it off to update them yourself.
3. Choose **Download**.

The download carries on in the background, so you can choose **Continue** and start using OmniCard. Magic: The Gathering is the largest and takes the longest. Its progress is shown in [Administration](/settings/catalog) ▸ **Catalog Data**, where you can also change the games and the schedule later.

> [!TIP]
> Chose **Skip for now**? Download a game's cards any time from **Catalog Data** with **Download catalog**.

## Your data

Everything is kept in your data folder, `%LOCALAPPDATA%\OmniCard Personal`:

- `db\omnicard.db` holds your collection, locations, lists, sales and settings.
- `db\catalog-….db` holds each game's card data. It can always be downloaded again.
- `card-images`, `scans` and the other folders hold pictures.
- `backups` holds your backups.

## Backups

OmniCard Personal backs up your collection on its own:

- **Daily:** once a day. The last 14 are kept.
- **Safety:** before an update changes the database, and before a restore. The last 14 are kept.
- **Manual:** whenever you choose **Back up now**. These are kept until you delete them.

Manage them in [Administration](/settings/backup) ▸ **Backup**. A backup holds your collection, your settings and what OmniCard has learned from your scan corrections. Card data isn't included, because it downloads again.

> [!WARNING]
> Backups are kept on the same PC as your collection. Use **Download** to copy one to another drive or to cloud storage now and then, so you still have it if the PC fails.

### Restore a backup

1. In **Backup**, find the backup and choose **Restore**.
2. Choose **Restore and restart**.

OmniCard backs up how things are now, closes, and restores the backup as it starts again. The page reloads when it's back. Anything you changed after the backup was made is lost, except in the Safety backup made just before the restore.

To restore a backup file from somewhere else, such as one you downloaded, choose **Add a backup file…** first. It then appears in the list.

## Moving to OmniCard Server

Outgrown one PC? [Move to OmniCard Server](help:move-to-server) explains how to take your whole collection across with a transfer file.
