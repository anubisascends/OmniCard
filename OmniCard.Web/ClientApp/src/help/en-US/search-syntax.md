# Search syntax

OmniCard's search boxes understand a Scryfall-style search language: plain words for card names, plus fields like `t:creature`, `set:dom` or `tag:trade` that you can combine with `or`, `-` and parentheses. This topic lists every field and operator for each game.

## Where you can use it

The same language works in two kinds of search box:

- **Collection search** looks through the cards you own. You'll find it on the [Collection](/collection) page, on a location's page, and in a binder's Unplaced pool. On the Collection and location pages, press **Enter** to run the search. See [Collection](help:collection). The **Listings** tab on the [Sales](/sales) page uses collection search too, plus `channel:` and `status:` for the listing itself. See [Manage listings](help:sales#manage-listings).
- **Card search** looks through the full card catalog for a game, including cards you don't own. It's used when you correct a scan match and when you add a card to a location, binder pocket or list. See [Scanning](help:scanning).

Most fields work in both. Fields about your own copies (tags, condition, location) only work in collection search, and the `order:` and `unique:` directives only work in card search. The tables below say which.

> [!TIP]
> Click the **Search syntax help** icon (**?**) at the right of a collection search box to see the fields for the game selected in the top bar, each with an example you can copy. Or let the [query builder](help:search-syntax#query-builder) write the search for you.

![The search syntax help popover listing fields and examples](search-syntax-help-popover.png)

## Suggestions as you type

Every box that takes this language suggests as you type. Start a field name and it offers the fields that begin that way (`se` offers `set:`); after the colon it offers that field's values: sets, tags, languages, locations, conditions, `is:` flags and each game's own values.

![Typing set:dom in the Collection search box lists Dominaria first, then other sets containing "dom"](search-autocomplete.png)

- **Tab** completes the first suggestion (or the one you picked).
- **↑** and **↓** pick a suggestion; **Enter** then completes it.
- **Esc** hides the list.

A plain **Enter**, without picking a suggestion, still runs the search as before, so typing a card name and pressing **Enter** works the same. Values with spaces are put in quotes for you.

## Query builder

Don't want to remember the syntax? Click the **Query builder** button at the right of a search box to build the search by clicking. It's on every box that takes this language: Collection, a location's page, Locations, a binder's Unplaced pool, the **Listings** tab, dashboard search widgets, tag rules, lane rules, the Scan page's validation box and a binder's foil rule.

The builder shows your search as rows. Each row is one condition: a **Field**, an **Operator** and a **Value**.

![The query builder with four conditions, the search text underneath and a preview of five matching cards](search-query-builder.png)

- **Add condition** adds a row. **Add group** adds a group of rows inside the current one, for searches like "(goblins or elves) that are green".
- **Match ALL of these** means every row must match (AND). Switch a group to **ANY** to let any one row match (OR).
- **NOT** on a row or a group excludes the cards that match it.
- The value box fits the field: set, tag, language and location lists, a date picker (by day, month or year), an amount for prices, color toggles for Magic, and a list of known values for each game's own fields. Some fields let you pick several values, which means "is any of them".
- The arrows move a row or group up or down, and you can duplicate or remove it.
- To move a row or group anywhere, including into or out of a group, drag it by its grip (the dotted handle at its left). A line shows where it will land; drop it on a group's **Add condition** bar to put it at the end of that group.

Underneath, **Search text** shows the search as you build it, and **In plain words** says what it will find. You can also edit the search text directly, and the rows update to match. Rows with a problem, such as a missing value or a date that can't be read, say what's wrong.

Opening the builder on a box that already has a search turns that search into rows, so you can change it. The fields offered follow the game selected in the top bar (or the game of the rule you're editing), and each box only offers the fields it understands. For example, tag rules leave out location, tags, prices and dates.

**Apply** (or **Ctrl+Enter**) puts the search text into the box. It doesn't run the search: press **Enter** or the box's own button as usual.

### Keyboard shortcuts

These work on the row you're in. The keyboard button at the bottom of the builder lists them too.

| Keys | What they do |
|---|---|
| **Alt+R** | Add a condition after this row (or at the end of this group). |
| **Alt+G** | Add a group after this row (or at the end of this group). |
| **Alt+↑** / **Alt+↓** | Move this row up or down. |
| **Alt+C** | Duplicate this row. |
| **Alt+Del** | Remove this row. |
| **Alt+N** | Turn **NOT** on or off. |
| **Alt+O** | Switch the group between **ALL** and **ANY**. |
| **Ctrl+Enter** | Apply. |

### Preview

**Preview**, beside the rows (below them on a narrow screen), shows how many cards the search finds and the first few, updating a moment after you stop editing. It looks where the box looks: your collection (only the sites you can see), the location whose page you're on, your active listings on the **Listings** tab, or the game's card catalog for a binder's foil rule. Rule boxes (tag rules, lane rules, scan validation) preview against your collection. Fix any rows with problems first; the preview waits until the search can be read.

### Templates, saved and recent searches

The buttons along the top of the builder load a search into it, replacing what's there. Nothing changes in the box until you press **Apply**.

![The Templates menu listing starter searches such as Worth $10 or more, Foils and Not Near Mint](search-query-templates.png)

- **Templates** offers ready-made starting points, such as **Worth $10 or more**, **Foils**, **Not Near Mint** or **Added this month**. A box only offers the templates it can use, so **Sales ▸ Listings** offers **Listed on eBay** and Magic offers **Rare and up**.
- **Saved** lists the searches you've saved, then those shared with everyone. Saved searches are kept per kind of box and per game, so a Listings search doesn't show up on the Collection page.
- **Recent** lists the last 10 searches you applied in this kind of box for this game. **Clear recent searches** empties the list.
- **Save search** keeps the current search under a name. Saving under a name you already use replaces that search. Administrators can tick **Share with everyone** to give every user the search; only administrators can change or delete shared searches.

> [!TIP]
> When an administrator corrects a set code, saved and recent searches are updated to match, so they keep finding the same cards.

## The basics

| You type | What it finds |
|---|---|
| `bolt` | Cards whose name contains "bolt". |
| `lightning bolt` | Names containing both "lightning" and "bolt". |
| `"lightning bolt"` | Names containing the exact phrase. |
| `!"Lightning Bolt"` | Cards named exactly Lightning Bolt. |
| `t:dragon` | Cards whose type contains "dragon". |
| `t:dragon c:r` | Both must match (a space means AND). |
| `t:dragon or t:angel` | Either one can match. |
| `-is:foil` | Excludes matching cards. |
| `(t:goblin or t:elf) c:g` | Parentheses group terms. |

Things to know:

- Searches ignore upper and lower case.
- Put quotes around a value that contains spaces, for example `t:"legendary creature"` or `loc:"red binder"`.
- `or` can be typed as `or` or `OR`.
- A field name the game doesn't recognize is treated as a name search.

## Operators

Put an operator between the field name and the value, with no spaces: `cmc>=3`.

| Operator | Meaning | Example |
|---|---|---|
| `:` | Contains, or "has" for colors and flags | `t:elf` |
| `=` | Exactly equals | `cond=nm` |
| `!=` | Doesn't equal | `set!=dom` |
| `<` | Less than | `cmc<3` |
| `>` | Greater than | `hp>100` |
| `<=` | Less than or equal | `level<=4` |
| `>=` | Greater than or equal | `r>=rare` |
| `-` before a term | Not | `-tag:trade` |
| `not:` | Same as `-is:` | `not:foil` |

The comparison operators (`<`, `>`, `<=`, `>=`) only work on fields that hold numbers or ordered values. The tables below mark these fields with "supports < >".

## Fields for every game

These fields work in collection search for every game.

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| name | `n` | `name:bolt` | Card name (bare words do the same). |
| set | `s`, `e`, `edition` | `set:dom` | Set code, exactly. |
| cn | `number` | `cn:123` | Collector number, exactly. |
| type | `t` | `t:creature` | Words in the card's type. |
| rarity | `r` | `r:rare` | Rarity. Supports < > (see **Rarity order** below). |
| color | `c`, `id`, `ci`, `identity`, `commander` | `c:wu` | Magic colors (see below). |
| condition | `cond` | `cond:nm` | Your copy's condition. |
| lang | `language` | `lang:ja` | Your copy's language. |
| location | `loc` | `loc:binder` | The name of the location the card is in. |
| site | | `site:shop` | The name of the site the card's location belongs to. |
| lane | | `lane:2` | The lane of a box split into lanes. The name must match exactly, so `lane:1` doesn't find lane 10. Use quotes for a name with spaces: `lane:"Top row"`. See [Lanes](help:locations#lanes). |
| tag | `tags` | `tag:trade` | One of your tags on the card. |
| is | `not` | `is:foil` | Flags on your copy (see below). |
| grader | | `grader:psa` | The company that graded your copy: `psa`, `bgs`, `cgc`, `sgc`, `tag` or `other`. |
| grade | | `grade>=9` | A graded copy's grade. Supports < >. Words work too, for example `grade:authentic`. |
| cert | | `cert:12345678` | A graded copy's certification number, exactly. |
| foil | | `foil:true` | Foil (`true`) or non-foil (`false`). |
| price | | `price>=5` | Your copy's market price. Supports < >. |
| date | | `date>=2024-03` | The date your copy was added. Supports < >. |

### Details

- **Rarity order.** `r>=rare` finds rares and better, and `r<rare` the rarities below rare. Each game has its own order. See [Rarity order](#rarity-order).
- **Language.** Use a code such as `en`, `ja`, `de`, `fr`, `it`, `es`, `pt`, `ko`, `ru`, `zhs` or `zht`. Magic's one-off languages work too, such as `lang:tlh` (Klingon), `lang:dw` (Dwarven) and `lang:qya` (Quenya). Many spellings also work, such as `lang:jp`, `lang:japanese` or `lang:klingon`. Cards with no language set count as English.
- **Tags.** `tag:foo` matches any tag containing "foo". `tag=foo` matches the tag "foo" exactly. `-tag:foo` finds cards without it.
- **Location.** `loc:binder` matches every location with "binder" in its name. Use `loc="Red Binder"` for one exact location.
- **Site.** `site:shop` matches every site with "shop" in its name. Use `site="Card Shop"` for one exact site, and `-site:shop` for cards everywhere else. Cards with no location count as being in the **Default** site. You only ever find cards in sites you have access to.
- **Price.** `price>=5` finds copies whose current market price is $5 or more, and `price<1` finds those under $1. Traded copies have no price. A search with `price` takes a little longer, because prices are looked up for every card it checks.
- **Date added.** Give a day (`2024-03-15`), a month (`2024-03`) or a year (`2024`). `date:2024` finds copies added during 2024, `date>=2024-03` those added in March 2024 or later, and `date<2024` those added before 2024.

### Rarity order

| Game | Order (lowest first) | Short forms |
|---|---|---|
| Magic and games not listed | common, uncommon, rare, mythic | `c`, `u`, `r`, `m` (also `s` special, `b` bonus) |
| Final Fantasy TCG | Common, Rare, Hero, Legend | `c`, `r`, `h`, `l` (also `s` Starter, `p` Promo) |
| One Piece Card Game | C, UC, R, SR, SEC | The words work too, for example `r>="super rare"` or `r:leader`. |
| Riftbound | Common, Uncommon, Rare, Epic, Showcase | |

Rarities outside the order, such as Final Fantasy's Starter and Promo, are found by name (`r:promo`) but never by `<` or `>`. `r!=hero` finds every rarity except Hero, including those. With **All Games** selected, each game's cards follow that game's order. `r:` with a word of three or more letters also finds rarities that contain it, for example `r:holo` finds Pokémon's Holo Rare and Shiny Holo Rare.

### is: flags

| Flag | Finds |
|---|---|
| `is:foil` | Foil copies. |
| `is:nonfoil` | Non-foil copies. |
| `is:missing` | Copies flagged as missing, for example by an audit. |
| `is:missingdb` | Copies flagged because the card couldn't be found in the card catalog. |
| `is:graded` | [Graded cards](help:slabs) (slabs). `is:slab` does the same. |
| `is:buylist` | Copies of cards still wanted on the [Buy List](help:buy-list). |
| `is:bulk` | Copies that count as bulk at today's market price, under the [bulk pricing](help:pricing-rules#bulk-pricing) rules. `loc:Bulk -is:bulk` finds cards worth pulling out of bulk. Not allowed in tag rules or lane rules. |

Use `-is:foil` or `not:foil` for the opposite. For Magic, collection search also understands the printing flags listed under [is: flags in card search](help:search-syntax#is-flags-in-card-search), such as `is:commander` or `is:reprint`. An `is:` flag OmniCard doesn't know finds nothing.

### Magic colors

Colors use the letters W (white), U (blue), B (black), R (red) and G (green), or the words `white`, `blue`, `black`, `red`, `green`.

| You type | Finds |
|---|---|
| `c:r` | Cards that include red. |
| `c:wu` or `c>=wu` | Cards that include white and blue (and maybe more). |
| `c=wu` | Exactly white and blue. |
| `c<=wu` | Only white, blue, or both. Nothing else. |
| `c!=wu` | Anything except exactly white and blue. |
| `c:colorless` or `c:c` | Colorless cards and lands. |
| `c:multicolor` or `c:multi` | Cards with two or more colors. |

When Magic is selected in the top bar, `id:` (also `ci:`, `identity:`, `commander:`) searches **color identity** instead, so `t:land id:multi` finds lands whose identity has two or more colors. It takes the same values as `c:`, plus a number for how many colors, for example `id>=3`. With other games or **All Games** selected, `id:` behaves the same as `c:`.

## Magic: The Gathering

### Extra fields in collection search

When Magic is selected in the top bar, collection search also understands these fields.

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| oracle | `o` | `o:"draw a card"` | Words in the rules text. |
| fulloracle | `fo` | `fo:trample` | Rules text including reminder text. |
| flavor | `ft` | `ft:goblin` | Words in the flavor text. |
| artist | `a` | `a:"rebecca guay"` | Illustrator name. |
| watermark | `wm` | `wm:azorius` | Watermark. |
| cmc | `mv`, `manavalue` | `cmc>=7` | Mana value. Supports < >. |

For `cmc`, use `-cmc:3` rather than `cmc!=3`.

Collection search for Magic also understands the card search fields below, such as `pow>=5`, `kw:flying`, `f:modern` or `usd<1`. They describe the printing you own. A few keep their collection meaning: `c` uses the **Magic colors** rules above and `id` is color identity, `lang` is your copy's language, and `date` is the date your copy was added (use `year` for the printing's release year).

### Card search (full Scryfall syntax)

When you look up a Magic card to add or to correct a scan, the search supports nearly all of [Scryfall's syntax](https://scryfall.com/docs/syntax).

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| name | `n` | `n:bolt` | Card name. |
| set | `s`, `e`, `edition` | `s:dom` | Set code, or words in the set name. `set=` matches the code only. |
| block | | `block:innistrad` | Words in the set name. |
| st | `settype` | `st:masters` | Set type (expansion, masters, commander, …). |
| cn | `number` | `cn>=300` | Collector number. Supports < >. |
| type | `t` | `t:"legendary creature"` | Type line. |
| oracle | `o` | `o:"~ deals 3"` | Rules text. `~` stands for the card's own name. |
| fulloracle | `fo` | `fo:trample` | Rules text including reminder text. |
| keyword | `kw` | `kw:flying` | Keyword ability. |
| mana | `m`, `manacost` | `m:{2}{W}{W}` | Mana cost. `m:2ww` also works. `=` means exactly. |
| cmc | `mv`, `manavalue` | `mv<=2` | Mana value. Supports < >. |
| power | `pow` | `pow>=5` | Power. Supports < >, and `pow>tou`. |
| toughness | `tou` | `tou<3` | Toughness. Supports < >. |
| loyalty | `loy` | `loy>=5` | Starting loyalty. Supports < >. |
| defense | `def` | `def>=4` | Battle defense. Supports < >. |
| pt | `powtou` | `pt:2/2` | Power and toughness together. |
| colors | `c`, `color` | `c:rg` | Card colors. |
| identity | `id`, `ci`, `commander` | `id<=wu` | Color identity, for Commander. |
| produces | | `produces:g` | Colors of mana the card can make. |
| devotion | | `devotion>=3` | Number of colored mana symbols. Supports < >. |
| rarity | `r` | `r>=rare` | Rarity. Supports < >. |
| artist | `a` | `a:"rebecca guay"` | Illustrator. |
| flavor | `ft` | `ft:goblin` | Flavor text. |
| watermark | `wm` | `wm:azorius` | Watermark. |
| has | | `has:watermark` | `watermark`, `indicator` or `flavor`. |
| border | | `border:borderless` | Black, white, silver or borderless. |
| frame | | `frame:showcase` | Frame year (`2015`) or effect (`showcase`, `extendedart`). |
| stamp | | `stamp:acorn` | Security stamp. |
| layout | | `layout:transform` | Card layout. |
| game | | `game:arena` | Where it's available: paper, mtgo or arena. |
| in | | `in:paper` | Same as `game:`. |
| lang | `language` | `lang:ja` | Printing language. |
| year | | `year>=2020` | Release year. Supports < >. |
| date | | `date>=2024-01-01` | Release date. Supports < >. |
| usd | | `usd<1` | US dollar price. Supports < >. |
| eur | | `eur<1` | Euro price. Supports < >. |
| tix | | `tix<5` | MTGO ticket price. Supports < >. |
| edhrec | | `edhrec<1000` | EDHREC popularity rank (lower is more popular). |
| format | `f`, `legal` | `f:modern` | Legal or restricted in a format. |
| banned | | `banned:legacy` | Banned in a format. |
| restricted | | `restricted:vintage` | Restricted in a format. |

Colors and identity in card search work like the **Magic colors** table above, and also accept `m` for multicolor and a number for how many colors a card has, for example `c>=2`.

#### is: flags in card search

In card search, `is:` describes the printing, not your copy.

| Group | Flags |
|---|---|
| Finish | `is:foil`, `is:nonfoil`, `is:etched`, `is:glossy` |
| Printing | `is:promo`, `is:reprint`, `is:firstprint`, `is:reserved`, `is:digital`, `is:booster`, `is:oversized`, `is:variation`, `is:hires` |
| Art | `is:fullart`, `is:textless`, `is:spotlight` |
| Mana | `is:colorless`, `is:multicolor` (or `is:gold`), `is:hybrid`, `is:phyrexian` |
| Layout | `is:split`, `is:flip`, `is:transform`, `is:meld`, `is:leveler`, `is:dfc`, `is:mdfc`, `is:adventure`, `is:token` |
| Card kind | `is:permanent`, `is:spell`, `is:land`, `is:creature`, `is:vanilla`, `is:commander` |
| Other | `is:gamechanger`, `is:contentwarning`, `is:funny` |

#### Ordering card search results

Add these anywhere in a card search to change the result order. They don't filter anything.

| Directive | Values |
|---|---|
| `order:` | `name`, `cmc`, `power`, `toughness`, `loyalty`, `released`, `rarity`, `color`, `usd`, `eur`, `tix`, `edhrec`, `set`, `artist`, `cn` |
| `direction:` | `asc` or `desc` |
| `unique:` | `cards` (one result per card name), `art` (one per artwork) or `prints` (every printing, the default) |

Example: `t:dragon order:usd direction:desc` lists the priciest dragons first.

> [!NOTE]
> `order:` only works in card search. To sort your collection, click a column header on the Collection page.

## One Piece Card Game

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| cost | | `cost:4` | Play cost. |
| power | `pow` | `power:5000` | Power. |
| counter | `ctr` | `counter>=1000` | Counter value. Supports < >. |
| life | | `life:5` | Leader life. |
| attribute | `attr` | `attribute:slash` | Attribute (Slash, Strike, …). |
| subtype | `sub`, `trait` | `subtype:straw` | Subtype or trait. |

`cost` and `power` match the value you type. Only `counter` supports < >. In card search, `color:red` also finds cards by color, and `set:` matches the set code or set name.

## Riftbound

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| domain | `d` | `domain:body` | Any of a card's domains. |
| energy | | `energy>=4` | Energy cost. Supports < >. |
| might | `m` | `might>=5` | Might. Supports < >. |
| power | `pow` | `power>=3` | Power. Supports < >. |
| supertype | `super` | `supertype:champion` | Supertype. |

In card search, `set:` matches the set code or set name, and `cn:` supports < >.

## Pokémon

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| hp | | `hp>=200` | Hit points. Supports < >. |
| stage | | `stage:basic` | Evolution stage. |

## Yu-Gi-Oh!

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| attribute | `attr` | `attribute:dark` | Monster attribute (DARK, LIGHT, …). |
| level | `lvl`, `rank` | `level>=8` | Level or Rank. Supports < >. |
| atk | | `atk>=3000` | ATK. Supports < >. |
| def | | `def>=2500` | DEF. Supports < >. |

## Final Fantasy TCG

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| element | `e`, `el`, `c`, `color` | `element:fire` | Element. |
| cost | | `cost>=5` | Casting cost. Supports < >. |
| power | `pow` | `power>=8000` | Power. Supports < >. |
| job | | `job:warrior` | Job. |
| category | `cat` | `category:vii` | Category, for example VII or XIV. |

Element shorthands: `f` Fire, `i` Ice, `l` Lightning, `w` Water, `wi` Wind, `ea` Earth, `li` Light, `d` Dark. So `e:f` finds Fire cards.

- **Several elements.** `e:fire` finds every card with Fire among its elements, including Fire and Earth cards. `e=fire` finds only cards whose one element is Fire, and `e="fire,earth"` cards that are exactly Fire and Earth. `e:light` finds Light cards, not Lightning ones.
- **Category** works the same way: `category:vi` finds VI cards, including cards that are VI and DFF, but not VII or XVI.
- **Numbers.** `cost:1` finds cost 1 only, not 10, and `power:1000` finds 1000, not 10000.
- **Rarity** follows Common, Rare, Hero, Legend: `r<hero` finds Commons and Rares, and `r>=h` finds Heroes and Legends.
- **Colors.** Final Fantasy cards have elements instead of colors, so `c:` and `color:` search elements: `c:fire` is the same as `e:fire`.

> [!WARNING]
> In Final Fantasy TCG, `e:` means element, not set. Use `s:` or `set:` to search by set.

## Cyberpunk TCG

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| color | `c` | `c:red` | Color: Red, Green, Blue or Yellow. |
| cost | | `cost<=3` | Cost. Supports < >. |
| power | `pow` | `power>=6` | Power. Supports < >. |
| ram | | `ram<=2` | RAM. Supports < >. |
| trait | `traits` | `trait:arasaka` | Trait, for example Arasaka, Merc or Samurai. |
| eddies | `eddie` | `eddies:true` | Whether the card has the Eddies icon (`true` or `false`). |
| text | `o`, `oracle` | `o:blocker` | Rules text. |

Color shorthands: `r` Red, `g` Green, `b` Blue, `y` Yellow. So `c:g` finds Green cards.

Sets without a code on TCGplayer use a number as their code (for example `set:24855`). In card search, `set:` also matches the set name, for example `set:"night city"`.

## Disney Lorcana

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| ink | `color`, `c` | `ink:ruby` | Ink: Amber, Amethyst, Emerald, Ruby, Sapphire or Steel. |
| cost | | `cost<=3` | Ink cost. Supports < >. |
| strength | `str` | `str>=4` | Strength. Supports < >. |
| willpower | `will`, `wp` | `will>=5` | Willpower. Supports < >. |
| lore | | `lore>=2` | Lore value. Supports < >. |
| classification | `class`, `trait` | `class:villain` | Classification, for example Storyborn, Hero, Villain or Princess. |
| franchise | `movie`, `property` | `franchise:"lion king"` | The film or series the card comes from. |
| version | `subtitle` | `version:"mysterious sage"` | The character's version, the line under the name. |
| inkable | `inkwell` | `inkable:yes` | Whether the card can go into the inkwell (`yes` or `no`). |
| text | `o`, `oracle` | `o:rush` | Rules text. |

Set codes are the set numbers printed on the cards, so `set:1` finds The First Chapter. Card numbers include the set size, as printed: `cn:54/204`.

## Star Wars: Unlimited

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| aspect | `asp`, `color`, `c` | `aspect:villainy` | Aspect: Vigilance, Command, Aggression, Cunning, Heroism or Villainy. |
| cost | | `cost<=3` | Cost. Supports < >. |
| power | `pow` | `power>=4` | Power. Supports < >. |
| hp | `health` | `hp>=6` | HP, including a base's HP. Supports < >. |
| arena | | `arena:space` | A unit's arena: Ground or Space. |
| trait | `traits` | `trait:jedi` | Trait, for example Jedi, Imperial or Bounty Hunter. |
| text | `o`, `oracle` | `o:ambush` | Rules text. |

Aspects also go by their colors: `c:blue` Vigilance, `c:green` Command, `c:red` Aggression, `c:yellow` Cunning, `c:white` Heroism, `c:black` Villainy.

- **Several aspects.** `aspect:villainy` finds every card with Villainy among its aspects. `aspect=villainy` finds only cards whose one aspect is Villainy.
- **Rarity** follows Common, Uncommon, Rare, Legendary: `r>=rare` finds Rares and Legendaries. Special (starter-deck) cards are outside that order; find them with `r:s`.
- **Card types** are Leader, Base, Unit, Event and Upgrade: `t:leader`.

Set codes are the codes printed on the cards, so `set:sor` finds Spark of Rebellion. Hyperspace, Showcase and other variants are separate printings with their own numbers.

## Union Arena

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| color | `colour`, `c` | `c:purple` | Color: Blue, Green, Purple, Red or Yellow. Shorthands: `b` (or `u`), `g`, `p`, `r`, `y`. |
| series | `title` | `series:bleach` | The series the card comes from, for example BLEACH or Jujutsu Kaisen. |
| energy | `need` | `energy<=2` | Energy needed to play the card. Supports < >. |
| ap | `apcost` | `ap=2` | Action points it costs to play. Supports < >. |
| bp | `power`, `pow` | `bp>=3500` | Battle points. A card printed *3000+* counts as 3000. Supports < >. |
| generates | `gen` | `gen:pp` | The energy the card generates, as printed (P, YY, G+ and so on). |
| affinity | `affinities`, `trait`, `traits` | `affinity:"phantom troupe"` | Affinity, for example Stern Ritters or Survey Corps. |
| trigger | `trig` | `trigger:raid` | Trigger: Draw, Active, Get, Raid, Color, Special or Final, or words in its text. |
| text | `o`, `oracle` | `o:step` | Rules text. |

- **Rarity** follows C, U, R, SR, UR, with each parallel just above its base rarity: `r>=sr` finds Super Rares, their parallels and Ultra Rares. TCGplayer writes the parallel stars as `*`, so `r=sr**` finds only SR★★ cards. Action Point (`AP`), Special (`SP`) and Precious Booster (`PcC`, `PcR` and so on) rarities are outside that order; find them with `r:ap` and the like.
- **Card types** are Character, Event, Site and Action Point: `t:site`.
- **Card numbers** leave out the product code in front: a card printed *UE01BT/BLC-1-001* has the number `BLC-1-001`, so `cn:blc-1-001` finds the regular card, its parallels and its promo reprints.

Set codes are TCGplayer's product codes, so `set=ue01bt` finds the BLEACH booster. Release event cards have their own code ending in `_RE` (`set=ue01bt_re`), and `set:ue01bt` finds both, because `set:` also matches the set name.

## Flesh and Blood

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| color | `colour`, `c` | `c:red` | Pitch color: Red, Yellow or Blue. Shorthands: `r`, `y`, `b` (or `u`). |
| pitch | `pv` | `pitch=3` | Pitch value: 1 for red, 2 for yellow, 3 for blue. Supports < >. |
| class | `cls` | `class:ninja` | Class, for example Warrior, Guardian, Ninja or Generic. |
| talent | `tal` | `talent:draconic` | Talent, for example Light, Shadow, Draconic or Elemental. |
| subtype | `sub` | `sub:aura` | Subtype, for example Attack, Aura, Item, Head or Young. |
| cost | | `cost<=1` | Resource cost. Supports < >. |
| power | `pow` | `pow>=6` | Power. Supports < >. |
| defense | `defence`, `def` | `def=3` | Defense. Supports < >. |
| life | `hp` | `life>=40` | A hero's life. Supports < >. |
| intellect | `int` | `int=4` | A hero's intellect. Supports < >. |
| text | `o`, `oracle` | `o:"go again"` | Rules text. |

- **Several values.** A card with two classes or talents (for example Necromancer and Pirate) is found by either: `class:pirate`. `class=pirate` finds only cards whose one class is Pirate.
- **Rarity** follows Token, Basic, Common, Rare, Super Rare, Majestic, Legendary, Fabled: `r>=majestic` finds Majestics, Legendaries and Fableds. Marvel, Promo and other special rarities are outside that order; find Marvels with `r:v` and promos with `r:p`.
- **Card types** include Action, Attack Reaction, Defense Reaction, Instant, Equipment, Weapon and Hero: `t:equipment`.
- **Card names** carry the pitch color, as TCGplayer lists them: *Snatch (Red)*.

Set codes are the codes printed in the card numbers, so `set:hnt` finds The Hunted and `cn:hnt001` finds its first card. A product that holds cards from several printed codes, such as a Silver Age chapter, keeps TCGplayer's code.

## Gundam Card Game

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| color | `colour`, `c` | `c:blue` | Color: Blue, Green, Purple, Red or White. Shorthands: `b` (or `u`), `g`, `p`, `r`, `w`. |
| level | `lv`, `lvl` | `lv<=3` | Level. Supports < >. |
| cost | | `cost=2` | Cost. Supports < >. |
| ap | `attack`, `power`, `pow` | `ap>=4` | Attack points (AP). Supports < >. |
| hp | `health` | `hp>=5` | Hit points (HP). Supports < >. |
| trait | `traits` | `trait:zeon` | Trait, for example Earth Federation, Zeon, Newtype or Academy. |
| zone | | `zone:space` | The zone a Unit can fight in: Space or Earth. |
| link | | `link:"amuro ray"` | Link condition: the Pilot or trait a Unit links with. |
| text | `o`, `oracle` | `o:repair` | Rules text. |

- **Several traits.** A card with two traits is found by either: `trait:newtype`. `trait=zeon` finds only cards whose one trait is Zeon, and `trait:zeon` doesn't find Neo Zeon cards; use `trait:"neo zeon"` for those.
- **Rarity** follows Common, Uncommon, Rare, Legend Rare, with each parallel just above its base rarity (C, C+, C++, U, U+, R, R+, LR, LR+, LR++): `r>=lr` finds Legend Rares and their parallels, and `r=r+` finds only R+ cards. Promo cards are outside that order; find them with `r:p`.
- **Card types** are Unit, Pilot, Command, Base, Resource, EX Base and EX Resource: `t:pilot`.
- **Card numbers** are shared by a card's parallels and promo versions, so `cn:gd01-070` finds them all.

Set codes are TCGplayer's codes, which match the cards, so `set:gd01` finds Newtype Rising and `set:st02` the second starter deck. Promotional cards are in `GCG-PR`.

## Sorcery: Contested Realm

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| color | `colour`, `c`, `element`, `el` | `c:fire` | Element: Air, Earth, Fire or Water. Shorthands: `a`, `e`, `f`, `w`. |
| cost | `mana`, `mv` | `cost<=2` | Mana cost. Supports < >. |
| threshold | `th` | `th:ff` | Threshold, one letter per element symbol (A, E, F, W), for example `th:ff` or `th:aefw`. |
| power | `pow`, `atk` | `pow>=4` | Power. Supports < >. |
| defense | `def` | `def>=3` | Defense. Supports < >. |
| life | | `life=20` | An Avatar's or Site's life. Supports < >. |
| category | `cat` | `cat:site` | Card category: Avatar, Site, Spell or Token. |
| subtype | `st` | `st:beast` | Subtype, for example Mortal, Beast, Spirit or Undead. |
| typeline | `tl` | `tl:desperation` | The printed type line, for example *Elite Magic of dire desperation*. |
| text | `o`, `oracle` | `o:genesis` | Rules text. |
| flavor | `ft` | `ft:unicorn` | Flavor text. |

- **Several elements.** A card of two elements is found by either: `c:water`. `c=water` finds only cards whose one element is Water.
- **Rarity** follows Ordinary, Exceptional, Elite, Unique: `r>=elite` finds Elites and Uniques. Shorthands: `o`, `e`, `el`, `u`. Promo cards are outside that order; find them with `r:p`.
- **Card types** are Minion, Magic, Aura, Artifact, Site and Avatar: `t:minion`.
- **Card numbers.** Sorcery cards print none, so `cn:` finds nothing.

Set codes are TCGplayer's codes, so `set:a` finds Alpha, `set:b` Beta and `set:art` Arthurian Legends.

## Digimon Card Game

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| color | `colour`, `c` | `c:purple` | Color: Red, Blue, Yellow, Green, Black, Purple or White. Shorthands: `r`, `u` (blue), `y`, `g`, `b` (black), `p`, `w`. |
| level | `lv`, `lvl` | `lv=6` | Level. Supports < >. |
| cost | `playcost`, `pc` | `cost<=5` | Play cost (an Option card's use cost). Supports < >. |
| dp | `power`, `pow` | `dp>=12000` | Digimon power (DP). Supports < >. |
| evocost | `digivolve`, `evo` | `evo<=2` | Digivolve cost. Supports < >. |
| form | `stage` | `form:mega` | Form, for example In-Training, Rookie, Champion, Ultimate, Mega, Armor Form or Hybrid. |
| attribute | `attr` | `attr:vaccine` | Attribute: Vaccine, Data, Virus, Free, Variable or Unknown. |
| trait | `traits` | `trait:"royal knight"` | Trait (the card's Digimon type), for example Dragonkin, Royal Knight or X Antibody. |
| text | `o`, `oracle` | `o:blocker` | Main effect text. |
| inherited | `inherit`, `ie` | `inherited:draw` | Inherited effect text. |
| security | `sec` | `security:"play this card"` | Security effect text. |

- **Several colors or traits.** A two-color card is found by either color: `c:red`. `c=red` finds only cards whose one color is Red. In the same way `trait:"royal knight"` finds a *Holy Warrior/Royal Knight*, and `trait:knight` doesn't find it.
- **Rarity** follows Common, Uncommon, Rare, Super Rare, Secret Rare, Special Rare, Ultimate Rare: `r>=sr` finds Super Rares and above. Shorthands: `c`, `u`, `r`, `sr`, `sec`, `sp`, `ur`. Promo cards are outside that order; find them with `r:p`.
- **Card types** are Digimon, Tamer, Option and Digi-Egg: `t:tamer`.
- **Card numbers** are shared by a card's alternate arts and event versions, so `cn:bt1-010` finds them all.

Set codes are the ones the cards print, so `set:bt4` finds Great Legend and `set:ex1` Classic Collection. Release-event and pre-release cards have a set of their own, for example `set:bt26_pr`. Sets that mix cards from several sets keep TCGplayer's codes: `D-PR` for promotion cards, `LM-09` for a Limited Card Pack, `BT01-03A` for Release Special Booster 1.0.

## Dragon Ball Super CCG

| Field | Short forms | Example | What it matches |
|---|---|---|---|
| color | `colour`, `c` | `c:red` | Color: Red, Blue, Green, Yellow, Black or White. Shorthands: `r`, `u` (blue), `g`, `y`, `b` (black), `w`. |
| cost | `energy`, `e` | `cost<=3` | Energy cost. Supports < >. Cards that cost X aren't found by cost. |
| power | `pow` | `power>=20000` | Power. Supports < >. A Leader has the power of each side. |
| combo | `combopower` | `combo>=10000` | Combo power. Supports < >. |
| combocost | `comboenergy` | `combocost=0` | Combo cost. Supports < >. |
| zcost | `zenergy` | `zcost<=2` | Z-Energy cost of a Z-Card. Supports < >. |
| character | `char` | `char:"son goku"` | Character, for example Son Goku, Vegeta or Trunks: Future. |
| trait | `traits` | `trait:saiyan` | Special trait, for example Saiyan, Android, Frieza's Army or Universe 7. |
| era | `saga` | `era:frieza` | Era, for example Frieza Saga or Universe Survival Saga. |
| text | `o`, `oracle` | `o:blocker` | Skill text. A Leader's covers both sides. |

- **Several colors, traits or characters.** A two-color card is found by either color: `c:blue`. `c=blue` finds only cards whose one color is Blue. In the same way `trait:saiyan` finds a *Saiyan/Earthling*.
- **Rarity** follows Common, Uncommon, Rare, Super Rare, Special Rare, Secret Rare, God Rare: `r>=sr` finds Super Rares and above. Shorthands: `c`, `u`, `r`, `sr`, `spr`, `scr`, `gdr`. Promo, Starter Rare, Expansion Rare, Special Leader Rare and the rarities made for a single set are outside that order; find them by name, for example `r:p`, `r:st`, `r:ex` or `r:"giant force"`.
- **Card types** are Leader, Battle, Extra, Unison and their Z versions: `t:leader`, `t:z-battle`.
- **Card numbers** are shared by every version of a card, so `cn:bt14-041` finds them all.

Set codes are the ones the cards print, so `set:bt14` finds Cross Spirits, `set:tb1` Tournament of Power and `set:ex03` Ultimate Box. Pre-release and release-event cards have a set of their own (`set:bt14_pr`), and so does a second edition (`set:bt10_re`). Starter deck cards are in the booster set they came out with. Sets that mix cards from several sets keep TCGplayer's codes, for example `PR` for promotion cards and `TPR` for tournament promos.

For Pokémon, Yu-Gi-Oh!, Final Fantasy TCG, Cyberpunk TCG, Disney Lorcana, Star Wars: Unlimited, Union Arena, Flesh and Blood, Gundam Card Game, Sorcery: Contested Realm, Digimon Card Game and Dragon Ball Super CCG, `<` and `>` compare numbers when both sides are numbers. In card search, `set:` matches the set code or set name.

## Searching with All Games selected

When **All Games** is selected in the top bar, collection search still works across every game, with two differences:

- Game fields only work by their full name, such as `artist:`, `cmc>=3`, `element:fire` or `hp>=100`. Short forms that belong to one game (like `a:` or `mv`) are treated as a name search.
- A field several games share, such as `power`, matches cards from each game that has it.

Select a single game for the full set of short forms.

## Example searches

| Search | Finds |
|---|---|
| `t:creature c=g cmc<=2` | Mono-green creatures with mana value 2 or less (Magic). |
| `r>=rare -is:foil loc:bulk` | Non-foil rares and mythics in locations named "bulk". |
| `tag:trade or tag:sell` | Cards tagged trade or sell. |
| `lang:ja is:foil` | Japanese foil copies. |
| `set:dom -cond:nm` | Dominaria cards that aren't Near Mint. |
| `price>=10 date>=2025` | Copies worth $10 or more that you added in 2025 or later. |
| `o:"draw a card" t:instant` | Instants that draw a card (Magic). |
| `e:f cost>=5` | Fire cards costing 5 or more (Final Fantasy TCG). |
| `hp>=200 stage:basic` | Basic Pokémon with 200+ HP. |
| `level>=8 attr:dark` | Level 8+ DARK monsters (Yu-Gi-Oh!). |
| `might>=5 domain:body` | Body cards with 5+ might (Riftbound). |
| `c:r ram<=2 trait:merc` | Red Mercs with RAM 2 or less (Cyberpunk TCG). |
| `ink:amethyst class:villain cost<=4` | Amethyst villains costing 4 or less (Disney Lorcana). |
| `aspect:villainy arena:space cost<=3` | Villainy space units costing 3 or less (Star Wars: Unlimited). |
| `series:"jujutsu kaisen" c:purple trigger:raid` | Purple Jujutsu Kaisen cards with a Raid trigger (Union Arena). |
| `class:ninja c:red cost<=1` | Red Ninja cards costing 1 or less (Flesh and Blood). |
| `trait:zeon t:unit lv<=4` | Zeon Units of level 4 or less (Gundam Card Game). |
| `c:fire cat:spell cost<=2` | Fire spells costing 2 or less (Sorcery: Contested Realm). |
| `c:purple form:mega dp>=12000` | Purple Megas with 12000 DP or more (Digimon Card Game). |
| `char:vegeta c:blue power>=20000` | Blue Vegeta cards with 20000 power or more (Dragon Ball Super CCG). |
| `t:dragon order:usd direction:desc` | Dragons, most expensive first (Magic card search). |

## Troubleshooting

- **No results.** Check that the right game is selected in the top bar, and that values with spaces are in quotes.
- **A field seems to be ignored.** It may not apply where you're searching. For example, `tag:` only works in collection search, and `order:` only works in card search.
- **`set:` finds nothing.** In collection search, `set:` needs the set code, such as `set:dom`, not the set name.
- **Numbers compare oddly.** Only fields marked "supports < >" compare by value. Others match the text you type.
