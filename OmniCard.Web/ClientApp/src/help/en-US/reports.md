# Reports

**Reports** shows what you sold, how you were paid and what stock has been sitting the longest. Every report follows the site picked in the top bar, and you can export each table as a CSV file. Each report is its own item under **Reports** in the sidebar; the dates you pick stay put as you move between them. You need the **Sales and stock reports** permission.

## Pick the dates

At the top of the page, choose a range under **Dates** (**Today**, **This week**, **Last month** and so on), or type a **From** and **To** day. Both days are included. Days follow the server's clock: a sale at 11:30 PM counts on that day even if your browser is in another time zone.

The dates apply to **Sales**, **Payments** and **Register shifts**. **Stock aging** and **Sealed stock** always show stock as it is now.

## Sales

**Sales** has one row per day, week or month (**Rows**), or one row for the whole range. Weeks start on Monday. Use **Split by** to break each row down by **Channel**, **Site**, **Game**, **Product type**, **Department** or **Cashier**. With **Cashier**, a return counts under whoever gave the money back.

![The Sales report](reports-sales.png)

The columns:

- **Orders** and **Items**: orders with something sold, and copies sold less copies returned to stock.
- **Gross sales**, **Discounts** and **Returns**: what the items sold for before discounts, the discounts, and the money given back for returns.
- **Net sales**: gross sales − discounts − returns. Every amount is before tax, even when your prices include tax.
- **Tax**: tax collected, less tax given back on returns.
- **Cost**, **Margin** and **Margin %**: what the copies cost you, and net sales − cost.
- **Gift cards sold**: money loaded onto gift cards. It isn't a sale yet: it counts when the card is spent.
- **Shipping charged**, **Fees** and **Postage**: from your orders, for online sales.
- **Profit**: margin + shipping charged − fees − postage.

When is something sold? When its stock leaves: when you complete a counter sale or ship an order. An order that isn't shipped yet isn't in the report. A return counts on the day it came back, so a sale last month returned today lowers today's sales.

> [!NOTE]
> Shipping, fees and the order count belong to a whole order, not one card. When you split by **Game** or **Product type**, they appear on a row marked —.

## Departments

**Departments** shows sales by [department](help:administration#departments) for the dates, with a **Total** row:

- **Transactions**: sales with something from the department.
- **Units**: copies sold, less copies returned to stock.
- **Gross sales**, **Discounts**, **Returns** and **Net sales**: as on the Sales report, before tax.
- **Tax collected**: the tax charged on the department's items, less tax given back on returns.
- **Share**: the department's part of all the net sales shown.

![Reports ▸ Departments with each department's sales, tax and share, and the Total row](reports-departments.png)

A sale counts under the department it was sold under, so renaming or archiving a department doesn't change past sales. Use **Departments** to show **All**, **Active only** or **Archived only** departments (an archived department shows while it has sales in the dates), and **Paid with** to keep only sales paid at least partly by cash, card, store credit, gift card or another way. **Export CSV** downloads the table.

## Payments

**Payments** shows how you were paid in those dates: the money **Taken** and **Refunded** by cash, card, store credit, gift card and other payments. Cash is what stayed in the drawer, with change already taken off. Payments count on the day they were taken, which is how your bank and card statements count them too.

## Register shifts

**Register shifts** lists each time a [register](help:counter#the-register) was opened in the dates: when it opened and closed, who opened and closed it, the number of sales, the **Float**, the cash **Expected** and **Counted**, and the difference in **Over / short** (short in red). A register that's still open shows **Still open** and the cash it should hold now. Click the receipt button on a row to print its Z report (or X report, while it's open). This tab is part of OmniCard Server.

![The Register shifts report](reports-shifts.png)

## Stock aging

**Stock aging** shows copies in stock that aren't listed for sale, grouped by how long ago they came in: 0–30 days, 31–90 days, 91–180 days, 181–365 days, and over a year. Each cell shows the copies, then what they cost and their market value. Below is a list of the oldest unlisted copies, so you can price, list or move them.

Copies listed for sale, traded away or marked missing don't count. The report follows the game picked in the top bar.

## Sealed stock

**Sealed stock** lists each sealed product in stock at each site, with its cost, shelf price, market price, how many sold there in the last 30 days and when it last sold. A product that sold out in the last 30 days stays on the list with **0** copies, so you know what to reorder.

## Write-offs & gifts

**Write-offs & gifts** lists copies that left without a sale in the dates: gifts, giveaways and prizes, damage, losses, personal use and packs opened but not kept. Each row shows the reason, the product, how many copies, what they cost, what they were worth at market then, who got them and the note. The totals show the cost per reason, the amount these took out of your profit. They are also rows in the [Daily journal](#daily-journal).

Copies are removed with **Remove from inventory**. See [Open product and remove from inventory](help:open-product#remove-from-inventory).

## Daily journal

**Daily journal (CSV)** downloads one row for each sale, return, payment and refund in the dates, oldest first, for your accountant, and one for each cash payout, drop and cash paid in at a register. Sales and returns show net sales, tax, shipping and the total. Payments and refunds show how the money moved. Copies removed from inventory show as **Write-off** rows: the reason, product and note under **Reference**, who got them under **Customer**, and what they cost and were worth at market under **Cost** and **Market value**.
