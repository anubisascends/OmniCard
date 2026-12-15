# Pricing rules and reprice

Pricing rules price your stock for you. Each rule is a search for one game, such as `r>=rare` or `tag:premium`, plus a price formula: start from the market or low price, take a percentage, adjust for condition and foil, keep it between a lowest and highest price, and round it. **Reprice** compares what the rules say with your listing prices and sealed shelf prices, and you choose which changes to apply.

## How pricing rules work

- **The first matching rule wins.** For each copy, OmniCard tries the rules for the copy's site first, then the rules for every site, each in the order shown on the **Pricing Rules** tab. If the first rule that matches has no price for the card (no market price in the catalog), the card isn't priced. A rule further down doesn't step in.
- **Rules set your prices, never catalog prices.** Applying a reprice changes listing prices and sealed shelf prices. At the [counter](help:counter), unlisted singles are priced by the rules too. Market prices still come from the catalog.
- **A price you type in is kept.** When you change a listing's price or a product's shelf price by hand, it is locked. Reprice leaves locked prices alone unless you turn on **Include prices set by hand**. A lock shows next to the price on Sales ▸ Listings.
- **Rules can use everything about a copy.** Unlike [tag rules](help:tag-rules), a pricing rule may use where a copy is (`loc:`, `site:`, `lane:`), its tags (`tag:`), its market price (`price:`) and when it came in (`date:`). An empty search prices every card of the game, which makes a good last rule.
- You need the **Pricing rules and reprice** permission. To change sealed shelf prices you also need the right to edit inventory.

![The Pricing Rules tab on the Administration page](pricing-rules.png)

## Create a rule

1. Go to **Administration ▸ Pricing Rules**.
2. Choose a **Game**, then click **Add rule**.
3. Enter a **Name**, for example *Rares at 95%*.
4. Under **Prices**, choose **Single cards** or **Sealed product**. With more than one site, choose a **Site**, or **Every site**.
5. Under **Cards it prices (search)**, type a search the same way you would on the [Collection](/collection) page, or leave it empty for every card.
6. Set the price:
   - **Start from**: **Market price**, **Low price**, **Higher of market and low** or **Lower of market and low**. When a card has no low price, the market price is used.
   - **Percentage**: 100% is the starting price itself; 90% is 10% under it.
   - **Rounding**: **To the cent**, **Up to .99**, **Up to .49 or .99**, **Up to the quarter** or **Up to the whole dollar**. Rounding always goes up, so $4.12 becomes $4.99 with **Up to .99**.
   - **Lowest price** and **Highest price** (optional). The highest price wins over rounding.
   - For singles, **Foil percentage** (optional) adds to foil copies, and **Own condition percentages** replaces the counter's percentages for NM, LP, MP, HP and DMG.
7. Check **What it would price**. It shows how many copies (or sealed products) in stock match, with examples priced by this rule.
8. Click **Save**.

![The Edit pricing rule dialog, with what the rule would price](pricing-rule-dialog.png)

Use the arrows in the **Order** column to move a rule up or down. Turn a rule off with its **Enabled** switch to keep it without using it.

> [!TIP]
> Put narrow rules first and a catch-all rule (empty search) last. For example: *Premium* `tag:premium` at 110%, *Bulk* `price<0.25` with a lowest price of $0.25, then *Everything* at 100%.

## Reprice your listings

1. On **Sales ▸ Listings**, click **Reprice**. It looks at the game and site picked in the top bar.
2. Pick the channels to include. Use **Show** and **Smallest change** to hide small moves, and turn on **Include prices set by hand** if you want locked prices too.
3. Each row shows the market price, the price **Now**, the **New** price, the change and the rule that set it. TCGplayer rows are tagged **Type in**. Untick any change you don't want.
4. Click **Apply**.

![The Reprice listings dialog](pricing-reprice.png)

- **eBay** listings change on eBay first. If eBay refuses a price, the listing keeps its old price and the reason is shown. Auctions are left out.
- **TCGplayer** listings change in OmniCard only, because OmniCard can't reach TCGplayer. After applying, a list shows each one marked **Type in on TCGplayer**: change those prices on TCGplayer by hand.

![After applying: the prices to type in on TCGplayer](pricing-reprice-result.png)
- A price that changed since you opened **Reprice** isn't touched. Open it again to see the new numbers.

## Reprice sealed shelf prices

On **Inventory**, click **Reprice** to set the shelf price of every sealed product in stock from the **Sealed product** rules for every site. A sealed product's shelf price is one price for every site, so rules for one site don't apply to it.

## Automatic reprice

The automatic reprice runs after each [scheduled price update](help:administration#automatic-updates). It's off until you tick something under **Automatic reprice** on the **Pricing Rules** tab:

- **Reprice listings** (one box per site when you have several): Manual and eBay listings of that site. TCGplayer listings wait for a reprice you run, because their prices have to be typed in by hand.
- **Reprice sealed shelf prices**.
- **Largest change per update**: a bigger move goes this far, and the rest follows at the next update. The default is 20%.

Prices set by hand are never changed by the automatic reprice.

## See what changed

**Recent reprices** on the **Pricing Rules** tab lists each reprice: when, who (or **Automatic**), how many prices changed, how many need typing in on TCGplayer, and how many failed. Click **View** for the lines.
