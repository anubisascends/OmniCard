# Shrinkage: stolen, lost and damaged stock

**Shrinkage** is stock that is gone without a sale because it was stolen, lost or damaged. OmniCard records each loss at what the copies cost, takes them out of your stock, subtracts their cost from your realized profit, and follows your losses over time so you can spot a problem early.

Shrinkage is a kind of [Remove from inventory](help:open-product#remove-from-inventory): a removal whose reason is **Stolen**, **Lost** or **Damaged**. Gifts, giveaways, personal use and packs opened but not kept are never counted as shrinkage.

Shrinkage is part of OmniCard Server. OmniCard Personal doesn't have it.

## Record shrinkage

You can record shrinkage from several places:

- **Collection:** click **Select**, tick the cards, then **Record shrinkage** in the selection bar. Each selected copy gets its own line.
- **A card's details panel:** click **Record shrinkage**.
- **Inventory:** click the warning button on a lot in a product's details panel.
- **Reports ▸ Shrinkage:** click **Record shrinkage**, find the copies by name, set, collector number, UPC or card label, tick them and click **Continue**.
- **A location audit:** pick **Record as stolen**, **Record as lost** or **Record as damaged** in **Cards not found** before you commit, and every card the audit didn't find is recorded. See [Record missing cards as shrinkage](help:location-audit#record-missing-cards-as-shrinkage).

In the **Record shrinkage** dialog:

1. Set how many copies to remove. With several lots, set a number for each (0 leaves a lot out).
2. Pick the reason: **Stolen**, **Lost** or **Damaged**.
3. Set **When it happened**. It starts at now. Reports and the profit count the loss on this date, so a loss you find out about later still lands in the right month.
4. Add a note if you like, such as *Water damage in binder 2* or *Missing after the weekend event*.
5. Click **Remove**.

![The Record shrinkage dialog for a booster pack: quantity, reason Stolen, when it happened, a note and what the copies cost](shrinkage-record.png)

The dialog shows what the copies cost and what they're worth at market today. Both are kept with the record, with where the copies were and who recorded it.

> [!NOTE]
> Only free copies can be recorded. Copies on an open order, held for a customer or at the kiosk, or listed for sale (on eBay, TCGplayer or by hand) are left out. End the listing or release the hold first.

> [!TIP]
> Copies with no purchase price count as $0. The report says how many records had no cost, so you know why a loss shows as $0.

## Shrinkage in your profit

On the [Dashboard](help:dashboard), **Realized Profit** is what your sales made after cost and marketplace fees, minus shrinkage. The **Realized P&L** table shows each line on its own:

| Line | What it is |
|---|---|
| **Sales proceeds** | What buyers paid for what you sold |
| **Cost of sold items** | What those items cost you |
| **Marketplace fees** | Fees on your orders |
| **Shrinkage (stolen, lost, damaged)** | What the stolen, lost and damaged copies cost |
| **Net realized profit** | Proceeds minus the three lines above |

You can also add **Shrinkage Loss** or **Copies Lost (Shrinkage)** totals as widgets.

## Reports ▸ Shrinkage

Open **Reports ▸ Shrinkage** in the sidebar. It follows the date range at the top of Reports and the site picked in the top bar.

![Reports ▸ Shrinkage: the totals per reason and the shrinkage over time, stacked by reason per month](shrinkage-report.png)

- **The tiles** show the total cost of shrinkage and the copies lost, the cost of each reason, and what the copies were worth at market.
- **Shrinkage over time** stacks the cost (or, with **Copies**, the number of copies) of each reason per day, week or month. Pick the size with **Rows**. A table under the chart shows the same numbers.
- **Games hit hardest** and **Locations hit hardest** list where the losses came from.
- **The list** shows every record: when it happened, the reason, the item, its game and location, the copies, the cost, the market value, the note and who recorded it.

![The games and locations hit hardest, and the list of records with a voided one struck through](shrinkage-ledger.png)

Narrow everything with **Reason**, **Game**, **Item type** (cards or sealed) and **Location**. **Export CSV** downloads the list for your accountant, and **Export PDF** prints the summary, the trend and the list.

## Void a mistake

If a record was made by mistake (the copies turned up, or the wrong card was picked), click the undo button at the start of its row in **Reports ▸ Shrinkage** or **Reports ▸ Write-offs & gifts**, say why, and click **Void**.

- The copies go back into stock: into the lot they came from if it is still there, otherwise into a new lot with the same condition, language, tags and cost, back in the same location (and binder pocket, if it is free).
- The record stops counting in the reports and in your profit.
- The record stays in the list, struck through and marked **Voided** with who voided it and why. Turn on **Show voided** to see voided records in Reports ▸ Shrinkage.

Voiding needs the **Remove from inventory** permission and write access to the site.
