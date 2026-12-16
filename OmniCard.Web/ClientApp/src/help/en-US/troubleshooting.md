# Troubleshooting

Answers to the problems people run into most often, from missing sections and wrong matches to missing prices, edit conflicts and camera trouble. Each answer starts with the message you might see, where there is one.

## A section or button is missing

*You don't have permission to view this section. Ask an administrator if you need access.*

*You don't have permission to do that.*

What you can see and do in OmniCard depends on your role and permissions. If a sidebar item, a section of Administration, or a button such as **Delete** is missing or refuses to work, your account doesn't include that permission.

- Ask an administrator to change your role or give you the permission. See [Administration](help:administration).
- Once they've saved the change, move to another page. Your sidebar and buttons update without signing out.
- Some things are for administrators only, whatever their role: managing users, roles and sites, tag rules, watched scan folders, resetting the collection, changing the catalog update schedule, changing receipt and scan badge settings, and setting up the customer kiosk.

![The message shown when you open a section you don't have access to](troubleshooting-no-access.png)

## You can see a site but can't change it

*You only have read access to that site.*

*This card is in …, which you can only view. Ask an administrator for write access to change it.*

An administrator can give you **Read** or **Write** access to each site. With **Read** you can browse and search its locations and cards, and add them to lists, but you can't change them. On the Locations page these locations are marked **view only**.

When moving a list's cards into place, you might also see *Some cards on this list would be moved out of a site you only have read access to.* Move those cards yourself somewhere you can write to, or ask for **Write** access.

Ask an administrator for **Write** access to the site. See [Administration](help:administration).

## Cards or locations seem to be missing

Check these before assuming something is lost:

- **The game selector.** The selector in the top bar filters most pages to one game. Choose **All Games** to see everything.
- **The site filter.** The Locations page has a **Site** filter. Choose **All Sites**.
- **Hide empty locations.** On the Locations page, empty locations are hidden while this switch is on.
- **The search box.** Clear any search text on the Collection page.
- **Site access.** If cards are in a site you don't have access to, you won't see them at all. Ask an administrator.
- **Trades.** Cards you've traded away no longer count as part of your collection once the trade is finalized. See [Trades](help:trades).

## The Sets page says to pick a game

*Pick a game in the top bar to browse its sets.*

The Sets page shows one game at a time. Choose a game in the top bar instead of **All Games**. See [Sets](help:sets).

## A card matched the wrong printing

OmniCard recognizes a card by its artwork and, for most games, by reading the set code and collector number printed on it. Sometimes it picks the wrong card or the wrong printing of the right card. Fix it on the Scan page before you add the card:

1. Select the card in the scan list.
2. Click **Search catalog**.
3. Type the card's name and pick the correct card and printing from the results.
4. The card is now marked **Corrected** and is already confirmed, so you can add it as usual.

![Correcting a scan with Search catalog](troubleshooting-search-catalog.webp)

OmniCard remembers your corrections when you add the cards, so it gets better at matching that card in future scans.

> [!TIP]
> If the right printing doesn't show up in the search, check **Sets (art fallback)** at the top of the Scan page. When sets are chosen there, the search only looks inside those sets. Remove them to search every set.

If you've already added the wrong card, open it in the [Collection](help:collection), delete it, and add the correct card. You can rescan it, or use **Add card** on its location. See [Scanning cards](help:scanning).

## A scan says No match

*No confident match. Use "Search catalog" to pick the correct card, or "View scan" to read it.*

OmniCard couldn't recognize the card well enough to guess. Click **View scan** to see the photo, then **Search catalog** to pick the card yourself. Common causes:

- **The wrong game is selected.** Check the **Game** at the top of the Scan page.
- **The set is too new.** Ask an administrator to run **Download catalog** for that game.
- **The photo is unclear.** See [Take better photos with your phone](help:troubleshooting#take-better-photos-with-your-phone).
- **Sets (art fallback) is set to the wrong sets.** Clear it to match against all sets.
- **The card is in another language** and the catalog only has English. An administrator can add languages under **Administration ▸ Catalog Data ▸ Languages to download**, for the games that offer them.

## Prices are missing or look wrong

Market prices come from TCGplayer: through Scryfall for Magic: The Gathering, and through TCGCSV for every other game. They're refreshed on the server, by an administrator or by the automatic update schedule.

- **Prices are out of date.** Ask an administrator to run **Update prices** for the game under **Administration ▸ Catalog Data**, or to turn on **Automatic updates** there so prices refresh every day.
- **One card has no price.** Some printings, such as certain promos and older editions, simply don't have a price at the source. OmniCard can't fill those in. A card with no price shows *n/a* when you open it and counts as zero in totals.
- **A foreign card shows the English price.** Non-English printings rarely have their own price, so they use the English printing's price. Japanese Pokémon cards have their own prices.
- **A brand-new card has no price yet.** TCGplayer often lists a new set before it has sales to price it from. The price appears after a later update.
- **Foil and non-foil prices differ.** Check that the card's **Foil** setting is right. Foil copies use the foil price.
- **Sealed product** has its own market price on the Inventory page. See [Inventory](help:inventory).

See [Dashboard](help:dashboard) for how prices feed into your totals.

## Card images are missing

- **New cards with no picture.** The catalog may not have the newest set yet. Ask an administrator to run **Download catalog** for that game.
- **Images load slowly or not at all.** By default, card images can come from outside websites. An administrator can run **Download artwork** under **Administration ▸ Catalog Data** to keep a copy of every image on your server.
- **A few cards never get a picture.** Some cards have no image at the source.

## Someone else changed this item

*This item was changed by someone else. Reload and try again.*

Another person, or another tab or device of yours, saved a change to the same card, order or record after you opened it. OmniCard stopped your save so it wouldn't overwrite their change.

1. Reload the page.
2. Check the item's current details.
3. Make your change again and save.

## Sign-in problems

**Incorrect username or password.** Check your typing. Passwords are case-sensitive, so check Caps Lock too. You can sign in with your email instead of your username if an administrator has added one to your account. If it still fails, ask an administrator to reset your password.

**You keep getting signed out.** If you don't tick **Remember me** when you sign in, you're signed out when you close the browser. Ticking it keeps you signed in on that device for up to 30 days. Clearing your browser's cookies also signs you out.

**Not authenticated. Please sign in.** Your session ended while the page was open. Reload the page and sign in again.

**You forgot your password.** Ask an administrator to require a password reset. They'll give you a setup key. Sign in with your username or email, enter the key, and choose a new password.

**You're asked for a setup key.** Your account is new, or an administrator has required a password reset. Enter the key they gave you and choose a password. If you don't have a key, ask them for one.

**That setup key is incorrect.** Check the key with your administrator. Capitals don't matter, but every letter and number does. After 5 wrong tries the key stops working and you see *Too many incorrect setup keys*. An administrator then has to require a password reset again and give you a new key.

**You're setting up a new server.** Sign in with the built-in **Admin** account (password `admin`), then change that password straight away under **Account ▸ My account**.

## Take better photos with your phone

On a phone, **Take photo** on the Scan page opens the rear camera. OmniCard finds each card in the photo, straightens it and crops it the way a document scanner would. For the best matches:

- Fill as much of the frame with cards as you can, keeping every card fully in view. One card gives the sharpest scan. Several cards work too if you leave a finger-width gap between them (see [Several cards in one photo](help:scanning#several-cards-in-one-photo)).
- Hold the phone **above the cards**. A slight angle is fine; OmniCard straightens it out.
- Use **even light**. Avoid glare and reflections, especially on foils and cards in sleeves or top-loaders. Tilting the card slightly away from a lamp often helps.
- Put the card on a **plain, dark background** that contrasts with its border.
- Make sure the bottom of the card, where the set code and collector number are, is **in focus**. That's what OmniCard reads to find the exact printing. On Cyberpunk TCG, Disney Lorcana and Pokémon cards it's the bottom-left corner.
- Before scanning a pile, set **Condition**, **Card language** and **Foil** at the top of the Scan page. Each new photo gets those settings.

See [Scanning cards](help:scanning).

## The webcam won't start

*Camera permission was denied. Allow camera access in your browser and try again.* Click the camera or lock icon in the browser's address bar, allow the camera, then close and reopen **Use webcam**.

*No camera was found. Connect a webcam and try again.* Check the webcam is plugged in and not in use by another app, such as a video call.

*Could not start the camera.* Browsers only allow a live camera on secure (https) connections, or when OmniCard runs on the same computer. If you open OmniCard by a plain local network address, the live webcam may be blocked. Use **Take photo** or **Add images** instead, or ask whoever runs the server about a secure address.

*Failed to load the image-processing engine.* Reload the page and try again. Your browser needs to be able to download it the first time.

## An image was rejected

*Only JPEG, PNG and TIFF images are accepted.* Save or export the photo as JPEG or PNG and try again. Some phones save photos in other formats by default.

*Image exceeds 30 MB limit.* Use a smaller image, or a lower resolution on your scanner. Card photos don't need to be huge.

## Your scan list disappeared

*Restored … scans from your last session.*

Scans you haven't added yet are kept in your current browser on this device, so a refresh or crash doesn't lose them. They aren't shared with other browsers or devices, and a private or incognito window can't keep them. To keep scans safe, add them to a location, or use **Export** to download them without adding them.

Scans from a watched scanner folder work differently. They're stored on the server and listed under **Scan batches** on the Scan page. See [Scan batches](help:scan-batches).

## Scan batch problems

*You're no longer reviewing this batch (someone else took it over, or it was closed). Your last changes may not have been saved.* Only one person can review a batch at a time, and someone else clicked **Take over**, or the batch was closed. Reopen it from the Scan page and check your work.

*Nobody is reviewing this batch. Start reviewing it to make changes.* Click **Review this batch** to claim it.

**A batch never appears.** A batch shows up as **Waiting** within a minute of its first file. Check that the scanner saves into a subfolder of the game's watched folder. An administrator can check the folder's status under **Administration ▸ Scan Badges**. See [Administration](help:administration) and [Scan batches](help:scan-batches).

**My scanner software reports errors when it finishes a run.** OmniCard doesn't touch a batch's files until the batch starts. If it starts too soon, before the software has finished renaming or moving its files, ask an administrator to raise the **Quiet period**, or turn off **Process batches automatically** and click **Run** yourself.

## A card can't be moved, split or edited

*Already listed for sale. Unlist it from Sales ▸ Listings to change.*

A card that's listed for sale is locked against changes that would affect the listing, such as splitting its stack. Remove the listing on **Sales ▸ Listings** first. See [Sales](help:sales).

*This location only holds … cards.* or *"…" holds only … cards and can't take … cards.* The location is kept to one game (every deck box is), so you can't put another game's cards in it. See [Game and default sets](help:locations#game-and-default-sets).

## Imports fail

*Couldn't fetch that deck URL. Supported: Moxfield, Archidekt (public decks).* Check the link is a public Moxfield or Archidekt deck. Private decks can't be read.

**Some cards couldn't be found.** OmniCard lists them after the import. Check their spelling, or that the catalog has their set. When the exact printing isn't in the catalog, OmniCard uses another printing of the same card and tells you which.

**Importing into a location changed nothing.** Imports started from a location page are all or nothing. If any line has a problem, nothing is imported and every problem is listed so you can fix the file and try again.

See [Importing](help:importing).

## Deck box link and sync problems

*That isn't a Moxfield or Archidekt deck URL.* Paste the deck's own address. It should look like `https://moxfield.com/decks/…` or `https://archidekt.com/decks/…`.

*Moxfield decks are Magic: The Gathering decks, but "…" is a … deck box.* Moxfield and Archidekt only have Magic decks, so only Magic deck boxes can be linked. *Assign "…" a game before linking it to a deck* means the deck box has no game yet. Set one with **Game & deck type**.

*Couldn't download the linked deck.* Open the link to check it still works, and make sure the deck is public. If the deck moved, click **Edit link** and paste the new address.

*… is listed for sale — unlist it before putting it in a deck.* A sync can't use a copy that's listed for sale. Unlist it on **Sales ▸ Listings**, or choose another copy.

*Sync again to refresh the list.* Your collection changed after the sync review opened, for example someone moved a card. Close the dialog and click **Sync from URL** again.

**Apply sync is greyed out.** Every card that's still short needs a copy (use **Find a copy…**) or a tick in **Not in collection**. Also check for amounts shown in red and that **Move removed cards to** has a location.

See [Deck boxes](help:deck-boxes#link-a-deck-box-to-an-online-deck).

## Catalog jobs won't start

*A catalog refresh is already running.* Only one catalog job runs at a time. Wait for it to finish. Its progress shows in **Administration ▸ Catalog Data**.

**A job finished almost instantly.** That's usually fine. If little has changed since the last run, there's little to do. Look for the ✓ under **Recent**. A ✗ means it failed, and the message next to it says why.

*Couldn't link the existing One Piece catalog to TCGplayer… Nothing was changed; try again later.* The first One Piece update after an upgrade matches the cards you already have to TCGplayer, using a site that was unavailable. Nothing was changed. Run the update again later.

## Automatic updates didn't run

Check **Automatic updates** in **Administration ▸ Catalog Data**:

- **Automatic updates are off.** An administrator needs to turn on **Update catalogs automatically** and click **Save schedule**.
- **The next run is later than you expected.** Times are in the server's time zone, shown under **Run at**, and only on the ticked days.
- **The server was off at the scheduled time.** The missed update runs once when the server starts again. If OmniCard only seems to run while someone has it open, ask whoever runs the server to keep it always running.
- **Some updates failed.** The last run lists each failed update with its error under **Failed updates**. An administrator can fix the cause and click **Run now**.

See [Administration](help:administration).

## Kiosk problems

**The kiosk shows "Set up this kiosk".** The device isn't a kiosk any more: its setup was revoked in **Administration ▸ Kiosk**, or the browser's data was cleared. An administrator sets it up again with their username and password. The old entry under **Kiosk devices** can then be revoked and deleted.

*That isn't an administrator's username and password.* Only an administrator account can set up a kiosk or take a device out of kiosk mode. Other accounts are refused, even with the right password.

**The kiosk says "The kiosk is closed" or "There's nothing to browse yet".** In **Administration ▸ Kiosk**, turn on **Kiosk open**, add at least one location under **Browsable locations**, and click **Save**. Then tap **Refresh** on the kiosk.

**A card is in a browsable location but the kiosk doesn't show it.** The kiosk leaves out copies listed on TCGplayer or eBay, copies on an open order, copies another customer is holding, and cards marked missing or traded away.

*Someone is already using "…". Try adding an initial or a nickname.* Names must be unique while a list is open, including lists waiting at the counter. The name frees up once staff create the order or cancel the list.

*Sorry, someone else just took the last copy.* Another customer added the last available copy a moment earlier. If they remove it, it becomes available again.

*Your session ended. Please enter your name to start again.* Nobody touched the kiosk for longer than the **Idle timeout (minutes)**, so the unsent list was cleared. An administrator can raise the timeout in **Administration ▸ Kiosk**.

*No longer in stock: …. Remove those cards from the list first.* A card on the pick list was sold or removed some other way after the customer added it. On **Sales ▸ Kiosk queue**, remove that card from the list, then click **Create order** again.

See [Customer kiosk](help:kiosk).

## eBay errors

*Connect to eBay first.* OmniCard isn't linked to your eBay account. An administrator, or someone with eBay permissions, can connect it under **Administration ▸ eBay**.

*That address doesn't contain an eBay sign-in code.* or *eBay didn't accept that code.* While connecting, the address you pasted had no sign-in code, or the code had expired. Connect to eBay again, agree on eBay, and paste the full address of the page it sends you to within about 5 minutes. See [Connect your eBay account](help:ebay#connect-your-ebay-account).

*Listed locally, but the eBay push failed.* The card is listed in OmniCard but eBay rejected the listing. Read the error, fix the problem (often the seller settings), and try again. See [eBay](help:ebay).

## Still stuck

- Reload the page. Many temporary problems clear up after a refresh.
- Check you're on the right game and site.
- Ask your OmniCard administrator. If you are the administrator, check the **Recent** results in **Administration ▸ Catalog Data**, and the folder status under **Scan Badges**.
