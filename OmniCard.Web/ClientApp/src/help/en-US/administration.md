# Administration

Depending on your access, the Administration page is where you manage users, roles, sites, catalog data and OmniCard's settings. To change your own email or password, use [Your account](help:account) instead. This topic explains every section and who can see it.

## Open Administration

Open the **Administration** group in the sidebar and click a section. Everyone has some sections, but you only see the ones your account allows. Administrators can also open **Account ▸ Manage users** from the top bar to jump straight to the **Users** section.

![The Administration group open in the sidebar, with the Catalog Data section showing](administration-tabs.png)

| Section | What it's for | Who sees it |
|---|---|---|
| **Sales** | Where picked sale cards are moved | People with the Settings view permission |
| **Receipts** | Store details and layout for printed receipts | People with the Settings view permission (only administrators can change it) |
| **Scan Badges** | Value badges on the Scan page, plus watched scan folders | People with the Settings view permission (badges and folders can only be changed by administrators) |
| **Tag Rules** | Searches that tag matching cards when they're scanned or imported | Administrators only |
| **Pricing Rules** | Rules that price listings, sealed shelf prices and the counter's unlisted singles; the automatic reprice ([Pricing rules](help:pricing-rules)) | Pricing rules and reprice |
| **Labels** | Label templates for printing card-holder labels | People with the Print labels or Manage label templates permission (only Manage label templates can change them) |
| **Departments** | The store's departments (TCG Singles, TCG Sealed, Accessories…) and their tax rates | Administrators only |
| **Location types** | What locations are called and the departments each type takes | Administrators only |
| **Deck Types** | Deck formats and their rules | People with the Deck Types view permission |
| **Appearance** | Card preview size | Everyone |
| **Catalog Data** | Download card catalogs, prices and artwork | People with the Catalog Data view permission |
| **Slab Verification (PSA)** | The PSA API token that checks graded cards' certification numbers ([Graded cards](help:slabs)) | People with the Settings view permission (changing it needs Settings edit) |
| **eBay** | Connect eBay and set seller details | People with the eBay view permission |
| **CardNexus** | Connect your CardNexus seller account ([CardNexus](#cardnexus)) | People with the Settings view permission (changing it needs Settings edit; OmniCard Server) |
| **Roles** | Permission bundles | Administrators only |
| **Sites** | Major physical places and who can see them | Administrators only |
| **Kiosk** | The customer kiosk: what customers can browse, and the kiosk devices | Administrators only |
| **Intake** | Buying singles: cash and trade percentages, condition, bulk, rounding, intake location, customer view | Administrators only |
| **Counter** | Selling at the till: each site's sales tax, unlisted singles' price by condition, register locking, the discount limit and the registers | Administrators only |
| **Reward Program** | Points for what customers buy: what departments earn, what points are worth, and the levels ([Reward program](help:rewards)) | Administrators only |
| **Users** | Every account: add, edit, require password resets, clear PINs, delete | Administrators only |
| **Audit log** | Price changes, discounts, voids, refunds, balance changes, register counts and reprices | **Read the audit log** permission |
| **Backup** | Back up and restore your collection | OmniCard Personal only |
| **Move to OmniCard Server** | Make a transfer file to [move to OmniCard Server](help:move-to-server) | OmniCard Personal only |
| **Import from OmniCard Personal** | Import a transfer file into a new, empty server ([Move to OmniCard Server](help:move-to-server)) | Administrators only (OmniCard Server) |
| **Reset Collection** | Remove the whole collection to start over, keeping sales data | Administrators only |
| **Components** | Software versions and licenses | Everyone |

Each section has its own address, so you can bookmark one. Older links to a section (ending in `?tab=`) still open it. On a phone, tap **More** in the bottom bar to reach the sidebar.

## Users

Only administrators see this section. It lists every account, with each person's **Username** (and email, if they have one) and **Role**.

- **system** marks the built-in Admin account. It can't be deleted and always has full access, but you can require a password reset for it.
- **awaiting password** means the person hasn't used their setup key yet, so they can't sign in until they do.
- **custom** means the person has extra permissions given or taken away on top of their role.
- **PIN** means the person can sign in at a [register](help:counter#registers-and-pins) with a PIN. Click the clear-PIN button to remove a forgotten PIN; the person sets a new one on their Account page.

![The Users section with the list of accounts](administration-users.png)

### Add a user

You don't choose the new person's password. You give them a **setup key**, and they choose their own password the first time they sign in.

1. Click **Add user**.
2. Enter a **Username**.
3. Optionally enter an **Email (optional)**. The person can then sign in with their email instead of their username. Each email can belong to only one account.
4. A **Setup key** is filled in for you. Click **Generate** for a different one, or type your own: 6 to 64 letters or numbers, with no spaces or symbols. Capitals don't matter.
5. Choose a **Role**. If you leave it as **No role**, the new user gets the *Viewer* role, which can look at everything but change nothing.
6. Tick **Administrator (full access)** instead if this person should be able to do everything, including managing users.
7. Click **Create**.
8. Give the person their username and setup key, in person or by a message only they can read. Use the copy button next to the key to copy it.

The new account shows **awaiting password** until the person signs in with the key and chooses a password.

### Change what a user can do

1. Click the **Edit user** button (pencil) on the user's row.
2. Change or clear the **Email (optional)** if needed.
3. Tick or untick **Administrator (full access)**. Administrators skip roles and permissions entirely. The built-in Admin account is always an administrator.
4. For everyone else, choose a **Role**.
5. Under **Also allow (grant)**, tick extra permissions this person should have beyond their role.
6. Under **Never allow (deny)**, tick permissions to take away from this person even if their role includes them.
7. Click **Save**.

Changes take effect straight away. The person doesn't need to sign out and back in. Their sidebar updates the next time they move to another page.

### Require a password reset

Use this when someone has forgotten their password, or you think someone else knows it. You never see or set their new password.

1. Click the **Require password reset** button (key) on the user's row.
2. A **Setup key** is filled in for you. Click **Generate** for a different one, or type your own.
3. Click **Require reset**. The person's current password stops working straight away, and their row shows **awaiting password**.
4. Give them the setup key. The next time they sign in, they enter it and choose a new password.

> [!NOTE]
> If someone enters the wrong setup key 5 times, the key stops working. Require a password reset again to give them a new one.

> [!WARNING]
> Requiring a reset doesn't sign the person out of browsers where they're already signed in. They stay signed in there until they click **Sign out** or their session ends.

### Delete a user

Click the **Delete user** button (bin) on the row and confirm. The built-in Admin account can't be deleted.

## Roles

A role is a reusable bundle of permissions you assign to users. Only administrators see this section.

OmniCard comes with three built-in roles. You can change their permissions, but you can't rename or delete them.

| Role | What it allows |
|---|---|
| **Administrator** | Every permission |
| **Viewer** | Looking at every section, without changing anything. New users get this role by default |
| **Staff** | Everyday work: viewing everything, scanning, editing cards, creating locations, lists, trades, imports, orders and listings. No deleting, no settings and no answering of CardNexus offers |

### Add or edit a role

1. Click **Add role**, or the **Edit** button (pencil) on a role's row.
2. Enter a **Name**. Built-in roles keep their name.
3. Tick the permissions the role should have. Ticking a section's heading ticks every permission in that section.
4. Click **Save**.

To delete a role you created, click its **Delete** button (bin). People who had that role keep any permissions given to them personally, but lose the role's permissions.

### The permissions

Permissions are grouped by section. Most sections have **View**, plus actions such as **Create**, **Edit** and **Delete**.

| Section | Permissions |
|---|---|
| Dashboard | View, Write SQL widgets ([SQL widgets](help:dashboard#sql-widgets)) |
| Scan | View, Commit scans, Upload zip batches ([Upload a zip of scans](help:scan-batches#upload-a-zip-of-scans)) |
| Collection | View, Edit, Delete, Export |
| Locations | View, Create, Edit, Delete |
| Binder | View, Edit |
| Sets | View, Export want list |
| Inventory | View, Create, Edit, Delete |
| Purchasing | View purchase orders and low stock, Manage suppliers, purchase orders and reorder points, Receive deliveries ([Purchasing](help:purchasing)) |
| Transfers | View, Create, request and dispatch, Receive, Cancel in transit ([Transfers](help:stock-transfers)) |
| Lists | View, Create, Edit, Delete, Commit to collection |
| Trades | View, Create, Finalize, Cancel |
| Labels | Print labels, Manage label templates |
| Import | Run import |
| Export | Run export |
| Sales · Orders | View, Create, Edit, Delete, Import orders, Ship (scan labels) |
| Sales · Customers | View, Create, Edit, Delete, Adjust store credit and reward points |
| Sales · Listings | View, Create, Edit, Delete, Pick / mark picked, Answer CardNexus offers ([CardNexus offers](help:sales#answer-cardnexus-offers)) |
| Sales · Pricing | Pricing rules and reprice ([Pricing rules](help:pricing-rules)) |
| Sales · Kiosk | View pick-list queue, Fulfill pick lists |
| Sales · Counter | Ring up sales, Give discounts, Change prices, Void sales and refund counter returns, Open and close the register, Give discounts over the limit ([Counter](help:counter)) |
| Sales · Pre-orders | View pre-orders, Book and manage pre-orders ([Pre-orders](help:preorders)) |
| Events | View events and rosters, Sign up and check in players, Create and manage events ([Events](help:events)) |
| Intake | Scan and quote, Buy cards, View history |
| Reports | Sales and stock reports ([Reports](help:reports)), Accounting export and sales tax ([Accounting export](help:reports#accounting-export)) |
| Audit log | Read the audit log ([Audit Log](#audit-log)) |
| Settings | View, Edit |
| Deck Types | View, Edit |
| Catalog Data | View, Refresh |
| eBay | View, Manage / connect |

Managing users, roles, sites, gift card balances and the customer kiosk's, intake's, counter's, events' and reward program's settings isn't a permission. Only administrators can do it.

## Sites

A site is a major physical place, such as a home, a shop or a storage unit, that holds many locations. Use sites when several people share one OmniCard and shouldn't all see everything. Only administrators see this section.

The **Default** site is always visible to every user and holds every location that isn't assigned elsewhere, including Bulk. It can be renamed but not deleted, and it has no access list.

### Add or edit a site

1. Click **Add site**, or the **Edit** button (pencil) on a site's row.
2. Enter a **Name**, for example "The Shop", and an optional **Description**.
3. Click **Save**.

New locations are created in a site from the [Locations](help:locations) page. You can also move an existing location to another site there.

### Choose who can see a site

1. Click the **Who can see this site** button (people icon) on the site's row.
2. For each role and each user, choose **None**, **Read** or **Write**:
   - **Read** lets them browse and search the site's locations and cards, and add those cards to lists.
   - **Write** also lets them change those locations and cards, as far as their normal permissions allow.
3. Click **Save**.

A person gets the higher of their own level and their role's level. Administrators always see every site.

![Choosing who can see a site, with None, Read and Write for each role and user](administration-site-access.png)

### Delete a site

1. Click the **Delete** button (bin) on the site's row.
2. If the site has locations, choose a site under **Move its locations to**. Its locations and all their cards move there.
3. Click **Delete**.

If the other site already has a location with the same name and game as one being moved, nothing is deleted and the message names the locations. Rename them, or move them to another site, and try again.

## Kiosk

Only administrators see this section. It sets up the [customer kiosk](help:kiosk): whether kiosks are open, which locations customers can browse, the idle timeout, whether prices and graded cards are shown, and the welcome message. Below the settings, **Kiosk devices** lists every device set up as a kiosk, with **Revoke** to lock one out.

## Intake

Only administrators see this section. It sets how [intake](help:intake) prices the cards you buy from sellers: the cash and trade percentages, the condition adjustment, bulk handling, rounding, the intake location bought cards go into, and what the seller sees on the customer view.

## Counter

Only administrators see this section. It sets each site's sales tax for [counter sales](help:counter): the rate, the name printed on the receipt, whether shelf prices include the tax, whether singles and sealed products are taxed, and whether the site's counter sells only while its register is open (**Open register to sell**). It also sets the percentage of the market price an unlisted single sells for at the counter, per condition, how soon an idle register locks, the **Discount limit**, and lists the browsers set up as registers. See [Set up the counter](help:counter#set-up-the-counter).

## Reward Program

Only administrators see this section. It turns the [reward program](help:rewards) on and sets what each department earns, what points are worth when customers pay with them, and the levels. See [Set up the program](help:rewards#set-up-the-program).

## Audit Log

People with the **Read the audit log** permission see this section. It records what staff did that you may want to check later:

- **Price changed** and **Discount**: a price changed at the counter, and discounts given with a manager's approval or over the **Discount limit**.
- **Void** and **Refund**: voided sales, returns that gave money back and refunds on cancelled pre-orders.
- **Store credit adjusted**, **Gift card adjusted** and **Reward points adjusted**: balances changed by hand.
- **Signed up at kiosk**: a new customer [created their own account](help:kiosk#new-customers-create-their-own-account) at the kiosk.
- **Kiosk PIN** and **Address changed at kiosk**: a customer's [kiosk PIN](help:kiosk#customer-accounts) set (by you or with an emailed code), changed, removed or locked after wrong tries, and customers changing their own address. The entry never holds the PIN or the address.
- **Reward level changed**: a customer's [reward level](help:rewards#a-customers-points) set by hand.
- **Register closed** (with what the drawer was over or short) and **Cash in/out**.
- **Reprice**: each applied [reprice](help:pricing-rules), by hand or automatic.
- **PIN locked out**, **PIN cleared**, **Register set up** and **Register removed**.

Each entry shows when it happened, who did it and who approved it, the site, the order and customer, the amount and the reason. Click the arrow at the end of a row for the details.

Pick **From** and **To** days, **What**, **Who** (the person who did it or approved it), an **Order #**, or type in **Search** to narrow the list. It follows the site picked in the top bar. Click **Download CSV** for the same entries as a spreadsheet.

## Catalog Data

OmniCard recognizes and prices cards using a catalog for each game, stored on the server. This section refreshes those catalogs. You need the Catalog Data view permission to see it, and the Refresh permission to run anything.

![The Catalog Data section with the job buttons, Languages to download, and the Automatic updates schedule](administration-catalog-data.png)

### Refresh a catalog

1. Choose a **Game**.
2. Click one of the jobs:
   - **Download catalog** gets the latest card list, including new sets. Run this first on a new server, and again when a new set comes out.
   - **Update prices** refreshes market prices.
   - **Recompute hashes** rebuilds the image fingerprints OmniCard uses to recognize scanned cards. It only processes cards that don't have one yet. **Download catalog** already does this for new cards, so you'll rarely need it on its own.
   - **Download artwork** saves a copy of every card image on the server, so pictures load quickly and don't depend on outside websites.
   - **Sealed products** downloads the game's sealed products (booster boxes, packs, bundles, decks and cases) with their TCGplayer prices, and updates the market price of every product on the [Inventory](help:inventory) page that's linked to one. Run it once per game before linking products, then keep it current with **Automatic updates**.
3. Watch the progress message. When it finishes, the job appears under **Recent** with ✓ if it worked or ✗ and an error message if it didn't.

Only one job runs at a time, for all games. While a job is running, the buttons are greyed out. Large catalogs, especially Magic: The Gathering, can take a long time.

> [!NOTE]
> A job that finishes very quickly hasn't necessarily failed. If nothing has changed since the last run, there's little to do. Check the ✓ under **Recent**.

Magic: The Gathering cards come from Scryfall. Every other game comes from TCGCSV, a copy of TCGplayer's data that's refreshed once a day.

### Automatic updates

Below the jobs, **Automatic updates** keeps the catalogs current without anyone clicking a button. Everyone who can see this section can see the schedule and how the last run went, but only administrators can change it.

1. Turn on **Update catalogs automatically**.
2. Under **Run at**, pick a time and click **Add time**. Add more than one time if you like. Times are in the server's time zone, which is shown under the times.
3. Under **On**, tick the days to run.
4. Under **Games**, tick the games to update.
5. Under **Update**, tick any of **Card data (new sets and cards)**, **Prices** and **Sealed products and their prices**.
6. Click **Save schedule**.

At each time, OmniCard updates each ticked game in turn: card data first, then prices, then sealed products. These are the same jobs as **Download catalog**, **Update prices** and **Sealed products**, and they show under **Recent** marked "(scheduled)". If someone is already running a job, the update waits for it to finish. Below the buttons you can see when the next run is due and whether the last run's updates succeeded. Any update that failed is listed with its error.

To run the update straight away, click **Run now**. It uses the saved games and choices, even if the schedule is turned off.

> [!TIP]
> Once a day is enough. TCGCSV only publishes new data once a day, so running more often won't find anything new.

> [!NOTE]
> The server has to be running at the scheduled time. If it was off, the missed update runs once when it starts again.

### Languages to download

Under the buttons, **Languages to download** controls which non-English printings the chosen game's catalog includes. Downloading them lets scans of foreign cards match their own artwork.

- **English** is always included.
- Tick or untick languages. Your choice saves straight away, but only takes effect the next time you click **Download catalog**. Unticked languages are removed from the catalog then.
- For Magic: The Gathering, adding any non-English language switches to a much larger download (about 400 MB).
- Magic: The Gathering also lists the languages of special one-off cards: Phyrexian, Hebrew, Latin, Ancient Greek, Arabic, Sanskrit, Quenya, Dwarven and Klingon. When Scryfall adds a new language, OmniCard finds it during the next catalog update and adds it to this list and to the card language pickers.
- Non-English cards rarely have their own prices, so they're valued at the English printing's price. Japanese Pokémon cards are the exception: they have real prices.
- Some games' sources only provide English cards (every game except Magic: The Gathering and Pokémon). For those games you'll see a note instead of checkboxes. You can still record a foreign copy's language when you scan or edit it. Japanese and French One Piece cards downloaded before are kept.

### Set codes

TCGplayer sometimes gives a set the wrong code, so two different sets share one code. For example, it gave Final Fantasy's Journey of Discovery (Opus 27) the code 28, which is Dreamlike Oceans' code. Then binders, set lists and `set:` searches treat the two sets as one. **Set codes** at the bottom of this section shows each set's **TCGplayer code** and the **OmniCard code** in use, and lets administrators fix a wrong code. It covers every game whose catalog comes from TCGCSV, which is every game except Magic: The Gathering.

1. Choose a **Game**. With **Only sets that need attention** turned on, you only see sets that have been fixed or that share a code with another set. Turn it off, or type in **Find a set**, to see the rest.
2. Click the pencil next to a set.
3. Type the **Code to use**, add a **Note** if you like, and click **Save**.

The code takes effect straight away, or as soon as a running catalog job finishes. Everything that used the old code moves to the new one:

- Your copies of the set's cards, buy list entries, list cards, and deck box cards marked as not in your collection.
- Location and lane default sets. When another set keeps the old code, OmniCard checks what the location holds. If it only holds the fixed set's cards, the old code is swapped for the new one. If it only holds the other set's cards, nothing changes. If it holds both, or nothing yet, the new code is added next to the old one.
- Tag rules, lane rules, scan validation rules, saved views, dashboard search widgets set to that game, and watched scan folders. When another set keeps the old code, a search such as `set:28` becomes `(set:28 or set:27)`, so it finds the same cards as before. You can tidy it up afterwards.

Records of past trades, purchases and orders keep the code they had.

**Your fix stops when TCGplayer changes.** A fix remembers TCGplayer's code when you saved it. If TCGplayer later uses your code too, the set shows **TCGplayer fixed it** and your fix no longer does anything, so you can remove it. If TCGplayer changes to a different code, that code is used and the set shows **TCGplayer changed it**. Check the new code and save a new fix if it's still wrong. **Remove fix** goes back to TCGplayer's code.

**Final Fantasy fixes itself.** Every Final Fantasy card prints its opus at the start of its number, such as 27-013L. When nearly all of a set's cards agree on an opus that differs from TCGplayer's code, OmniCard uses the opus and the set shows **Automatic fix**. Starter sets, which mix in reprints from older opuses, keep TCGplayer's code. If an automatic fix is ever wrong, save TCGplayer's code for that set. It then shows **Kept as TCGplayer's code**.

Fixes are applied when the server starts, after each **Download catalog**, and when you save or remove one. **Apply now** runs the same step without downloading anything.

> [!NOTE]
> Two sets can share a code on purpose. For example, a Final Fantasy starter set uses its opus number because its cards are numbered in that opus. Those sets show **Shared with 1 set** but don't need fixing.

## Scan Badges

This section has three parts: value badges on the Scan page, scanner profiles, and watched scan folders.

### Scan badges

On the Scan page, matched cards show a gold star when the card isn't in your collection yet, and one to five currency signs showing how valuable it is. Here you set how those signs are worked out. Only administrators can change these settings.

1. Enter the **Currency code (ISO 4217)**, for example `USD`, `EUR` or `GBP`. This picks the currency sign.
2. Fill in **Tier 1 max** to **Tier 4 max**. A card worth up to the tier 1 amount shows one sign, up to the tier 2 amount shows two, and so on. Anything above tier 4 shows five.
3. Check the **Preview**, which lists the price range for each number of signs.
4. Click **Save**.

The amounts should go up from tier 1 to tier 4. If they don't, OmniCard warns you and sorts them when you save. See [Scanning cards](help:scanning).

### Scanner profiles

Lists the document scanners OmniCard knows how to read. Card recognition is measured on the **Reference scanner** (Ricoh fi-8170); scans from any other scanner are reshaped to its framing before matching. Each profile shows the settings to make in that scanner's own software, and **Download settings file** offers a file to import when there is one: a PaperStream profile for the fi-8170, and a CaptureOnTouch backup for the RS40.

> [!WARNING]
> The RS40 file is a full CaptureOnTouch backup, because that's the only export CaptureOnTouch offers. Restoring it replaces all your CaptureOnTouch jobs and settings and adds a **TCG Cards** job. If you use CaptureOnTouch for anything else, make your own backup first, or set the job up by hand from the settings listed. **Verified** profiles were tested on sample scans of the same cards.

Choose the **Default scanner** for scans added with **Add images** on the Scan page and for watched-folder batches. Any of these can be **Detect from the image**, which works the scanner out from each image's size. When there's more than one site, **Scanner at each site** sets the scanner used for scans going to a location in that site; **Same as the default** leaves a site on the default. A scanner picked on the Scan page, or set on a watched folder, comes first. Everyone can see the profiles; only administrators can change them. Webcam and phone pictures are never reshaped. See [Using a different scanner](help:scanning#using-a-different-scanner).

#### Custom scanner profiles

To read another scanner, click **Copy to a new profile** on the profile closest to it, then adjust the copy: its name, the scanner software, the settings to make there, and how the scanner frames a card:

- **Scans are already framed like the reference scanner** — turn on for a scanner set up to leave a 1 mm margin like the Ricoh. Its scans are used as they are.
- **Centre offset across / down (mm)** — where the middle of a scan sits relative to the middle of the card.
- **Stretch across / down** — the scanner's true scale against the resolution it records (1 = exact).
- **Resolution if not recorded (dpi)** — used when an image file doesn't say.
- **Covers at least / at most** — the share of the card one of its scans shows. Scans outside that range, such as webcam pictures, are left alone.
- **Colour correction** — none, or the one of a profile that has it.

Custom profiles aren't **Verified**: test one on a few cards before relying on it. Edit or delete them with the buttons on their card. Built-in profiles can't be changed. Deleting a profile puts the sites and folders that used it back on the default.

### Watched scan folders

Only administrators see this part. It points OmniCard at folders on the server where a document scanner saves its images. Each subfolder becomes a scan batch that's matched in the background and waits for review on the Scan page. See [Scan batches](help:scan-batches).

![The Watched scan folders settings for each game](administration-scan-folders.png)

1. Turn on **Watch folders**.
2. Set the **Quiet period (seconds)**. This is how long a batch's files must go without changing before the batch starts on its own. Each batch counts down separately.
3. Set **Keep images (days)**. Stored scans of batches that were added or discarded are deleted after this many days.
4. Set **Images matched at once**: how many batch images are matched at the same time, for every batch (watched folders, **Save as batch** and **Upload zip**). The hint shows the server's logical processors and a suggested number. More is faster until the processors are fully busy; leave some for people scanning and for the database.
5. For each game you scan, enter the **Folder on the server**, for example `D:\Scans\Mtg`, and make sure **Active** is on.
6. Once a folder is entered, choose the defaults for that game's batches: **Sets (art fallback)**, **Condition**, **Card language** and **Foil**.
7. Optionally, click **Choose…** next to **Default location** to pre-select where that game's batches are added. **Clear** removes it.
8. Click **Save**.

A chip next to each folder shows its status:

| Status | Meaning |
|---|---|
| **Found** | The folder exists and OmniCard can use it |
| **Folder not found** | The path is wrong, or the server can't reach it |
| **Can't move files** | OmniCard can read the folder but can't move processed files into its `_processed` subfolder. Check the folder's permissions |

Save each batch into its own subfolder, named after the batch. OmniCard leaves the files alone until the batch starts, then moves the originals into a `_processed` subfolder.

Two more switches control batches:

- **Process batches automatically**: when on, each batch starts by itself after the quiet period. When off, batches wait until someone clicks **Run** on the Scan page.
- **Delete originals when a batch is closed**: when on, a batch's originals are deleted from `_processed` once it is committed or discarded. When off, they're kept and clearing out `_processed` is up to you.

> [!NOTE]
> Folders are only watched while the OmniCard server is running. If batches only appear after someone opens OmniCard in a browser, ask whoever runs the server to keep it always running.

## Receipts

Set up the receipts you print for sales orders. They're sized for thermal or roll printers. You print a receipt from an order's detail panel on the [Sales](help:sales) page. Only administrators can change these settings.

1. Under **Company / store details**, fill in your **Store name**, **Email**, **Phone** and address.
2. Under **Logo**, click **Upload logo…** to add your logo, or **Remove logo** to take it off. PNG, JPG, GIF, WEBP and BMP images up to 5 MB are accepted.
3. Under **Printer layout**, set the **Paper width (mm)**, or click the **58 mm** or **80 mm** shortcut. Then set the **Margin (mm)** and **Font size (pt)**.
4. Turn **Show prices** off if you don't want prices on the receipt, for example for gift receipts.
5. Add any **Footer text**, for example "Thanks for your business! All sales final."
6. Check the preview, which is drawn at roughly the paper width you chose.
7. Click **Save**.

## Sales

This section controls what happens when you mark a listing as picked on the Sales page. See [Sales](help:sales).

- **For-sale location** is where picked cards are moved, for example a "For sale" box. Click **Change** to pick a location, or **Clear** to remove it.
- **Move picked cards to the for-sale location** turns the automatic move on or off. When it's off, marking a listing as picked only changes its status and the card stays where it is.

Changing these settings needs the Settings edit permission.

## Tag Rules

Only administrators see this section. Each rule is a search for one game plus the tags to add. Matching cards get the tags when anyone scans or imports them, and **Run now** tags the matching cards you already own. Rules only ever add tags. See [Tag rules](help:tag-rules).

## Labels

Label templates describe a label sheet (page size, margins, columns, rows and spacing) and the design of one label: card details, QR codes and barcodes. People with the Manage label templates permission click **New template** to open the label designer, and can edit, copy or delete templates. Everyone with the Print labels permission sees the list. See [Labels](help:labels).

## Location types

A location type is what a location is called (Binder, Box, Snack Shelf…) and what it may hold. The five built-in types can be renamed but not deleted.

![The Location types section with two added types, Supply Rack and Snack Shelf](administration-location-types.png)

The **Takes** column lists the departments a type can hold, or says *Takes everything* when nothing is left out.

Click **Add location type**, or the pencil to change one:

- **Works like**: how its locations behave. A type that works like a **Binder** has pages and pockets, and one that works like a **Deck Box** holds a deck of one game. You can't change this later.
- **Departments it takes**: untick a department to keep its items out of every location of this type. These are the kinds of item: single cards, and the categories products have on the [Inventory](help:inventory) page. They aren't the sales [departments](#departments) with their tax rates.
- **Offer this type for locations**: turn it off to stop using a type for new locations. Locations that have it keep it.

![Editing a type that takes no singles and no snacks](administration-location-type-edit.png)

You can't leave out a department while a location of the type holds items from it. OmniCard lists those locations with links, so you can move the items first. **Bulk** always takes everything. A type you added can be deleted once no location has it.

To give a location another type, see [Change type](help:locations#change-type).

## Departments

Departments group what the store sells: **TCG Singles**, **TCG Sealed**, **Accessories & Supplies**, **Graded / Slabs**, **Events & Tournaments**, **Board Games & Tabletop**, **Snacks & Drinks**, **Bulk & Lots** and **Other / Miscellaneous** to start with. Each sealed product can be put in a department on the [Inventory](help:inventory#add-a-new-product) page; a product without one counts under **TCG Sealed**, and every single card under **TCG Singles**. Every sale records the department it sold under, and [Reports ▸ Departments](help:reports#departments) totals sales by department.

![The Departments section: the standard departments, Events & Tournaments tax-exempt and Snacks & Drinks at its own 5% rate](administration-departments.png)

- Click **Add department** to make your own, or the pencil to rename one and change its description and tax. The standard departments are marked **Standard**: you can rename them (to "Single Cards", say) and OmniCard still knows which one is which.
- The arrows set the order the departments appear in pickers and reports.
- The archive button hides a department from the pickers. Its products keep it and its past sales stay in the reports. Turn on **Show archived** to see archived departments and restore one. **TCG Singles** and **TCG Sealed** can't be archived, because products without a department belong to them.
- Only a department you made that has no products and no past sales can be deleted; archive the others.
- Two active departments can't have the same name.

### Department tax rates

Each department either uses **the site's tax rate** (set in the [Counter](#counter) section) or charges **its own rate at every site**. Set its own rate to 0 to make it tax-exempt, for example tournament entries; set a lower rate for snacks and drinks. The **Tax** column shows which: **Site rate** or **Own rate**.

![Editing a department: Charge its own rate at every site, with a Tax rate of 5%](administration-department-edit.png)

At the counter, the tax on each line is worked out in this order:

1. A line marked untaxed, or a sale with **Charge no tax on this sale** or a tax-exempt customer, pays no tax.
2. Otherwise the department's own rate applies, if it has one.
3. Otherwise the site's rate applies.

A sale taxed at more than one rate shows one tax line per rate, on the counter and on the receipt. Completed sales keep the department and rate they were charged: renaming a department or changing a rate later only affects new sales.

The [Register](help:register#ring-up-by-department) shows the active departments as tiles, in this order, for ringing up items that aren't in stock.

## Accounting

This section is part of OmniCard Server and needs the **Settings: Edit** permission.

**Chart of accounts** links what OmniCard tracks to the accounts in your own books, for [Reports ▸ Accounting export](help:reports#accounting-export). Each row is something OmniCard posts, with a short explanation.

1. Type the **Account name** exactly as it is in QuickBooks, Xero or your other program. In QuickBooks, write a sub-account as `Parent:Sub-account`.
2. Enter the **Code** if your program uses account numbers. Xero needs one for every account.
3. Add a **Note** for yourself if you like, then click **Save** at the bottom.

![The Chart of accounts with a name and code per account](administration-accounting.png)

An account with an empty name shows **Not mapped**, and an export that needs it is refused. The arrow in a name box puts the default name back.

**Where department sales post** picks the revenue account of each [department](#departments). Singles, graded cards and bulk start under **Singles & TCG Sales**, events under **Event Entry Revenue** and everything else under **Sealed & Retail Sales**. A department that posts to **Consignor Payable** isn't counted as revenue: use it for goods you sell for someone else.

Changes apply to the next export. Files you already exported stay as they were.

## Deck Types

Deck types are the formats a deck box can be assigned, such as Commander or Standard. They're set up per game. Their rules only produce warnings in a deck box. They never stop you adding cards. See [Deck boxes](help:deck-boxes).

1. Choose a **Game**.
2. The table lists that game's deck types with their **Size**, **Copies** and **Commander** slots. Built-in types are marked **built-in**.
3. Click **Add deck type** to create your own, or the pencil on a row to edit one. The bin deletes it. Deck boxes that used a deleted type are left without a type.

When adding or editing a deck type, you can set:

| Field | What it means |
|---|---|
| **Name** | The format's name |
| **Deck size min** and **Deck size max** | How many cards the deck should have |
| **Max copies / card** | How many copies of one card are allowed |
| **Commander/leader slots** | How many commander or leader cards the format uses |
| **Singleton (max 1 of each card)** | Only one copy of each card is allowed |
| **Basic lands exempt from copy limit** | Basic lands don't count toward the copy limit |
| **Count copies by card number** | All the different artworks of the same card number count as one card |

Changing deck types needs the Deck Types edit permission.

## Appearance

Choose how large the card picture grows when you hover over a card in a list. Drag the slider from 100% (the default) up to 300%. The text under the slider shows the popup's size in pixels.

This setting is saved in your current browser only. It doesn't affect other people or your other devices.

## Slab Verification (PSA)

Save a PSA API token so OmniCard can check graded cards' certification numbers with PSA. See [Set up PSA verification](help:slabs#set-up-psa-verification).

## eBay

Connect OmniCard to your eBay seller account so you can list cards on eBay. See [eBay](help:ebay) for the full guide. You need the eBay view permission to see this section, and the Manage / connect permission to change anything.

### Connect your account

The **Status** shows one of:

- **Connected**: OmniCard is linked to your eBay account.
- **Not connected**: you can click **Connect to eBay**. You're sent to eBay to sign in and approve access, then brought back here. If that doesn't work, click **Paste a code instead**. See [Connect your eBay account](help:ebay#connect-your-ebay-account).
- **Not configured**: the server is missing eBay app credentials. Whoever runs the server needs to add them first.

When you're connected, **Run seller setup** creates your eBay inventory location and business policies from the seller settings below. **Disconnect** unlinks your account.

![The eBay section showing a Connected status, the Run seller setup and Disconnect buttons, and the seller settings](administration-ebay-connected.png)

### Seller settings

Fill these in before you run seller setup.

1. Under **Inventory location address**, enter at least **Address line 1**, **City**, **Postal code** and **Country (ISO-2, e.g. US)**. eBay needs a complete address.
2. Under **Shipping policy**, turn on **Free shipping** or enter a **Flat shipping cost**. Then set the **Handling time (days)** and choose a **Shipping service**.
3. Under **Return policy**, choose whether to **Accept returns**, the **Return window (days)**, and who pays return shipping (**Buyer** or **Seller**).
4. Click **Save seller settings**, then click **Run seller setup** above.

**Setup status** shows whether the inventory location and the three business policies have been created, and when setup last completed.

## CardNexus

This section is part of OmniCard Server. Seeing it needs the **Settings: View** permission, changing it **Settings: Edit**.

It connects OmniCard to your seller account on [CardNexus](https://cardnexus.com).

Orders and their buyers then come into [Sales](help:sales#cardnexus-orders) by themselves, and you can [list your copies on CardNexus](help:sales#sell-on-cardnexus) from OmniCard.

1. In CardNexus, open **Settings → API keys** and create a key for OmniCard, with the scopes the page in OmniCard lists. CardNexus shows the key only once, so copy it right away.
2. In OmniCard, go to **Administration ▸ CardNexus** and paste it into **API key**.
3. Click **Save & Test Connection**.

![The CardNexus section showing a Connected status, the saved key's last characters and the seller account](administration-cardnexus.png)

**Connected** means CardNexus accepts the key. **CardNexus account** then shows the seller, the currency, whether CardNexus manages shipping, and what the key may do. If the key lacks a scope, a warning names it, and only what needs that scope stays empty. **Error** comes with the reason and what to do. **Disconnected** means no key is saved, or it hasn't been tested yet.

- **Webhook signing secret** belongs to the webhook endpoint you add in CardNexus ([below](#cardnexus-webhooks)). Leave it empty if you don't use webhooks.
- **Enable the CardNexus integration** turns it off without losing the key.
- **Polling interval (minutes)** is how often OmniCard asks CardNexus for new and changed orders. With `0` it only does so for a webhook, or when someone clicks **Sync CardNexus orders**.
- **Replace the whole CardNexus stock every night** puts right what was changed by hand on CardNexus, between 3:00 and 6:00 on the server's clock. Lines you added on CardNexus yourself go to 0, so leave it off if you also list there by hand.
- **Save** keeps your changes without a test. An empty key or secret box keeps the saved one.
- **Remove connection** deletes the saved key and secret from OmniCard. Also revoke the key in CardNexus if you no longer need it.

The key and secret are encrypted, and OmniCard only shows their last characters.

If you have several [sites](#sites), pick **All Sites** at the top of the page to set up the account the whole store uses. If one site has a CardNexus account of its own, pick that site first and save its key there. Its orders then go to that site, and copies kept there are listed on that account.

### CardNexus webhooks

OmniCard finds new orders at the polling interval. With a webhook, CardNexus tells it right away, also about offers and your balance. That only works if the internet can reach your OmniCard server over `https://`.

1. Under **Webhooks**, copy the **Webhook endpoint URL**.
2. In CardNexus, open **Settings → API → Webhooks** and add an endpoint with that address. Choose the events `order.created`, `order.status.changed`, `order.ship_by.changed`, `inventory.quantity.changed`, `inventory.import.completed`, `offer.created`, `offer.updated` and `balance.updated`.
3. Copy the signing secret CardNexus shows, paste it into **Webhook signing secret** and click **Save**.

**Last webhook** shows when CardNexus last reached OmniCard. If it stays empty after an order, check the address and the secret, and that the server's clock is right. Keep polling on: it catches what a webhook missed.

## Reset Collection

Only administrators see this section. It removes your whole collection so you can start over. **All sales data is kept.**

> [!WARNING]
> You can't undo a reset in OmniCard. Back up the OmniCard database before you reset (in SQL Server Management Studio, right-click the database and choose **Tasks ▸ Back Up**). Restoring that backup is the only way to get your collection back.

The section shows two lists before you change anything:

- **Will be removed**: every card and sealed lot, every storage location, binder and deck box, every site except Default, every card list, all trades, and all tags and tag rules. It also removes product records and inventory history that nothing uses any more.
- **Will be kept**: lots that are still listed for sale, plus the locations and tags they use. The Bulk location is kept, and so is any location chosen in settings (the for-sale location and scan-folder default locations). Orders and customers are kept too.

Your listings history, sales and profit reports, users, roles, settings, deck types, scan batches, game catalogs and downloaded card art are never touched. Saved scan images also stay on disk.

To reset:

1. Check the counts under **Will be removed** and **Will be kept**.
2. Type the confirmation phrase exactly as shown (**RESET COLLECTION**).
3. Click **Reset collection**. Everything is removed in one step. If something goes wrong, nothing changes.

## Components

This section lists the software and third-party components that OmniCard ships with or runs on, grouped by category. Each row shows the **Version** and **License**, with links to the project's **Website** and **License**. Everyone can see it.

## Related topics

- [Getting started](help:getting-started): signing in and first-time setup
- [Troubleshooting](help:troubleshooting): missing sections, prices and images
- [Scan batches](help:scan-batches): reviewing scans from watched folders
- [Tag rules](help:tag-rules): tagging cards automatically
- [Locations](help:locations): creating locations inside sites
- [eBay](help:ebay) and [Sales](help:sales): selling cards
- [Customer kiosk](help:kiosk): letting customers browse your cards and send pick lists to the counter
- [Intake](help:intake): buying singles from sellers for cash or store credit
