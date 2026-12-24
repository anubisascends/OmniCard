# Scanning cards

Use the Scan page to identify cards from photos or scanner images, check each match, fix any that are wrong, and add the confirmed cards to a location in your collection.

## What the Scan page does

Click **Card Scanner** under **Scan & Import** in the sidebar, or go to [Scan](/scan). You add pictures of your cards (from a scanner, a phone camera, or a webcam), and OmniCard identifies each one against the selected game's card catalog. Every picture becomes a row in the review list. You look over the matches, correct any mistakes, set details like condition and foil, and then add the cards to a location.

Nothing is added to your collection until you click the add button. Until then the scans live only in your browser, so you can take your time.

![The Scan page with the session settings, the Validation rule box, and the review list below](scanning-overview.webp)

> [!NOTE]
> If you don't see **Scan** in the menu, ask an administrator for access.

## Scan your first cards

1. Open [Scan](/scan).
2. In the top panel, choose the **Game** you are scanning.
3. Optionally set the **Condition**, **Card language** and **Foil** that most of these cards share. Each new scan starts with these values (see [Session defaults](#session-defaults)).
4. Optionally type a **Validation rule** that every card should match, such as `set:dom` (see [Validate the list](#validate-the-list)).
5. Add pictures with **Take photo**, **Use webcam** or **Add images** (see [Ways to add pictures](#ways-to-add-pictures)).
6. Wait for matching to finish. Each row shows a spinner while it is being matched, then a confidence percentage.
7. Compare **Uploaded scan** with **Matched art** for the selected card. Click **Confirm match** (or press **Enter**) when it is right. OmniCard moves on to the next card. If the match is wrong, click **Search catalog** to pick the correct card. See [Review with the keyboard](#review-with-the-keyboard).
8. Click **Add to location…** and choose where the cards are going.
9. Click **Add N confirmed cards**. A progress bar shows how many cards have been saved so far. Saved cards leave the list as they go, so if something goes wrong part way, the cards still in the list are the ones that weren't added.

Only cards that are both **confirmed** and **checked** are added. Everything else stays in the list.

## Ways to add pictures

| Button | Best for | What happens |
|---|---|---|
| **Take photo** | Phones and tablets | Opens the device's rear camera. Photograph one card, or several laid out side by side. Each card in the photo becomes its own scan. On a computer it opens a normal file picker instead. |
| **Use webcam** | A computer with a webcam, or a phone | Opens a live camera view that finds cards and captures them automatically. |
| **Add images** | Scanner output or saved photos | Lets you pick one or many image files at once. JPEG, PNG and TIFF files are supported. |
| **Upload zip** | Hundreds of scans made somewhere else | Sends one zip of scans to the server, which turns each folder in it into a scan batch matched in the background. You don't wait in the browser. See [Upload a zip of scans](help:scan-batches#upload-a-zip-of-scans). Needs the **Upload zip batches** permission. |

You can mix the first three in one session. New scans appear at the top of the list.

For a graded card in its holder, click **Add slab** at the top of the page and scan its label instead. See [Graded cards](help:slabs).

Pictures from **Take photo** and **Use webcam** are straightened and cropped to look like the output of a document scanner: the card upright, at scanner resolution, with a thin white margin. That's the layout OmniCard reads set codes and collector numbers from, so camera scans match as well as scanner scans.

### Using a different scanner

OmniCard reads each card's printed code from fixed spots on the scan, measured on a Ricoh fi-8170 that leaves a 1 mm margin around the card. Other scanners frame cards differently: the Canon RS40, for example, crops right into the card's edge. OmniCard reshapes each scan to the Ricoh's framing before matching, so it needs to know which scanner the image came from:

- Pick it in **Scanner** at the top of the Scan page. OmniCard remembers your choice.
- **Default** uses the scanner set for the site of the location you're adding the cards to, or the default scanner when that site has none or no location is chosen yet. The name in brackets shows which scanner that is.
- **Detect from the image** works the scanner out for each image from its size: a Ricoh scan is a little bigger than the card, a Canon RS40 scan a little smaller. Use it when images from different scanners get mixed. An image that doesn't look like any known scanner's is used as it is.

Choose the location (and scanner) before adding images: each image is read with the scanner chosen when it was added. Administrators set the default scanner and each site's scanner in [Administration ▸ Scan Badges](/settings/scan) under **Scanner profiles**. The same section lists the settings to use in each scanner's own software, and offers a settings file to import where there is one.

Pictures from **Take photo** and **Use webcam** are never reshaped: they're already framed that way.

#### When a scan looks like another scanner's

Whatever scanner is chosen, OmniCard also checks each image's size. When an image looks like it came from a different scanner than the one it was read as, the card shows a **Looks like …** warning chip, and a banner above the list counts those scans, since they may have matched badly. Click **Use … and match again** in the banner to switch **Scanner** to that scanner and match those scans again. Scans you've confirmed or corrected by hand are left alone. On a scan batch the button is **Match again as …**. In the card's details, **Read as …** shows which scanner **Detect from the image** chose.

> [!TIP]
> Scanner profiles marked **Verified** were tested on sample scans of the same cards: the card codes read the same as on the Ricoh. If codes from your scanner keep reading wrong, check that its settings match the profile.

### Several cards in one photo

**Take photo** can scan a whole spread of cards at once:

1. Lay the cards flat on a plain surface that contrasts with their borders, with a finger-width gap between them. Cards that touch or overlap can't be told apart.
2. Tap **Take photo** and photograph them, keeping every card fully in view.
3. While **Finding cards…** shows on the button, OmniCard cuts the photo into one scan per card. They appear in the list in reading order: left to right, top row first.

The fewer cards in the photo, the more detail each one keeps. If a card comes back unmatched, photograph it on its own. A photo with no card found is added as it is.

### Scanning with a webcam

**Use webcam** works with a computer's webcam and with a phone or tablet camera, held in your hand or on a stand. You can scan a whole stack without touching the screen between cards.

1. Click **Use webcam**. The **Scan with webcam** window opens (full screen on a phone). If your browser asks for permission to use the camera, allow it.
2. If you have more than one camera, choose it from the **Camera** list. On a phone with several rear lenses, try each one: a macro lens can focus closer. OmniCard remembers the camera for this browser.
3. Hold a card in front of the camera on a plain, contrasting background, inside the dashed guide. An outline appears around the card when it is found.
4. Keep the card still. The status reads **Hold steady…** while the card moves and **Focusing…** while the camera finds its focus. When the card is still, sharp and free of glare, it is captured: the frame flashes, the outline turns green, a soft shutter click plays (phones also buzz) and the status reads **Captured ✓ — present the next card**.
5. Present the next card. You can swap it straight in where the last one was. A card left sitting in view is captured only once.
6. If you put down the card you just scanned again, it isn't captured a second time: its outline turns grey, the status reads **Not captured: same card as the last one** and a note on the picture says how to scan it anyway. To scan it again, tap the screen (click the picture on a computer), or click **Capture now** (or press the Space bar).
7. Click **Done** when you are finished.

> [!NOTE]
> Two copies of the same card look alike to the camera, so a second copy scanned right after the first is turned away too. Tap the screen to scan it. Scanning a different card in between avoids this.

Each capture is sent for matching straight away, while you carry on with the next card. Above the thumbnails of the last few captures, the window counts how many are still matching, how many matched and how many came back without a match. Each thumbnail shows its result, and hovering over a matched one shows the card's name.

#### Scanner settings

The switches above the camera view are remembered for this browser:

| Switch | What it does |
|---|---|
| **Auto-capture** | Captures by itself once a card holds still, in focus and free of glare, unless it's the card captured last. Turn it off to capture only when you click **Capture now** or press the Space bar. The status then reads **Ready: press Capture now** when the card is ready. |
| **Find card edges** | Finds each card's edges, then straightens and crops the picture to them, even when the card is held at an angle. Turn it off when a card won't be outlined (a dark card on a dark table): put the card inside the dashed guide instead, and the guide is what gets cropped. When the window opens with this off, keep the guide empty until **Put a card in the guide** shows. |
| **Multiple cards** | Captures every card in view, each as its own scan. Lay the cards out with a finger-width gap between them. Swap in the next cards; only the ones that changed are captured again. Needs **Find card edges**. |
| **Full-resolution photos** | Takes each capture as a full-resolution photo from the camera instead of a frame of the live video, for sharper set codes and collector numbers. Only shown in browsers that support it (Chrome and Edge). Turn it off if captures are slow on your device. |
| **Sound and vibration** | The shutter click, and the buzz on phones. |

#### Camera controls

Below the camera view, OmniCard shows the controls your camera supports. Cameras that don't support one (and iPhones and iPads, whose browser shares none of them) simply don't show it.

- **Torch**: turns the phone's light on for a dark room. Glossy and foil cards reflect it, so turn it off if glare warnings appear.
- **Zoom**: frames the card from a stand without moving the phone closer than it can focus. OmniCard remembers the zoom for each camera.
- **Autofocus**: on by default. Turn it off to set the focus by hand with the slider next to it, which helps when the camera keeps refocusing on the table.

#### Getting good captures

- If **Glare detected** appears, a bright reflection is covering part of the card, which can hide its set code or confuse matching. Tilt the card slightly, move the light, or turn off the torch. If the glare stays for a few seconds, the card is captured anyway.
- If **The cards look small to the camera** appears, move the camera closer (or use fewer cards). Small cards in the picture carry less detail for reading the set code and collector number.

![The Scan with webcam window with a card outlined and captured, the camera controls below the view and the matching progress above the thumbnails](scanning-webcam.png)

> [!TIP]
> Browsers only allow the camera when OmniCard is opened over a secure (https) address or on the same computer that runs it. Over plain http, the window explains this instead of starting the camera. Use **Take photo** on a phone or **Add images** instead, or ask your administrator.

## Session defaults

The top panel controls apply to every scan you add **after** you set them:

- **Game** — which game's catalog to match against. Changing the game clears the set and language choices.
- **Sets (art fallback)** — pick one or more sets if you know what you are scanning. Type a set code (for example `MH3`) or part of a set name to find a set; a matching code is listed first, so typing the code and pressing Enter picks it. Chosen sets are shown by their codes. Matching is limited to those sets, and so is the catalog search when you correct a card. Leave it on **All sets** to search everything.
- **Condition** — NM, LP, MP, HP or DMG.
- **Card language** — **Auto (detect)** reads the language printed on Magic: The Gathering and Yu-Gi-Oh! cards. When no language can be read, the card is matched as English, even if the art matched another language's printing. A printing that only exists in another language keeps that language. For other games, or to scan a stack of non-English cards, pick the language of the cards you are scanning.
- **Scanner** — the scanner your image files come from (see [Using a different scanner](#using-a-different-scanner)). OmniCard remembers your choice for next time.
- **Foil** — tick this before scanning foil cards. It marks the new scans as foil, helps matching cope with foil shine, and shows the foil market value. Magic: The Gathering cards from Magic 2015 on print their finish themselves: a star (★) between the set code and the language means foil, a dot (•) means non-foil. OmniCard reads that mark and sets **Foil** on each scan to match, whatever this switch says, so you can scan foils and non-foils together. Final Fantasy TCG Premium foils are spotted the same way from a scanner's picture (see the note under [Correct a wrong match](#correct-a-wrong-match)).

Changing these later does not change cards already in the list. To change existing cards, edit them individually or in bulk (see [Card properties](#card-properties)).

### Cards from an opened pack

When you open a pack on the [Open product](help:open-product#open-a-pack-and-scan-its-cards) page and click **Scan these cards**, the Scan page shows a note naming the pack and its cost per card. Every new scan gets that cost as its **Purchase price** until you click **Stop using this price**. Cards already in the list keep theirs.

## How matching works

OmniCard compares each picture with the catalog's card artwork and also reads the printed text on the card, such as the set code and collector number, to pin down the exact printing. A card scanned upside down is usually still recognized.

> [!NOTE]
> On Cyberpunk TCG cards, OmniCard reads the bottom-left corner: the code running up the left edge (for example *MS01 - WNC [A]*, where *WNC* is Welcome to Night City) and the number in the yellow box beside it. A β before the number marks the Beta printing, which has the same art as the Retail one. If a Beta card comes up as Retail, correct it to the Beta printing.

> [!NOTE]
> On Disney Lorcana cards, OmniCard reads the line under the artist's name in the bottom-left corner, for example *54/204 • EN • 1*: the card number, the language and the set number (*1* is The First Chapter). The set number matters because every set reuses the same card numbers. The language on the line becomes the copy's language, so a French card is added as French even if **Card language** is set to English. Locations are landscape cards; if your scanner takes them in sideways, either way round, or a card goes in upside down, OmniCard turns the picture to read the line. When one digit is hard to read, OmniCard checks the card's artwork to choose between the possible numbers. Some Locations, such as Atlantica - Concert Hall, were reprinted in a later set with the same art, so only the set number on the line tells the two apart. If you correct one of these by hand, pick the set your card prints.

> [!NOTE]
> On Pokémon cards from Scarlet & Violet on (2023 and later), OmniCard reads the line in the bottom-left corner, for example *POR EN 051/088*: the set code, the language and the card number over the set size. The set code is what tells a card from a later reprint with the same number and art. When the language on the line can be read, it becomes the copy's language. Older Pokémon cards print no set code, so OmniCard reads their number and the artwork picks the set; check those matches more carefully.

> [!NOTE]
> On Star Wars: Unlimited cards, OmniCard reads the line in the bottom-right corner, for example *TWI • EN 080/257*: the set code, the language and the card number. The language on the line becomes the copy's language. Leaders and bases are landscape cards; if your scanner takes them in sideways or a card goes in upside down, OmniCard turns the picture to read the line. A leader scanned on its unit side has no such line, so it's found by its artwork. Foils, Hyperspace, Showcase and Prestige cards that TCGplayer sells as their own products print their own number with no total (for example *SEC • EN 721*). OmniCard reads that number to tell them from the regular card, and a card that's only made in foil sets **Foil** on its scan by itself. Tokens aren't in the TCGplayer catalog for every set and may come up as **No match**.

> [!NOTE]
> Union Arena cards are matched by their artwork only. A parallel (R★, SR★★ and so on) shares its card number with the regular printing and often looks much like it, so check parallels and correct them with **Search catalog**.

> [!NOTE]
> On Flesh and Blood cards, OmniCard reads the number on the bottom line, for example *CRU038* on older cards or *EN | PEN210* from 2025 on. Each pitch has its own number, so the number tells the red, yellow and blue versions of a card apart, and it tells a card from a reprint in another set even when the art is the same. On 2025 and later cards the language on the line becomes the copy's language. When the line can't be read, the artwork finds the card and the color strip at the top picks its pitch. A Marvel or Extended Art printing shares its number with the regular card and is told apart by its artwork, so check those matches.

> [!NOTE]
> On Gundam Card Game cards, OmniCard reads the card number on the dark tab in the top-right corner, for example *GD03-083*. The number finds the card, and the artwork picks the printing: a parallel (C+, R+, LR+ and so on) or a promo version shares its number with the regular card, so check those matches and correct them with **Search catalog** if needed. When the number can't be read, or the card it names looks nothing like the scan, the artwork alone finds the card.

> [!TIP]
> Some scanner software adds a plain white strip down one side of cards with light borders, such as Gundam Card Game and Sorcery: Contested Realm cards. OmniCard notices the strip and crops it off before matching, so you don't need to change your scanner settings for it.

> [!NOTE]
> On Digimon Card Game cards, OmniCard reads the card number at the right end of the name bar, for example *BT1-065*. The number finds the card, and the artwork picks the printing: an alternate art, a box topper or an event version shares its number with the regular card, so check those matches and correct them with **Search catalog** if needed. When the number can't be read, or the card it names looks nothing like the scan, the artwork alone finds the card.

> [!NOTE]
> On Dragon Ball Super CCG cards, OmniCard reads the card number on the colored tab at the bottom right, for example *BT14-041*. A Leader can be scanned on either side, and a card that is printed sideways, such as a Z-Extra, can be fed like any other card. The number finds the card, and the artwork picks the printing. A pre-release card, a second-edition card or a plain reprint shows the same picture as the regular card, so OmniCard picks the regular one: if you're scanning those, limit the scan to their set (for example *BT14_PR*), or correct the match with **Search catalog**.

> [!NOTE]
> Sorcery: Contested Realm cards print no set code or card number, so OmniCard reads the card's name (on a Site, the name along its long edge) to find the card, and the artwork picks the printing. Only when the artwork plainly shows a different card does it win over the name. Some printings share the same art, such as Alpha and Beta, or a card also sold in a preconstructed deck, so a scan can't tell them apart: the match comes up amber, and the card's other printings are listed under **Other printings that match** in the review panel. Check the card (Alpha and Beta differ by a small α or β next to the artist's name) and click the right printing. A foil copy is matched to the same card; tick **Foil** for it as usual.

The colored chip on each row tells you how sure the match is:

| Chip | Meaning |
|---|---|
| Green percentage (50% or more) | A strong match. Usually correct, but still worth a glance. |
| Amber percentage (15% to 49%) | A possible match. Check it carefully. |
| Red percentage (under 15%) | A weak match. Likely wrong. |
| **No match** | Nothing close enough was found. Use **Search catalog**. |
| **Corrected** | You picked the card yourself from the catalog. |
| **Error** | The picture couldn't be processed. Try a clearer image. |

Matched cards are checked automatically; unmatched ones are not. When you confirm or correct a card, OmniCard remembers that identity, so the same card tends to match better next time.

## Review the list

On a wide screen the review list is on the left and the selected card's details are on the right. On a phone, tap a card in the list to open its details full screen (see [Reviewing on a phone](#reviewing-on-a-phone)).

Each row shows the card's number (see [Go to a card](#go-to-a-card)), the scan thumbnail next to the matched artwork, the card name, set and collector number, a one-line summary of its properties (condition, language, foil, quantity and a note icon), its badges and its tags. Tags added by a [tag rule](help:tag-rules) have a sparkle icon. A green check mark before the name means you have confirmed it.

A card on the game's [Buy List](help:buy-list) also gets a gold frame and a chip such as **Buy List Grail: want 2**, and a banner above the list counts these cards. Select **Show only these** to filter the list down to them.

Click a row to see it in the detail panel:

- **Uploaded scan** and **Matched art** right next to each other, so you can spot differences.
- To make the pictures bigger or smaller, drag the bar below them up or down. You can also click the bar and press **↑** or **↓**. Double-click it to go back to the default size. OmniCard remembers the size for your account, on every device. (Phones always use the standard size.)
- **View scan** opens a large version of your picture so you can read small print.
- **View on TCGplayer** opens the matched card on TCGplayer.com in a new tab. You can also right-click a matched card in the list. See [Look a card up on TCGplayer](help:collection#look-a-card-up-on-tcgplayer).
- The card's name, set, collector number and rarity.
- **Confirm match** marks the match as correct (the button then reads **Looks correct**). Confirming also checks the card, then selects the next card that still needs review.
- **Search catalog** opens the correction search.
- **Exclude from commit** unchecks the card and moves on to the next card. **Include in commit** checks it again.
- **Remove** deletes the scan from the list.

![The detail panel comparing the uploaded scan with the matched art, with Confirm match and Search catalog buttons](scanning-detail-panel.webp)

### Review with the keyboard

You can review a whole list without the mouse. The bar above the list shows **Reviewed N of M**. A card counts as reviewed once you confirm, correct or exclude it.

| Key | What it does |
| --- | --- |
| **Enter** | Confirm the match and go to the next card that still needs review. On a card with no match, it opens **Search catalog** instead. |
| **Enter** (held) | Keep confirming: the current card, then one more card each time the chosen time passes. See [Holding Enter](#holding-enter). |
| **↓** or **J** | Next card |
| **↑** or **K** | Previous card |
| **S** or **/** | Open **Search catalog** |
| **Esc** | Close the search |
| **X** | Exclude the card from the commit and go to the next card. Press it again to include the card. |
| **Ctrl+Z** | Undo the last confirm, correction or exclude, and go back to that card |
| **?** | Show the list of shortcuts |

"Next" follows the list's current filter and sort, skips cards you have already reviewed and cards still being matched, and starts again from the top when it reaches the end. Sorting by **Confidence**, for example, lets you confirm the strongest matches first.

#### Holding Enter

Hold **Enter** to go through a run of good matches without pressing it once per card. Set how long each card stays on screen under **Holding Enter** at the bottom of **Keyboard shortcuts** (press **?**): from **0.15 s per card** up to **3 s per card**, or **Off**. OmniCard remembers your choice for your account.

Holding Enter stops at a card it can't confirm: a card with no match, one still being matched, or the end of the list. Let go and press **Enter** again to carry on. Holding Enter never opens **Search catalog**.

In the search, type a name or collector number, press **↓** to move into the results, then **Enter** to pick one. The pick confirms the card and moves on.

When every card in the list has been reviewed, the bar changes to **Review complete**. Choose a location and add the cards as usual. Adding is never done from the keyboard alone.

> [!NOTE]
> Shortcuts don't work while you're typing in a field such as **Note** or **Tags**. Click an empty part of the page to use them again.

### Reviewing on a phone

On a phone, tap a card in the list to open its details full screen. The top of the screen shows *Card N of M*, with arrows to go to the previous or next card and **X** to go back to the list.

- **Confirm match** confirms the card and moves straight on to the next card that still needs review, just like **Enter** on a keyboard.
- Picking a result in **Search catalog** corrects the card and moves on too.
- When no cards are left to review, the details close and you're back at the list, ready to add the cards to a location.

The **Filter & sort** button above the list opens the filter bar described in [Filter and sort the list](#filter-and-sort-the-list). Tap **Done** to fold it away again.

![Reviewing a scanned card full screen on a phone](scanning-phone-review.png)

### Checking cards

The checkbox on each row decides whether the card is included when you add or export. Any scan can be checked, but only checked cards with a match (or a correction) are added or exported.

- **Shift**-click a second checkbox to check or uncheck every row between it and the last one you clicked.
- The header above the list has a check-all box plus **All**, **None** and **Invert**, and shows how many are checked.
- **Delete** in the list header removes every checked scan from the list, including scans that didn't match or are still matching. OmniCard asks you to confirm first, because this can't be undone.
- **Confirm N checked** in the action bar confirms every checked, matched card at once. Use it after you have eyeballed a batch of strong matches.

### Go to a card

Every card in the list has a number, shown at the start of its row, and the selected card's number shows above the list as, for example, **#143 of 300**. The first row is #1. A card keeps its number when you filter or sort the list; numbers only change when cards are added to or removed from the list.

To jump to a card, type its number in **Go to #** above the list and press Enter or select **Go**. If a filter is hiding that card, the filter is cleared so you can see it.

## Correct a wrong match

1. Select the card and click **Search catalog**.
2. Type at least two letters of the card's name, or enter its **Collector #**, or both.
3. Each result shows the card name, set, collector number and rarity. If the game's catalog has more than one language, the result also shows the language (for example *English* or *Japanese*). Hover over a result's small picture to see it larger. On a phone, press and hold the result instead. Results are sorted by card name, then by set code from Z to A, then by collector number from lowest to highest (2 comes before 10), with the English printing ahead of the same card in other languages. Printings you've picked earlier in this browser tab are listed first, under **Recently selected**, with the most recent pick at the top. The rest follow under **Other results**. Click **Clear** to forget the recent picks for this game. They're also forgotten when you close the tab.
4. Click the correct result. Not sure which printing it is? Right-click a result and choose **View on TCGplayer** to compare it on TCGplayer.com first.

The card is now marked **Corrected**, and it is confirmed and checked. The next card that needs review is selected. Click **Cancel** to close the search without changing anything.

Picking a result also updates the copy's details to match that printing:

- **Language** changes to the result's language. For example, a scan matched to a Japanese card and corrected to the English one becomes English. If the session's **Card language** is set to another language and you pick an English result, the session's language is kept. In games whose catalog doesn't list languages, the language isn't changed.
- **Foil** turns on when the printing is made only in foil, and off when it is made only in non-foil. For a Magic card made only in etched foil, the **Foil type** is set to *Etched*. Otherwise the foil setting stays as it was.

Press **Ctrl+Z** to undo a correction, including these changes.

The search looks only in the sets chosen in **Sets (art fallback)**; the line under the search box says which. If the right card isn't listed, clear that set selection at the top of the page and search again.

> [!TIP]
> Corrected cards don't show a confidence percentage or the new-card star, because those come from the automatic match. Their value badge shows the corrected card's market value. Turning **Foil** on or off updates the value too, to the foil or non-foil price.

> [!NOTE]
> On Final Fantasy TCG cards scanned with a scanner, OmniCard compares the scan with the matched card's catalog picture to tell a Premium foil from a regular card: a foil scans darker and sparkles. When it's sure, it sets **Foil** (with the foil type *Premium*) or clears it, whatever the **Foil** switch says, and a note beside the switch says so. When it isn't sure, the switch's setting stays. Photos from a phone or webcam aren't checked, because room lighting changes how they look. A foil with very dark art can be missed, so glance at those.

## Card properties

The **Card properties** section of the detail panel sets the details for that copy:

- **Condition** — NM, LP, MP, HP or DMG.
- **Language** — the language of this copy. A small language code (for example *JA*) appears on the row for non-English cards; it is filled in solid when the language was read from the card itself.
- **Quantity** — how many identical copies this scan represents.
- **Purchase price** — what you paid, if you want to track it.
- **Foil** — turn on for a foil copy, then optionally choose or type a **Foil type**. When the foil star or dot was read from a Magic card, or a Final Fantasy TCG Premium foil was spotted, a note beside the switch says so. When the matched printing is only made in foil (a Star Wars: Unlimited *(Foil)* card, for example), **Foil** is turned on for you and the note says so.
- **Tags** — pick existing tags or type new ones. Tags with a sparkle icon were added by a [tag rule](help:tag-rules). Remove one to keep it off this card. To stop rule tags altogether, turn off **Apply tag rules** in the action bar.
- **Note** — free text, for example *signed, played, misprint…*

### Edit several cards at once

1. Check the cards you want to change.
2. Click **Edit** in the list header. The **Edit N selected cards** window opens.
3. Tick each property you want to apply, then set its value. Unticked properties are left alone.
4. For **Tags**, choose a **Mode**: **Add** keeps each card's existing tags and adds yours; **Replace** swaps them for yours.
5. Click **Apply to N**.

![The Edit selected cards window with Condition and Tags ticked](scanning-bulk-edit.png)

## Filter and sort the list

When the list is long, use the filter bar above it:

- **Filter by name** — shows rows whose card name contains the text.
- **Show** — **All**, **Checked only** or **Unchecked only**.
- **Min confidence %** — hides weaker matches.
- **Min value** — hides cards below a market value.
- **Sort by** — **None** (newest first), **Name**, **Confidence** or **Market value**. The arrow next to it switches between ascending and descending. Cards without a value sort to the bottom.

While a filter or sort is on, you'll see *Showing X of Y* and a **Clear** button.

> [!NOTE]
> Everything in the action bar works only on the cards you can currently see. **Confirm**, **Add**, **Export**, check-all, bulk **Edit** and **Delete** all ignore rows hidden by a filter. The one exception is **Save as batch**, which always saves the whole list.

## Validate the list

A validation rule checks that every card in the list belongs there. Say a box should hold only creatures from Dominaria: use the rule `set:dom t:creature`, and any card that doesn't match is flagged. A stray card, or a scan that was matched to the wrong printing, is then easy to spot before you add anything.

### Check the list against a rule

1. Type the rule in the **Validation rule** box, below the session settings. It uses the same [search syntax](help:search-syntax) as the Collection search. You can type it before you start scanning, or right after you open a batch.
2. Scan and review the cards as usual.
3. Click **Validate**, or press **Enter** in the box. (**Validate** is available once there is a rule and at least one scan in the list.)

To build the rule by clicking, use the **Query builder** button at the right of the box. See the [query builder](help:search-syntax#query-builder).

Every scan in the list is checked, including scans hidden by a filter. A card that doesn't match the rule gets a red frame and a **Failed validation** chip. When you select it, its detail panel says which rule it failed.

![The validated list: Giant Growth and Shivan Fire have a red frame and a Failed validation chip, and the detail panel explains that Shivan Fire doesn't match set:dom t:creature](scanning-validation.webp)

- A scan with no matched card always fails, because there is nothing to check.
- Scans that are still being matched aren't checked. A note next to the results tells you how many were skipped.
- A rule with a mistake in it, such as a misspelled field name, isn't run. An error message explains the problem, and nothing is flagged.

### See only the cards that failed

After the check, a **N failed** button appears next to **Validate**. Click it to show only the cards that failed, so you can correct or remove them. Click it again to show every card. **Clear** in the filter bar also shows every card again.

If every card passes, you'll see **All N cards passed** instead.

### Run it again

Each time you click **Validate**, the previous results are cleared first, then every card is checked again. Flags never carry over from an earlier run, so a card can't look as if it passed when it wasn't checked.

The results don't update by themselves. After you correct a card or remove a stray one, click **Validate** again to see the new results. If you change the rule after a run, a note under the box reminds you to validate again.

### What a rule can check

A rule can test anything about the card and about this copy of it: name, set, collector number, rarity, type, color, condition, language, foil and tags. It can't use location, prices or dates. Some examples:

| Rule | Every card must be… |
| --- | --- |
| `set:dom` | from Dominaria |
| `set:dom t:creature` | a creature from Dominaria |
| `set:dom or set:dmu` | from Dominaria or Dominaria United |
| `r>=rare` | rare or mythic |
| `is:foil` | marked as foil |
| `lang:ja` | set to Japanese |
| `cond:nm` | in Near Mint condition |
| `-tag:trade` | without the *trade* tag |

### Saved validation rules

Saved rules let you reuse a rule without typing it again. Click the **Saved validation rules** button (the bookmark icon next to the box):

- Click a saved rule to load it into the box. Then click **Validate**.
- **Save current rule…** saves the rule in the box under a name you choose. If you type the name of an existing rule, that rule is replaced, and a message tells you so.
- The delete button next to a rule removes it, after you confirm.

![The Saved validation rules menu listing Binder foils, Dominaria creatures and Rares and up, with Save current rule… at the bottom](scanning-validation-rules.png)

Saved rules belong to one game: the menu shows only the rules for the game you're scanning. They are shared by everyone who scans that game. Anyone who can scan can use them; saving and deleting rules needs the **Commit scans** permission.

> [!TIP]
> Validation doesn't stop you from adding cards. It only flags them, so you decide what to do with each one: correct the match, exclude it, or remove it.

## Value badges

Matched cards can show two kinds of badge:

- A **gold star** means the card is new: you don't own a copy yet.
- One to five **currency signs** (for example $$$) show the card's market value tier. More signs means a more valuable card. Hover over them to see the exact value and the tier's price range.

An administrator sets the currency and the price range for each tier in **Administration ▸ Scan Badges**. See [Administration](help:administration).

## Add cards to a location

1. Click **Add to location…** in the action bar. The **Add scanned cards to location** window opens.
2. Search or scroll the list. Locations are grouped by type and show their card count. Only locations you are allowed to change are listed.
3. Click a location to choose it. Its name now appears on the button.
4. Click **Add N confirmed cards**.

The button stays disabled until a location is chosen, at least one card is confirmed and checked, and every scan has finished matching. When the cards are added you'll see *Added N card(s) to your collection*, and those rows leave the list. Unchecked or unconfirmed scans stay so you can deal with them later.

### Boxes with lanes

If you pick a box split into lanes, the window asks *Which lane of …?* Pick a lane to put every card there, or **Automatic**. With **Automatic**, each card goes into the first lane whose rule it matches, else the first lane without a rule that takes its game. Each row then shows its lane (for example *Lane 2*), and the card's details have a **Lane** box to choose a different lane for that card. A scan batch uses the lane picked for the whole batch. See [Lanes](help:locations#lanes).

### Create a location on the spot

If the location doesn't exist yet, you don't have to leave the page:

1. In the location window, click **New location**.
2. Enter a **New location name**. You'll be warned if *This site already has a location with this name for the same game*.
3. Choose the **Type** (and the site, if your account can use more than one). For a deck box, also choose its game.
4. Click **Create & select**.

![The Add scanned cards to location window with the New location form open](scanning-location-picker.png)

See [Locations](help:locations) for more about location types and sites.

## Export scans without adding them

You can download your scans as a file without putting anything in your collection, for example to price a stack before you buy it.

1. Check the cards you want to export. Confirming isn't required.
2. Click **Export (N)** and choose a format: **OmniCard (full detail)**, **TCGplayer**, **Moxfield**, **ManaBox**, **Archidekt**, **Deckbox**, **Dragon Shield**, **Card Price Ticker** or **Text list (.txt)**. Moxfield, ManaBox, Archidekt and Deckbox are marked *MTG only* and are available only for Magic: The Gathering.
3. Or choose **Copy as text list** to copy lines such as *4 Lightning Bolt (2X2) 117* to the clipboard, ready to paste into a deck builder.
4. Or choose **Export several formats (.zip)…**, tick the formats you want, and click **Download N formats**. Your choice is remembered for next time in this browser.

Exported scans stay in the list, so you can still add them to a location later.

> [!NOTE]
> If you don't see **Export**, ask an administrator for access.

## Save scans as a batch

To finish a review later, on another device, or to hand it to someone else, save your scans to the server as a scan batch. For example, take photos with your phone, save them as a batch, then review them at a desktop.

1. Add your pictures as usual: **Take photo**, **Use webcam** or **Add images**.
2. Click **Save as batch**.
3. Optionally type a **Batch name**. Leave it blank to use your name and the current time.
4. Click **Save batch**. A progress bar shows the images being saved.

When it's done, every scan in the list is stored on the server and cleared from this page, and *Saved N scans as the batch "name"* appears. The batch shows up in the **Scan batches** panel with nobody reviewing it, so anyone can open it, including you from another device. See [Scan batches](help:scan-batches#review-a-batch).

What goes with the batch:

- Every scan in the list, even ones hidden by a filter.
- Matches, corrections, **Confirm match** marks, card properties and tags you've set.
- Scans that are still matching (or failed to match) are matched on the server instead, so you don't have to wait for them.
- The session's game, **Sets (art fallback)**, **Condition**, **Card language** and **Foil**. If you've chosen a location in **Add to location…**, it's pre-selected when the batch is reviewed.

Keep the page open until saving finishes. On a phone, OmniCard keeps the screen on while it saves, if the browser allows it. If the connection drops for a moment, or you switch away from the page, *The connection dropped; retrying…* appears and saving picks up where it left off.

If a scan still can't be saved after several tries, nothing is saved and your scans stay in the list, so you can try again.

> [!NOTE]
> An image that is an exact copy of one already in a batch for the same game is skipped, as it is for watched folders. See [Duplicate images are skipped](help:scan-batches#duplicate-images-are-skipped).

## Pick up where you left off

Your scan list is saved in this browser as you work. If you refresh the page, close the tab or your browser crashes, the next visit to Scan shows *Restored N scans from your last session* and scrolls back to the card you had selected. Scans that were still matching are matched again automatically. Filters and sorting aren't saved, so they're cleared. Click **Discard** in that message to throw the restored scans away.

The saved list belongs to this browser on this device only. It isn't kept in a private or incognito window, and another person or device won't see it.

## Game-specific notes

- **Magic: The Gathering — The List.** When a scanned card is a reprint from *The List*, OmniCard matches it to that cheaper printing and shows a **The List** chip. If it shows **The List?** instead, the reprint was detected but its printing wasn't found in the catalog, so the printing and price shown may be the more expensive original. Check it before adding.
- **Yu-Gi-Oh! editions.** When the scan shows *1st Edition* or *Limited Edition* text, that edition appears as a chip in the detail panel for reference.
- **Riftbound Battlefields.** Landscape Battlefield cards can be scanned sideways, either way round; OmniCard turns them the right way automatically and reads the line in the bottom-left corner, for example *RAD • 158/167 • EN*. Token battlefields such as Brush print *UNL • T03* instead, and are found by that line. If the line can't be read, the Battlefield is found by its artwork, but a reprint with the same art (an Origins Battlefield and its promo) can't be told apart that way, so check the set.
- **Language detection.** With **Card language** set to **Auto (detect)**, the printed language is read from Magic: The Gathering and Yu-Gi-Oh! cards.

## Tips and troubleshooting

- **Lots of wrong matches?** Choose the set or sets you are scanning in **Sets (art fallback)** before adding pictures. Make sure the right **Game** is selected.
- **Foils matching badly?** Tick **Foil** before you scan them. For newer Magic cards OmniCard reads the foil star itself.
- **Can't read the card in the thumbnail?** Use **View scan** to open the full picture.
- **The add button stays grey.** Check that a location is chosen, that matching has finished for every row, and that at least one card is both confirmed and checked and visible under the current filter.
- **A scan shows Error.** Remove it and try a sharper, well-lit picture.
- **A card you fixed still shows Failed validation.** Results don't update by themselves. Click **Validate** again.
- **Every card fails validation.** Check the rule for a typo in a value, such as a wrong set code. Select a flagged card to see the rule it was checked against.
- Scanner output can also be processed in the background without opening the browser. See [Scan batches](help:scan-batches).
- To check that a location holds exactly what you think it does, scan it in an audit. See [Auditing a location](help:location-audit).
- Added cards appear in your [collection](help:collection) right away.
