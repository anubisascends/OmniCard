# Reports

**Reports** shows what you sold, who bought it, how you were paid and what stock has been sitting the longest. Every report follows the site picked in the top bar, and you can export most tables as a CSV file. Each report is its own item under **Reports** in the sidebar; the dates you pick stay put as you move between them. You need the **Sales and stock reports** permission.

## Pick the dates

At the top of the page, choose a range under **Dates** (**Today**, **This week**, **Last month** and so on), or type a **From** and **To** day. Both days are included. Days follow the server's clock: a sale at 11:30 PM counts on that day even if your browser is in another time zone.

The dates apply to **Sales**, **Departments**, **Payments**, **Register shifts**, **Write-offs & gifts**, **Shrinkage**, **Sales tax** and **Accounting export**. **Customer purchases** has its own **From** and **To**, which you can leave empty. **Stock aging** and **Sealed stock** always show stock as it is now, and **Pick reports** have no dates.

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
- **Shrinkage**: what stolen, lost or damaged copies cost, by when it happened (voided records left out). Split by channel or cashier, it's on the row with no channel or cashier. See [Shrinkage](help:shrinkage).
- **Profit**: margin + shipping charged − fees − postage − shrinkage.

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

A sale counts under the department it was sold under, so renaming or archiving a department doesn't change past sales. Use **Departments** to show **All**, **Active only** or **Archived only** departments (an archived department shows while it has sales in the dates), and **Paid with** to keep only sales paid at least partly by cash, card, store credit, gift card, reward points or another way. **Export CSV** downloads the table.

## Payments

**Payments** shows how you were paid in those dates: the money **Taken** and **Refunded** by cash, card, check, store credit, gift card, reward points and other payments. Cash is what stayed in the drawer, with change already taken off. Payments count on the day they were taken, which is how your bank and card statements count them too. Partial payments on a [customer's tab](help:register#customer-tabs) show here on the day they were taken, before the sale itself counts.

## Customer purchases

**Customer purchases** shows who bought what, one row per item sold. It starts with the newest purchases.

- Type in **Customer** to find a customer by name, email, phone or TCGplayer username.
- Type in **Product** to find a card or product by its name or set, or type or scan a whole UPC. You see everyone who bought it.
- Use both boxes together to see whether one customer bought a product. Each word you type must appear somewhere, in any order, and case doesn't matter.
- **From** and **To** limit the order dates. Leave them empty to search every order.
- **Orders** chooses which orders to show: **All but cancelled** (the default), **Shipped or completed**, **Not shipped yet**, **Cancelled only** or **All orders**.

Click a customer's name to see everything that customer bought. The search box becomes **Customer: name**; click its **×** to search again. Click the filter button next to a product to see everyone who bought it. Click a column heading to sort by it.

Each row shows the date, the customer, the product (with its set, condition, finish and language), how many copies, the price of one copy, the total after discounts and before tax, and the order with its channel and status. Click the order to open it, if you can see orders. Above the table you see totals for every item the search found, not just the page you're on: **Items**, **Orders**, **Customers**, **Copies**, **Returned** and **Total**.

> [!NOTE]
> A counter sale shows once it's paid for. A cart still being rung up doesn't. A sale to the counter's walk-in customer shows **Walk-in**. A pre-order that hasn't been picked up shows **Pre-order**. A voided sale shows **Voided** and a cancelled order's items are crossed out. Copies that came back show under the quantity as **returned**. An order imported from TCGplayer without its items is one row, **Imported order (items not recorded)**, which a product search can't find.

This report is on screen only: there's no PDF or CSV.

## Register shifts

**Register shifts** lists each time a [register](help:counter#the-register) was opened in the dates: when it opened and closed, who opened and closed it, the number of sales, the **Float**, the cash **Expected** and **Counted**, and the difference in **Over / short** (short in red). A register that's still open shows **Still open** and the cash it should hold now. Click the receipt button on a row to print its Z report (or X report, while it's open). This tab is part of OmniCard Server.

![The Register shifts report](reports-shifts.png)

## Stock aging

**Stock aging** shows copies in stock that aren't listed for sale, grouped by how long ago they came in: 0–30 days, 31–90 days, 91–180 days, 181–365 days, and over a year. Each cell shows the copies, then what they cost and their market value. Below is a list of the oldest unlisted copies, so you can price, list or move them.

Copies listed for sale, traded away or marked missing don't count. The report follows the game picked in the top bar.

To move old stock somewhere else, tick the items in **Oldest unlisted copies** (the box in the header ticks every item shown) and click **Generate Pick Report**. OmniCard saves them as a [pick report](#pick-reports) and downloads its sheet to print: the report's code with a barcode, then one line per item with a tick-box, how many copies, the product, where it is now, how many days it's been in stock and a blank to write its new place in. Copies listed for sale aren't on the sheet.

## Pick reports

**Pick reports** is where you check off a printed pick sheet once the items have moved. Scan the barcode on the sheet, or type its code (for example `PK-7KQ2MX`) in **Pick report code** and press Enter. A scan works even when no box is selected. Case, spaces and dashes don't matter, and you can leave off the `PK`. Without a code you see the recent pick reports; turn off **Only unfinished** to see the finished ones too.

An open pick report shows each line with where it was picked from, where its copies are **Now** (**Not moved yet**, **Moved** or **No longer in stock**), and how it was **Checked off**:

- **Move**: choose **Where they went**, tick lines and click **Move ticked**, or click **Move all remaining**. OmniCard moves the copies there, choosing the lane of a box with lanes for you. When only some of a lot's copies are on the sheet (others are listed for sale or on an order), just the sheet's copies move, into a lot of their own with the same tags. Copies already in that place are only confirmed there.
- **Confirm where they are**: for copies someone already moved on another screen. It records the place they are in now and moves nothing.
- **Skip**: leaves the copies where they are. Use it for copies that were sold or removed before you got to them.

**Undo** puts a confirmed or skipped line back to not checked. A line OmniCard moved can't be undone here: move the copies back from their location's page. The report shows **Partly checked** until every line is checked off, then **Completed**. **Download PDF** prints the sheet again.

> [!NOTE]
> Anyone who can see reports can make and open pick reports. Moving copies also needs the right to edit the collection (cards) or sealed inventory (sealed product), and to change the sites involved. You only see a pick report when you can see every site its items came from.

## Sealed stock

**Sealed stock** lists each sealed product in stock at each site, with its cost, shelf price, market price, how many sold there in the last 30 days and when it last sold. A product that sold out in the last 30 days stays on the list with **0** copies, so you know what to reorder.

## Write-offs & gifts

This report is part of OmniCard Server.

**Write-offs & gifts** lists copies that left without a sale in the dates, by when it happened: gifts, giveaways and prizes, theft, losses, damage, personal use and packs opened but not kept. Each row shows the reason, the product, where it was, how many copies, what they cost, what they were worth at market then, who got them and the note. The totals show the cost per reason, the amount these took out of your profit. They are also rows in the [Daily journal](#daily-journal).

Voided removals are struck through, marked **Voided** and left out of the totals. To void one made by mistake, click the undo button at the start of its row. See [Void a mistake](help:shrinkage#void-a-mistake).

## Shrinkage

This report is part of OmniCard Server. In OmniCard Personal, profit on the **Sales** report doesn't subtract shrinkage.

**Shrinkage** follows copies recorded as stolen, lost or damaged over time: totals per reason, a chart by day, week or month, the games and locations hit hardest, and every record, with CSV and PDF export. See [Shrinkage](help:shrinkage#reports-shrinkage).

Copies are removed with **Remove from inventory**. See [Open product and remove from inventory](help:open-product#remove-from-inventory).

## Daily journal

**Daily journal (CSV)** downloads one row for each sale, return, payment and refund in the dates, oldest first, for your accountant, and one for each refund CardNexus gave (**CardNexus refund**) and each cash payout, drop and cash paid in at a register. Sales and returns show net sales, tax, shipping and the total. Payments and refunds show how the money moved. Copies removed from inventory show as **Write-off** rows, or **Shrinkage** rows when they were stolen, lost or damaged, on the day it happened (voided ones are left out): the reason, product and note under **Reference**, who got them under **Customer**, and what they cost and were worth at market under **Cost** and **Market value**.

## Sales tax

This report is part of OmniCard Server and needs the **Accounting export and sales tax** permission.

**Sales tax** shows what the store owes for the dates, ready to copy into your tax return. The totals at the top are your own sales only: **Gross sales** (before tax, with shipping), **Refunds**, **Exempt and non-taxable**, **Net taxable sales** and **Net sales tax due**. Below them:

![The Sales tax report: totals, sales by rate and sales by department](reports-sales-tax.png)

- **By site and rate**: one row per site and tax rate, with sales that weren't taxed under **Untaxed**. OmniCard knows the rate you charged, not the county or city behind it, so a rate that covers several authorities is one row.
- **By department**: the same figures for each department.
- **Why sales weren't taxed**: tax-exempt customers, non-taxable items, a 0% rate, shipping, and orders that weren't rung up at the counter, which have no tax calculated.
- **Marketplace sales**: eBay, TCGplayer and CardNexus orders, kept out of the figures above because the marketplace collects that tax and pays it itself. **Tax remitted** is what eBay says it paid; for TCGplayer and CardNexus it says **Not reported**.

A refund counts in the period you made it, not the period of the sale. A ticket that isn't paid off yet isn't in the report. **Export CSV** has every table in one file, with a **Section** column: don't add up rows from different sections. **Export PDF** makes a summary to file with your return.

> [!NOTE]
> OmniCard adds up what it charged. It doesn't know your state's rules, so check with your accountant what counts as taxable before you file.

## Accounting export

This page is part of OmniCard Server and needs the **Accounting export and sales tax** permission.

**Accounting export** turns the dates into journal entries for your accounting program, so nobody has to type in register reports. Set up your [chart of accounts](help:administration#accounting) first.

1. Pick the dates, then **Entries**: **One per day**, **One per month** or **One per register shift**.
2. Pick the **File format**: **QuickBooks Online (CSV)**, **Xero (CSV)** or **Generic journal (CSV)** for any other program.
3. Check the entries and any warning. **Total debits** and **Total credits** always match.
4. Click **Export** and import the file. **Journal PDF** makes a copy to read or file; it doesn't count as an export.

![Accounting export: a balanced journal entry for one day, and the notice that Xero still needs account codes](reports-accounting-export.png)

In QuickBooks Online, choose **MM/DD/YYYY** as the date format when you import. For Xero, every account needs its code. Try your first file on a short range and look the result over before you import a whole month.

### What it checks

- **An account has no name**, or no code for Xero: the export waits until you set it.
- **Some of these dates were exported before**: importing the same dates twice counts them twice in your books. Tick **Only dates not exported yet** to leave those days out, or click **Export again** and confirm. **Earlier exports** at the bottom lists who exported what, and when. Exports in any format count.
- **A register is still open**, or the range includes today: more can still happen. Close the register and wait for the day to end before you export it.
- **Unfinished orders hold payments**: money on [customer tabs](help:register#customer-tabs) and other open orders goes to **Customer Deposits & Open Orders** until the sale is complete.

### What is posted where

- **Sales** post before discounts and tax, to the account of their [department](help:administration#accounting). Discounts, returns, sales tax and shipping each have an account.
- **Payments** post to the drawer, the card processor or another clearing account on the day they were taken.
- **Store credit** and **gift cards** are money you owe until they're spent.
- **eBay, TCGplayer and CardNexus** sales, fees and labels bought on eBay go through one clearing account. A refund CardNexus gave a buyer is posted as a return on the day OmniCard books it. Tax the marketplace collected isn't posted.
- **Inventory** goes up at cost for purchase orders received and cards bought at Intake, and down for sales and write-offs. A return puts its cost back only when the copy went back into stock.
- **Register counts** that are over or short, and cash moved between the drawer and the safe, are posted too.

Not posted: opening floats, stock you add by hand or by scanning, stock transfers between sites (copies missing on arrival are posted as a write-off at the sending site), trades, opened product, and postage other than labels bought on eBay. Changing an order after you exported its dates isn't noticed: export those dates again.

> [!NOTE]
> OmniCard has no consignment or case-rental feature, so it can't split a consigned sale into your commission and the consignor's share. If you sell those through a department of their own, you can post that department to **Consignor Payable**, **Consignment Commission Revenue** or **Vendor Case Rental Income**.

## Custom SQL reports

**Custom SQL reports** is for the report nobody built yet: write your own `SELECT` query against the OmniCard database, run it, keep it and print it. The dates at the top of the page don't apply here; put dates in the query.

1. Click **New**, enter a **Title** (and a **Description** if you like) and pick the **Database**: **OmniCard** (your collection, stock, sales and customers) or one game's card catalog.
2. Write the query in **SQL query**. Click **Tables** to see the tables you can read and their columns; click a name to put it in the query.
3. Click **Run query** (or press Ctrl+Enter). The result shows below as a table: click a column header to sort, and use the pages at the bottom for long results. Above the table you see how many rows came back and how long it took.
4. Click **Save report** (or press Ctrl+S) to keep it. Saved reports are listed on the left for everyone who can see reports.

To change a saved report, pick it on the left, edit it and click **Save**. **Delete report** removes it for everyone.

![Reports ▸ Custom SQL reports with a saved report's query and its result](reports-custom-sql.png)

**Download PDF** runs the query again and prints the result: the title, description, date and time, number of rows, and the table with its column headings on every page and page numbers at the bottom. With **PDF pages** on **Automatic**, a result with more than 6 columns prints sideways; pick **Portrait** or **Landscape** to choose yourself. **Export CSV** saves the same result as a CSV file.

Queries only read. A query must be one `SELECT` (it may start with `WITH`); anything that would change the database, more than one statement, or the table holding passwords is refused before it runs. Each run returns at most 5,000 rows and stops after 15 seconds, unless the server is set up otherwise (the line at the top of the page gives the limits); when there were more rows you see **Only the first 5,000 rows**. If the database doesn't accept the query, its error message is shown, so you can fix it. OmniCard Server takes SQL Server's T-SQL (`SELECT TOP 50 …`); OmniCard Personal takes SQLite's SQL (`… LIMIT 50`).

> [!NOTE]
> Writing, saving, changing and deleting reports needs the **Write custom SQL reports** permission. Anyone with **Sales and stock reports** can run, print and export the saved reports, but can't change their SQL.
