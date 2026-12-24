# Buy List

The Buy List holds the cards the collection's owner wants to buy. Each game has its own list. A game's list can hold cards wanted for every site (the global list) and cards wanted at one site only, such as your shop. When a wanted card turns up in a scan or an intake, OmniCard flags it so nobody passes it up, and customers can see what you're looking for on the kiosk.

> [!NOTE]
> To keep cards aside for a particular customer, use their own buy list instead. See [Customer buy lists and holds](help:customer-holds).

## Who can do what

- **Everyone** can open the [Buy List](/buy-list) and search the collection for wanted cards.
- **Administrators** add, edit and remove cards, and choose where wanted copies go.

The list follows the game in the top bar. **All Games** shows every game's list together.

## Sites

If you can see more than one site, each card on the list shows which list it's on: **All sites** for the global list, or a site's name. You only see the lists of sites you have access to.

- With **All Sites** chosen in the top bar's site selector, you see the global list and every site's list.
- With one site chosen, you see the global list and that site's list.

A site's card only applies at that site:

- It's flagged only when the card is being added to a location in that site.
- Its copies count down only when they come into that site.
- Its **in collection** count only includes copies at that site.

A global card applies everywhere, and its **in collection** count includes every site you can see. When a card is on both lists, copies coming into the site fill the site's list first.

![The Buy List page with a Grail card, its set-aside location and the Wanted and Fulfilled tabs](buy-list-page.png)

## Add a card

1. Open [Buy List](/buy-list) and select **Add card**. With a site chosen in the top bar, the button reads **Add card to** and the site's name, and the card goes on that site's list. With **All Sites** chosen, it goes on the global list.
2. Search for the card and pick it.
3. Choose how the card should match:
   - **Copies wanted**: how many copies you want.
   - **Printing**: **Any printing**, or only the printing you picked.
   - **Finish**: **Any finish**, **Foil only** or **Non-foil only**.
   - **Priority**: **Normal**, **High** or **Grail**.
   - **Also take graded copies (slabs)**: a graded copy counts too. Off, only raw copies do. See [Graded cards](help:slabs#wanted-cards).
   - **Note for staff**: shown in scans and intakes. Customers never see it.
4. Select **Add to Buy List**. The dialog stays open for the next card.

Adding a card that's already on the list raises its **Copies wanted** instead of adding a second row. The same card can sit on the global list and on a site's list as two rows.

To move a card to another list, select the pencil and change **List**. This option shows when you can see more than one site.

To change a card later, select the pencil. To take it off the list, select the trash can. Select **View on TCGplayer** (the icon before the pencil) to open the card on TCGplayer.com. For a card wanted in **Any printing**, it opens a search that shows every printing.

> [!NOTE]
> **Any printing** matches by card name, so printing details in the name, such as "(Parallel)" or "- 199/165", don't get in the way.

## How a card is flagged

On the [Scan](/scan) and [Intake](/intake) pages, a wanted card gets:

- a gold frame on its row (heavier for **High** and **Grail**)
- a chip such as **Buy List Grail: want 2**
- a banner at the top of the list counting the wanted cards, with **Show only these** to filter the list down to them
- a panel on the card with its priority, the staff note, the site whose list wants it (*On the Buy List for …*) and where it will go

![A scan list with a Buy List card framed in gold](buy-list-scan.png)

If you correct a card by hand, OmniCard checks the Buy List again for the corrected card. Location audits don't show the flag. On the Scan page, a site's list only flags cards once you've chosen a location in that site. Until you choose one, every site's list flags them.

> [!TIP]
> The flag shows on every copy of a wanted card, even if you've scanned more copies than you want. OmniCard works out which copies count when you add or buy them.

## When copies come in

Adding cards from the Scan page, a scan batch or an intake counts them off the list. **Copies wanted** goes down, and when it reaches 0 the card moves to **Fulfilled**. It stops being flagged and leaves the kiosk.

Only the copies you still want count. If you want 1 and bring in 3, the other 2 are ordinary copies.

Adding a card any other way, such as **Add card** on a location or an import, doesn't touch the Buy List.

To want a fulfilled card again, open **Fulfilled**, select the pencil and raise **Copies wanted**.

## Set wanted copies aside

An administrator can give each game a **Set-aside location** for each site. Choose a game in the top bar, then pick the location at the top of the [Buy List](/buy-list). If there's more than one site, choose the site in the top bar first. The box then reads **Set-aside location at** and the site's name, and only offers that site's locations.

Wanted copies coming into a site then go to that site's set-aside location when they're added or bought, instead of the location they'd normally go to. If only some copies of a stack are wanted, the stack is split. Copies are never sent to another site. If a site has no set-aside location for the game, its wanted copies stay with the rest.

If you can't add cards to the set-aside location's site, the copies stay with the rest of the cards and OmniCard tells you so. They still count off the list.

## Pay more for wanted cards

An administrator can set a separate **Buy List rate** in [Settings ▸ Intake](/settings). See [Intake settings](help:intake#settings).

## Find wanted cards in the collection

Select **Find in collection** to see every copy you already own that's on the Buy List. You can also type `is:buylist` in any collection or location search, and combine it with other terms such as `is:buylist loc:binder`. See [Search syntax](help:search-syntax#is-flags).

The search and the **in collection** count only include sites you can see.

## On the kiosk

Customers can open **Cards we're looking for** from the kiosk's welcome screen or while browsing. They see each wanted card's art and name, plus any wanted printing or finish. **High** cards are marked **Really want** and **Grail** cards **Most wanted**. They never see quantities, prices or notes.

An administrator can turn this off with **Show the Buy List to customers** in [Settings ▸ Kiosk](/settings). See [Customer kiosk](help:kiosk).

> [!WARNING]
> Customers who've seen this list know which cards you want. Keep that in mind if you pay a higher Buy List rate.
