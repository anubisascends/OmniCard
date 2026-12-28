# Locations

Locations are the binders, boxes, deck boxes and display cases where your cards physically live. This topic explains sites, the Locations page, and how to view, add, import and move cards in a single location.

## How cards are organized

OmniCard mirrors the way you store cards in real life, in three levels:

| Level | What it is | Examples |
|---|---|---|
| Site | A major physical place | Your home, your shop, a storage unit |
| Location | A container inside a site | A binder, a box, a deck box, a display case |
| Card | An owned copy (or stack of copies) in a location | 3× Lightning Bolt, NM |

Every card you own sits in exactly one location, and every location belongs to exactly one site.

### Sites

Most people only ever use one site, called **Default**, and can ignore sites entirely. Sites matter when several people share one OmniCard collection, for example a home collection and a shop.

- The **Default** site always exists, is visible to everyone, and holds **Bulk** plus any location not assigned to another site.
- Other sites are only visible to the people an administrator has allowed to see them.
- Your access to a site is either **Read** (you can browse and search its locations and cards) or **Write** (you can also change them).
- A location in a site you can only read shows a lock icon and the words *view only*. You can open it and browse its cards, but buttons that change things are hidden.

> [!NOTE]
> Administrators create sites and decide who can see them under **Administration ▸ Sites**. See [Administration](help:administration). If you expect to see a site and don't, ask an administrator for access.

### Location types

When you create a location you choose its type. The type controls how the location looks and what it can do.

| Type | Use it for |
|---|---|
| **Binder** | Pages of pockets. Opens in the visual binder view, where each card has a page and slot. See [Binders](help:binders). |
| **Box** | Long boxes, storage boxes, anything without a set order. |
| **Deck Box** | A built deck. Holds one game only and can check the deck against a format's rules. See [Deck boxes](help:deck-boxes). |
| **Display Case** | Showcase or shop display cards. |

An administrator can rename these types, add others (a *Snack Shelf* that works like a box, say) and choose which departments each type takes, under [Administration ▸ Location types](help:administration#location-types).

**Bulk** is a built-in location that always exists in the Default site. You can't delete it. Cards from a deleted location can be sent there.

## The Locations page

Click **Locations & Binders** under **Collection & Inventory** in the sidebar, or go to [Locations](/locations), to see every location you can access.

![The Locations page with grouped location tables](locations-page-overview.png)

The site selector in the top bar decides which site's locations you see (it appears when you can see more than one site). Choose **All Sites** or one specific site.

At the top of the page you'll find:

- The add bar for creating a new location (see [Create a location](help:locations#create-a-location)).
- **Hide empty locations**: hides locations that have no cards for the selected game and no other items.
- **Ignored locations…**: opens the dialog that controls which locations lists never take cards from (see [Ignore a location for lists](help:locations#ignore-a-location-for-lists)).
- A card search box (see [Find which locations hold a card](help:locations#find-which-locations-hold-a-card)).

Below that, locations are shown in groups:

- **Always Available** comes first, holding every location you've marked always available.
- Then one group per type (**Binders**, **Boxes**, **Bulk**, **Deck Boxes**, **Display Cases**, and any types your store added), in alphabetical order.

Click a group heading to collapse or expand it. Collapsed groups stay collapsed the next time you visit.

### Columns

| Column | Meaning |
|---|---|
| **Name** | Click it to open the location. Binders open straight into the binder view. An **Ignored** chip means lists don't take cards from it. A link icon means the deck box is linked to an online deck; click the icon to open the deck in a new tab. |
| **Site** | Shown when you're viewing **All Sites** and more than one site exists. A lock icon means view only. |
| **Type** | The location type. A location that holds one game shows that game under it, and deck boxes also show their deck type. |
| **Cards** | Total copies in the location. |
| **Unique** | Number of distinct printings. |
| **Other items** | Everything that isn't a single card: sealed product, supplies, board games and so on. Point at the number to see how many of each department. Click it to open the location's page. |
| **Market** | Current market value of the cards. |
| **Cost** | What you paid (from each card's purchase price). |
| **Δ** | Market value minus cost, in dollars and percent. Green is a gain, red a loss. |

**Market**, **Cost** and **Δ** are about single cards only. A dash (—) means the location's type doesn't take that kind of stock. Click any column header to sort by it.

### Find which locations hold a card

Type a search in the box above the tables and press **Enter**. Only locations that hold at least one matching card stay visible, and a **Matches** column shows how many matching cards each one holds. The search uses the same syntax as the [Collection](/collection) page: plain text matches card names, and you can use tokens such as `t:creature`, `set:mh3` or `tag:trade`. See [Search syntax](help:search-syntax).

The search follows the site selector and the game selector, so with a game selected only that game's cards count as matches. A line above the tables says how many locations matched. Click **Clear search** (or empty the box and press **Enter**) to show every location again. While a search is active, **Hide empty locations** has no effect.

> [!TIP]
> Searching from here tells you *where* a card is. To see the matching cards themselves, open the location and run the same search in its search box.

### The game selector and locations

The game selected at the top of the app affects this page:

- **Cards**, **Unique**, **Market** and **Cost** count only cards from that game. Choose **All Games** to count everything.
- **Other items** counts that game's products, and products that belong to no game (sleeves, snacks).
- Locations that hold a different game are hidden: deck boxes, and any binder or box you've set to one game. See [Game and default sets](#game-and-default-sets).
- Always-available locations are always shown, whatever game is selected.

## Create a location

1. On the [Locations](/locations) page, type a name in **New location name**. A name only has to be unique for its game within its site. For example, a Magic: The Gathering **Sales Binder** and a Pokémon **Sales Binder** can sit side by side, but one site can't hold two Magic: The Gathering ones. Locations with no game count as one more game. If the name is already used, you'll see *This site already has a location with this name for the same game*.
2. Pick a **Type**.
3. If you picked **Deck Box**, choose a **Game** (required) and optionally a **Deck type**. See [Deck boxes](help:deck-boxes). For any other type, leave **Game** on **Any game**, or pick a game to keep the location to that game.
4. If you picked a game, you can also pick **Default sets**: card searches for this location start on them. See [Game and default sets](#game-and-default-sets).
5. If you can write to more than one site, choose the site in **Create in site**. By default, new locations go into the site you're filtering by, or the Default site.
6. Click **Add**.

![Creating a binder kept to one game, with two default sets, from the add bar](locations-add-bar.png)

> [!TIP]
> You don't have to come to this page to make a new location. Most "move to location" pickers in OmniCard have a **New location** button that creates one and selects it in one step.

## Manage a location

Each row has a **⋮** menu on the right with these actions. If you see a lock icon instead, the location is in a site you can only view.

![The location actions menu](locations-row-menu.png)

### Rename

Choose **Rename…**, type the new name, and confirm.

### Change a deck box's game or deck type

For deck boxes, choose **Game & deck type…**. See [Deck boxes](help:deck-boxes#set-the-game-and-deck-type).

### Change type

Choose **Change type…** to give a location another type. Types it can't have are greyed out with the reason, for example *Contains Board Games, which are not allowed in Snack Shelf.* Move those items out first.

![The Change type dialog: Snack Shelf is greyed out because the location holds board games](locations-change-type.png)

Some changes clear details that only the old type has, and ask you to confirm first:

- A binder that stops being a binder: its cards lose their pages and pockets, and its dividers are removed.
- A deck box that stops being a deck box: its deck type, linked decklist and list of missing cards are cleared.

The cards themselves stay in the location. Bulk keeps its type.

### Change a location's game and default sets

Choose **Game & sets…** (**Default sets…** for a deck box). See [Game and default sets](#game-and-default-sets).

## Game and default sets

Any location except Bulk can be kept to one game, and can have default sets for its card searches. For example, a binder for one Magic block can hold only Magic cards, with searches that start on that block's sets.

To set them, choose **Game & sets…** in the location's **⋮** menu on the Locations page, or click **Game & sets** on the location's page. Then:

1. Pick the **Game**, or **Any game** to allow every game. A deck box always has a game. Change it with **Game & deck type…**.
2. With a game picked, type set codes or names in **Default sets** and press Enter to add each one. Leave it empty for no default sets.
3. Click **Save**.

![The Game & sets dialog with two default sets](locations-card-filter.png)

The game and the sets work differently:

- **The game is a rule.** Cards from other games can't be added to the location by any route: **Add card**, binder pockets, moving cards, scanning, importing or syncing a deck. **Add card** is locked to the game (*Locked to this location's game*), and location pickers grey out the location for cards of other games (*This location only holds … cards*). You can't give a location a game while it holds cards of another game. Move those cards out first. You also can't change a location to a game that already has a location with the same name in that site. Rename one of them first.
- **The default sets are only a starting point.** **Add card** on the location's page and the binder's **Sets** filter start on them, but you can still search every set (Alt+A, or remove the chips). Nothing outside the sets is refused or moved.

The location's page shows its game (for example *Magic: The Gathering only*) and its default sets under the title. If it holds cards from other sets, a note says how many, for example *3 cards here aren't in this location's default sets.* Click **Show them** to search for them.

![A location's game and default sets, with the note about cards from other sets](locations-card-filter-panel.png)

### Move to another site

Choose **Move to site…**, pick the **Destination site**, and click **Move**. Every card in the location moves with it. This option only appears when you can write to at least one other site. If the destination site already has a location with the same name for the same game, the move is refused. Rename one of them first.

### Always available

Choose **Set always-available** to pin a location to the top of the page and of every location picker, and to keep it visible no matter which game is selected. It's handy for a "to sort" box or a trade binder you use constantly. Choose **Unset always-available** to turn it off. Bulk can't be changed.

### Ignore a location for lists

Choose **Ignore for lists** when a location's cards should never be pulled for a list or counted as owned: a sales binder, a deck you're playing, or a whole site. Ignored locations show an **Ignored** chip. Choose **Stop ignoring for lists** to undo it.

To change many locations at once, click **Ignored locations…** above the tables:

1. Use **Filter locations** to narrow the list if needed.
2. Tick the locations to ignore. Locations are grouped by site and type; tick a group's box to tick everything in it, or tick a site's box (marked *whole site*) to ignore the entire site.
3. Click **Save**. The button shows how many changes you've made.

Ignored locations are also skipped by **Check decklist** on the Collection page. **Find in collection** on a list still shows those cards, marked as ignored. See [Lists](help:lists).

### Delete

To delete several locations at once, see [Edit many locations at once](#edit-many-locations-at-once).

1. Choose **Delete…** and confirm that you want to delete the location.
2. A second question asks *Move its cards to Bulk?*
   - Click **OK** to keep the cards and move them to Bulk.
   - Click **Cancel** to delete the cards along with the location.

> [!WARNING]
> Clicking **Cancel** on the second question permanently deletes every card in the location. If you want to keep the cards, click **OK**.

Bulk can't be deleted.

## Lanes

A box or display case can be split into **lanes**, like the rows of a long box or the shelves of a case. Each lane has a name (a number such as *2*, a letter, or anything up to 40 characters), and can have its own game and default sets. A new box has one lane, which works just like a box without lanes.

Every card in a box with lanes is in exactly one of its lanes. Pick lists, fulfillment, deck put-back reports and the kiosk show the lane next to the location, so you know which row to look in.

### Split a box into lanes

1. Open the box's page and click **Lanes** (next to **Game & sets**).
2. Set **Number of lanes**. New lanes are numbered 1, 2, 3… Click a name to change it.
3. For each lane, pick a **Game** (or **Any game**) and its **Default sets**. A new lane starts with the game and sets of the lane above it.
4. Use the arrows to change the order of the lanes.
5. Click **Save**.

The box's cards go into the first lane. If its cards already have sections from an import (for example *A* and *B*), the dialog offers **Make lanes** to create one lane per section, and each card goes into the lane matching its section.

![The Lanes dialog with four lanes, A to D, each for Magic: The Gathering](locations-lanes-dialog.png)

To change the lanes later, click **Edit lanes**. Renaming a lane keeps its cards in it. If you remove a lane that holds cards, pick the lane they move to under **Cards in removed lanes**. Going back to one lane removes the lanes; the box then takes that lane's game and default sets.

### The game and sets of a lane

A lane's game is a rule, like a location's: a lane kept to one game only takes that game's cards. A box whose lanes are all the same game counts as that game. A box with lanes of different games appears for each of those games in the game selector.

A lane's default sets are only a starting point for **Add card** while that lane is chosen. The note about cards from other sets checks each card against its own lane's sets.

### Work with one lane

On a box with lanes, the page shows a chip for each lane with its card count. Click a lane's chip to show only that lane's cards; click **All** to show every lane again. The lane you pick stays in the page's address, so you can bookmark it.

With a lane chosen:

- **Add card** adds cards to that lane and starts on its game and default sets.
- **Import** puts the cards in that lane (a CSV row with a **Section** that names a lane still goes into that lane).
- The **⋮** button next to the chips has **Audit this lane**, **Print this lane's label** and **Move to its own location…**.

In the table, the **Lane** column shows each card's lane, and **Group by ▸ Lane** splits the table by lane. To move cards to another lane of the same box, click **Select**, tick them, click **Move to lane** and pick the lane.

Search for a lane's cards anywhere with `lane:2` (or `lane:"Top row"` for a name with spaces). The name must match exactly.

### Choosing the lane when cards come in

When you pick a box with lanes as the destination for cards (in **Move to…**, a card's **Change** location, or the Scan page's location), the picker asks *Which lane of …?* Pick a lane, or **Automatic**.

**Automatic** puts each card in the first lane that takes it: the first lane whose rule matches the card, else the first lane without a rule that takes its game. On the Scan page each card shows its lane, and the card's details have a **Lane** box to choose a different one.

### Lane rules

A lane can have a **Rule (optional)**, a search such as `set:mh3` or `r:mythic`. The lane needs a game first. New cards (scans, imports and **Add card**) that aren't given a lane go into the first lane whose rule they match. Rules use the same strict syntax as [tag rules](help:tag-rules), and can't use `lane:`, `loc:`, `site:`, tags or prices. Rules never move cards that are already stored, and moving cards between locations doesn't use them. The **Query builder** button in the rule box builds a rule by clicking and only offers the fields a rule can use. See the [query builder](help:search-syntax#query-builder).

### Lane labels

Click **Lane labels** to print a label for each lane: its name in large type, the box's name, its game, and a QR code that opens the box's page on that lane. Pick a **Label sheet** (any of your [label templates](help:labels); only its sheet layout is used), tick the lanes, and click **Create PDF**.

### Audit one lane

Choose **Audit this lane** in the lane's **⋮** menu. The audit only checks that lane: cards of the lane that you don't scan are removed, new cards are added to the lane, and the other lanes aren't touched. See [Location audit](help:location-audit).

### Move a lane to its own location

To undo a merge, or to give a lane its own place, choose **Move to its own location…** in the lane's **⋮** menu. Enter a name (it starts as the box's name plus the lane's) and click **Move**. The new location is in the same site and takes the lane's cards, game and default sets. Deck cards that came from the lane will go back to the new location. A box left with one lane goes back to having no lanes.

### Merge locations into lanes

If you made a separate location for each lane of a box, merge them into one box with lanes:

1. On the Locations page, click **Select** and tick the boxes or display cases. They must be in the same site.
2. Click **Merge…**.
3. Under **Keep**, pick the location to keep. It keeps its links and settings; the others are deleted once their cards have moved. Change the **Name** if you like.
4. Each ticked location (or each lane of one that already has lanes) is a row, and goes into the lane on its right: 4 locations make lanes 1 to 4. Use the arrows to change the order, or type a lane name. Rows with the same lane name share a lane, as long as their games match.
5. Click **Review**. The review lists the new lanes with their cards, the locations that will be deleted, and everything that will point at the kept location instead: kiosk and for-sale locations, the Buy List set-aside, scan folders, saved views, listings, intakes, scan batches and the way back of deck cards.
6. Click **Merge**.

![The Merge dialog: four boxes, each becoming one lane (A to D) of the kept box](locations-merge.png)

> [!NOTE]
> You can't undo a merge, but you can move any lane back out to its own location.

Merging needs permission to edit and to delete locations.

## Edit many locations at once

Click **Select** above the tables to tick several locations and change them together. Each row gets a checkbox. Tick a group's header checkbox to tick every location in that group. Locations in sites you can only view can't be ticked.

A bar above the tables shows how many are ticked, with these actions:

- **Select all shown** and **Clear**.
- **Game & sets…**: give every ticked location a game, and change their default sets (see below).
- **Move to site…**: move every ticked location, with all its cards, to one site. Shown when you can write to more than one site.
- **Flags**: **Set always-available**, **Unset always-available**, **Ignore for lists** or **Stop ignoring for lists**. These apply straight away.
- **Merge…**: merge two or more boxes or display cases of one site into one box with lanes. See [Merge locations into lanes](#merge-locations-into-lanes).
- **Delete…**: delete every ticked location (see below).
- **Done** leaves selection mode.

Only locations still on the page stay ticked. If you change the site selector, the game selector or the search, any ticked location that's no longer shown is unticked, so an action never reaches a location you can't see. Bulk can be ticked, but only **Ignore for lists** applies to it.

A message above the tables says how many locations changed, and how many already had that setting.

### Change the game and sets of many locations

In **Game & sets…**:

1. **Game**: **Leave each location's game**, **Any game**, or one game.
2. **Default sets**: **Leave default sets as they are**, **Replace with these sets**, **Add these sets**, **Remove these sets** or **Clear all default sets**. Replacing, adding and removing need every ticked location to end up on the same game, because set codes belong to one game. So pick a game, or tick locations that already share one.
3. Click **Apply**.

A location whose game changes loses its old default sets. The same rules as for one location apply. A location can't be given a game while it holds another game's cards, and a deck box must keep a game. Two locations with the same name can't end up on the same game in one site, including two ticked locations.

It's all or nothing. If any ticked location can't take the change, **nothing is saved**, and the dialog lists each location with the reason. Click **Apply to the other …** to leave those out and change the rest.

### Delete many locations

Deleting several locations takes three steps, so it can't happen by accident:

1. **Cards**: choose what happens to the cards in them. **Move the cards to Bulk (recommended)** keeps every card. **Delete the cards too** deletes them permanently. It needs permission to delete cards as well as locations.
2. **Review**: every location is listed with its cards and their market value, counting every game, not just the selected one. **Also affected** shows what else hangs off it: sealed lots, cards listed for sale, on open orders or held at the kiosk, list lines that point at its cards, a deck link, binder dividers and put-back reports. Untick any location you want to keep. The totals update as you go.
3. **Confirm**: type the number of locations being deleted. When the cards are deleted too, also tick *I understand…* and type the number of cards. Then click **Delete**.

![The Review step of deleting several locations](locations-bulk-delete-review.png)

> [!WARNING]
> **Delete the cards too** can't be undone. It's refused while any of the cards are listed for sale, on an open order or held at the kiosk. Unlist them or finish those orders first, or move the cards to Bulk instead.

If anything in the locations changes between your review and the delete, for example someone adds a card, nothing is deleted. The review comes back up to date, and you confirm again.

Sealed products stored in a deleted location are kept but no longer have a location. When cards move to Bulk, any that are listed for sale stay listed.

## Open a location

Click a location's name to open its page. (Binder names open the [binder view](help:binders); use the binder's name in the page path at the top to get to its card table.)

![A location's page showing its card table](locations-detail-page.png)

The location page shows:

- The location's name, its type, and its site. A site you can only view shows *view only* next to its name.
- **Open binder view**, for binders.
- **Print labels**, which prints a label for every card the page shows. See [Labels](help:labels).
- **Audit**, **Import** and **Add card** buttons (when you're allowed to change this location).
- A summary line with the number of cards and their market value.
- The location's game and default sets, with **Game & sets**. See [Game and default sets](#game-and-default-sets). A box or display case also has **Lanes**; once it has lanes, the page shows a chip for each lane instead. See [Lanes](#lanes).
- For deck boxes, a panel with the game, deck type and legality warnings, plus the deck link and **Sync from URL** for a linked deck box. See [Deck boxes](help:deck-boxes).
- A search box, the view button for [saved views](help:saved-views), and the card list.

### Find cards in a location

Type in the search box to filter the cards. Plain text matches card names, and you can use the full search syntax, such as `t:creature` or `set:mh3`. See [Search syntax](help:search-syntax).

### Table view and stacked view

Use the two buttons to the right of the search box to switch views. A [saved view](help:saved-views) remembers which one you use. With **Default view**, OmniCard remembers your last choice.

- **Table view** (list icon): a sortable table with name, set, number, rarity, condition, language, foil, quantity, market price and sale status. Turn on **Stack duplicates** to combine identical copies into one row. Click **Group by** to split the table into collapsible groups, such as by set or condition. See [Group rows](help:collection#group-rows).
- **Stacked view** (columns icon): cards drawn as overlapping stacks grouped by type or tag, like a deck-building site. It works for any location but is most useful for decks. See [Deck boxes](help:deck-boxes#stacked-view).

Each location keeps its own saved views, so a binder and a deck box can open with different layouts. To give several locations the same layout, use **Copy to other locations…**. See [Saved views](help:saved-views#copy-a-view-to-other-locations).

Click any card to open its details, where you can edit condition, foil, quantity, purchase price, note and tags, list it for sale, add it to a trade, split a stack, move it, or delete it. See [Collection](help:collection).

### Sealed product and other items

If the location holds anything besides single cards, the line under its name says how many, by department, and **Other items** lists the products with their quantity, cost, shelf price and market price. Click a product to open it in [Inventory](help:inventory), where you can edit its lots or move them to another location. The arrow next to **Other items** hides or shows the list, and OmniCard remembers your choice.

![A location's Other items list](locations-other-items.png)

In a box with lanes, the list has a **Lane** column, and choosing a lane shows only that lane's items.

If the location's [type](help:locations#location-types) doesn't take **Singles**, its page leaves out everything about cards (the card table, its search, **Add card**, **Import**, **Audit** and **Print labels**) and **Items** is its only list.

You need permission to view Inventory to see the list.

## Add cards to a location

1. Click **Add card**.
2. Choose the **Game**. A location kept to one game, such as a deck box, is locked to it. If the location has default sets, they're shown as chips in **Sets** and the search starts limited to them. Remove the chips, or press Alt+A, to search every set.
3. Search by **Name or number** (the card's name, or the collector number printed on it, such as `0019`; see [Search by collector number](help:binders#search-by-collector-number)), and optionally narrow with **Set** and **Collector #**.
4. For games whose catalog holds more than one language, such as Magic, each result shows its language, for example **EN** or **JA**. To see only some languages, tick them in **Languages**. Leave it on **All languages** to see every one. OmniCard remembers your choice for each game.
5. Point at a result to see a larger picture of the card. On a phone, press and hold it. Click the printing you want. From the keyboard, press ↓ and ↑ in the search boxes to move through the results, then Enter to pick one. If there's only one result, Enter picks it straight away.
6. Set **Condition**, **Language**, **Quantity** and **Purchase price**. **Language** starts as the printing's language. Change it if your copy is in a language the catalog doesn't have.
7. Turn on **Foil** for a foil copy, and pick its **Foil type**, such as etched. Leave **Foil type** empty for a regular foil.
8. Click **Add card**, or press Enter. The dialog stays open with your search still showing, so you can pick another printing or language of the same card, or type the next name. The last few cards you added are listed at the bottom. Click **Undo** beside one to remove that card again. **Undo** shows only if you're allowed to delete cards.
9. Click **Add & close** to add the last card and close the dialog, or **Done** if you've already added it.

### Set card details from the keyboard

When you pick a printing, the keyboard moves from the search boxes to the picked card, which is outlined. Single keys then set its details, and each field's label shows its key, for example **Condition (C)**. A reminder of the keys is shown under the card.

![A picked card with its shortcut keys, after C then L set Lightly Played and P set the price](locations-add-card-keys.webp)

| Key | What it does |
|---|---|
| Enter | Add the card. |
| Ctrl+Enter | Add the card and close the dialog (**Add & close**). |
| Esc | Wrong card: go back to the search, with the results and your highlighted row still there. ↑ and ↓ do the same. |
| C | Open the **Condition** list. Press N, L, M, H or D (or ↑ and ↓) to choose, then Enter. |
| L | Open the **Language** list, then choose the same way. |
| F | Turn **Foil** on and go to **Foil type**. Type the first letters of a finish to see only the finishes starting with them, then press Enter to take the highlighted one. If the card is already foil, F turns foil off. |
| P | Go to **Purchase price**. Type over the old value. |
| Q | Go to **Quantity**. |

In a field, press Enter when you're done, or Esc to leave it. Either way the keyboard goes back to the picked card, so you can press the next key, or Enter to add. In an open list, Esc closes it without changing anything.

A key does nothing where its field isn't offered. A list line has no condition, language or price, for example. The same keys work when you add a card to a binder pocket, a list or the Buy List.

To add many cards at once, scan them (see [Scanning](help:scanning)) or import a file.

## Import into a location

The location's **Import** button adds a whole file or deck to this location in one go. It's stricter than the main [Import](help:importing) page: there's no location picker, and it's all or nothing.

1. On the location page, click **Import**.
2. Choose a source:
   - **CSV file**: click **Choose CSV file** and pick an OmniCard, TCGplayer, Moxfield or ManaBox collection CSV.
   - **Deck URL**: paste a public Moxfield or Archidekt deck link (Magic: The Gathering) and pick the **Condition** to give the cards.
3. Click **Import**.

![The Import into location dialog](locations-import-dialog.png)

Every card must match a card in the catalog. If any line has a problem, **nothing is imported**. Instead, OmniCard lists each problem with its row number and card name so you can fix the file and try again.

When the import succeeds, you'll see how many cards were added. If a line's exact printing isn't in the catalog but the card is, OmniCard uses another printing of the same card and lists those substitutions so you can check them.

Importing a deck URL into a deck box that has no deck link also links the deck box to that deck. See [Deck boxes](help:deck-boxes#link-a-deck-box-to-an-online-deck).

> [!TIP]
> Need to import into several locations, skip duplicates, or import a decklist file? Use the [Import](/import) page instead. See [Importing](help:importing).

## Audit a location

Click **Audit** to check what's really in a location against what OmniCard thinks is there. You scan the location's cards, review the differences, and commit to fix the records. When you finish, you return to the location page and see a summary of what changed. See [Location audit](help:location-audit).

## Move cards between locations

There are several ways to move cards:

- **Several cards from a location**: in **Table view**, click **Select**, tick the cards, then click **Move to…** and pick the destination. Click **Done** to leave selection mode.
- **One card**: click the card to open its details, click **Change** next to **Location**, and pick the destination.
- **To another lane of the same box**: click **Select**, tick the cards, then click **Move to lane**. See [Lanes](#lanes).
- **A whole location to another site**: use **Move to site…** in the Locations page menu.
- **From the collection**: the same **Select ▸ Move to…** tools work on the [Collection](/collection) page. See [Collection](help:collection).

The location picker lists your most recently picked locations first, under **Recent**, then your starred ones under **Favorites**, then **Always Available**, then the rest grouped by type (or by site). Click a group's name to collapse it, and a location's star to add it to **Favorites**. Type in **Search locations…** to search names, sites, games, types and lane names, use the **Filters** button for **Type**, **Game** and **Site** chips, use the Up and Down arrow keys and Enter to pick without the mouse, or click **New location** to create one on the spot with **Create & select**. Locations for a different game are hidden. Click **Show … unavailable locations** to see them greyed out (*This location only holds … cards*). Locations in sites you can only view aren't listed.

In selection mode you can also use **Bulk edit**, **List for sale**, **Export CSV** and **Delete** on the selected cards.

### Locations that don't take an item

A location's type can leave out departments, for example a snack shelf that takes no single cards. In location pickers those locations are greyed out with the reason (*Snack Shelf locations don't take Singles*), and OmniCard refuses the move from every other screen too.

## Location movements

[Location movements](/locations/movements) (**Collection & Inventory** in the sidebar, administrators only) lists every card and product moved from one location to another: when, who moved it, from where, to where and what. Items put into a location for the first time are listed as **New stock**. Sales aren't listed, because nothing went to another location. Moves made before this list existed aren't in it.

![Location movements with one movement open, showing its items and edit history](locations-movements.png)

Narrow the list by item name, who moved it, **From location**, **To location**, department and dates. Click a row to see all of its items and any edits made to it. An **Edited** chip marks a corrected movement.

### Correct a movement

In OmniCard Server, an administrator can fix a movement that was recorded wrong, for example when fewer copies really went.

1. Open the movement and click **Edit**.
2. Change a quantity, remove an item, use **Add an item…** for one that was missed, or pick another **Moved to** location.
3. Type a **Reason**. It's required.
4. Click **Save correction**.

Your stock changes to match: copies you take off go back to where they came from, and copies you add are taken from there. Everything is saved together or not at all. If copies have been sold or moved since, or are listed for sale or reserved, OmniCard tells you which item is in the way and changes nothing. Every correction stays in the **Edit history** and in the [audit log](help:administration).

**New stock** can't be corrected here: it came from nowhere, so change it in the location itself. A movement also can't be corrected once one of its locations is deleted.

> [!NOTE]
> OmniCard Personal shows the movements but can't correct them.

## Troubleshooting

- **A location is missing.** Check the **Site** filter (try **All Sites**), click **Clear search**, turn off **Hide empty locations**, and check the game selector. Locations for other games are hidden. If it's in a site you haven't been given access to, ask an administrator.
- **I can't change a location.** A lock icon or *view only* means you only have read access to its site. Ask an administrator for write access.
- **Audit or Import buttons are missing.** These need extra permissions. Ask an administrator.
- **Import says nothing was imported.** That's expected when any line has a problem. Fix every listed row and import again.
- **I can't move a card into a deck box.** The deck box holds a different game. See [Deck boxes](help:deck-boxes#one-game-per-deck-box).
- **I can't move a card into a binder or box.** The location is kept to a different game. See [Game and default sets](#game-and-default-sets).
- **A card won't go into a lane.** The lane is kept to a different game, or (for **Automatic**) no lane of the box takes that game. See [The game and sets of a lane](#the-game-and-sets-of-a-lane).
- **Merge… is greyed out.** Tick two or more boxes or display cases, all in the same site and all ones you can change.
