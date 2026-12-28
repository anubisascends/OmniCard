# Graded cards (slabs)

Keep graded cards in your collection with their grading company, grade and certification number. For PSA slabs, OmniCard can check the number with PSA and fill in the rest.

## Set up PSA verification

You need a free API token from PSA. Without one you can still save slabs and type the grade yourself.

1. Open [Administration ▸ Slab Verification (PSA)](/settings/slabs).
2. Click **Get PSA API Token**. PSA's page opens in a new tab.
3. Sign in to PSA, accept the agreement, and copy the access token it shows.
4. Paste the token into **PSA API token** and click **Save & Test**.

![The Slab Verification (PSA) section with a saved token and a successful test](slab-settings.png)

The token is stored encrypted on the computer or server that runs OmniCard. After you save it, only its last four characters are shown. Click **Test connection** to check it again at any time.

| Message | What to do |
|---|---|
| **Connected** | Nothing. PSA accepted the token. |
| **PSA refused the token** | The token is wrong or has expired. Get a new one from PSA and save it. |
| **PSA's website protection blocked this server** | PSA never looked at the token, so a new one won't help. Try again later. |
| **PSA's daily limit of look-ups has been reached** | Try again tomorrow, or enter grades by hand until then. |
| **PSA answered with an error** | PSA may be down, or the token may be wrong. Try again later, then try a new token. |
| **PSA couldn't be reached** | Check the internet connection and try again later. |

When PSA turns a look-up down, the line **PSA's answer** under the message shows what it said. Include it if you ask PSA for help.

PSA limits how many look-ups a token can make each day. OmniCard keeps each answer and reuses it for the number of days in **Keep answers for (days)**, so looking at the same slab again doesn't use one up. **Test connection** uses one look-up.

## Add a slab

1. Click **Add slab** on the [Collection](/collection) or [Scan](/scan) page.
2. Scan the label with a barcode scanner, or type the certification number and press **Enter**. To use a camera, click the scan button beside the box and point it at the barcode or QR code.
3. Check the details from PSA against the card.
4. Pick the matching card under **Likely catalog cards**. OmniCard picks it for you when one clearly matches. If it isn't listed, use **Find the catalog card**.
5. Choose a **Location**, and enter a **Purchase price** and **Note** if you like.
6. Click **Add to collection**.

![The Verify slab dialog showing PSA's details and the matching catalog card](slab-verify.png)

The dialog stays open, ready for the next slab.

- **Show photos** asks PSA for its pictures of the slab.
- **Re-verify** asks PSA again instead of using the kept answer.
- With no catalog card picked, the slab is saved under the name on its label. It then has no picture or market price.
- Each certification number can be in your collection once. If it's already there, the dialog links to it.

### Slabs from other companies

Choose **BGS**, **CGC**, **SGC**, **TAG** or **Other** under **Company**. OmniCard can't check these, so type the **Grade** yourself. Pick the **Game**, then find the card or type its name.

### Warnings

- **Certification … was not found or was deactivated.** Check the number on the label. If it is right, PSA has no record of it, or no longer stands behind it.
- **PSA gives this certificate the status …** PSA knows the certificate but reports something unusual about it. Look into it before you buy or sell the slab.

## Mark a card you already have

1. Click the card to open its details.
2. Click **Mark as graded**. A stack has to be [split](help:collection#split-a-stack) first, because a slab is a single copy.
3. Enter the certification number and verify it, or type the grade.
4. Click **Save**.

Later, use **Edit or re-verify** to change the details, or **Remove grading** when the card has left its holder.

## Find slabs

The **Grade** column shows a badge such as *PSA 10*. Click the column heading to sort by grade, or use **Group by** with **Grading company** and **Grade**.

| Search | Finds |
|---|---|
| `is:graded` | Every slab |
| `-is:graded` | Raw cards only |
| `grader:psa` | Slabs graded by PSA |
| `grade:10` | Slabs with grade 10 |
| `grader:psa grade>=9` | PSA 9 and better |
| `cert:12345678` | One slab, by its number |

See [Search syntax](help:search-syntax).

## Prices and selling

> [!NOTE]
> OmniCard has no prices for graded cards. The market price on a slab is the raw card's, and collection totals count that price.

Because of that, a slab always needs its own price:

- **List for sale** starts with an empty price, and bulk listing skips slabs. List them one at a time.
- [Pricing rules](help:pricing-rules) never change a slab's price, and slabs never count as bulk.
- A trade shows a slab's grade but no estimated value, so the trade's total leaves it out.
- On eBay, a slab is listed as a graded card with its company, grade and certification number.
- An order names the slab, for example *Charizard PSA 10 #12345678*. If it's returned, it comes back as the same slab.

## Show slabs to customers

Slabs are hidden from the [customer kiosk](help:kiosk) and the public browsing page until an administrator turns on **Show graded cards (slabs)** in [Administration ▸ Kiosk](/settings/kiosk). Customers then get a **Graded cards** list beside **Raw cards**, with one row for each slab.

- The price is the slab's in-store listing price. A slab you haven't [listed for sale](help:collection#list-a-card-for-sale) in the store says **Ask for price**.
- A slab listed on TCGplayer or eBay isn't shown, like any other card.
- Customers see the grade but not the certification number. Staff see it on the pick list, so they pull the right slab.

> [!WARNING]
> A slab without a price goes on the order at zero. Set its price on the order before you finish the sale.

## Wanted cards

A card on the [Buy List](help:buy-list) or on a [customer's buy list](help:customer-holds) only takes raw copies. To take slabs of it as well, tick **Also take graded copies (slabs)** when you add or edit it.

- **Add slab** on the Scan page counts the slab off the Buy List and puts it in the set-aside location. **Add slab** on the Collection page doesn't touch the Buy List.
- A slab a customer is waiting for opens the **Hold a card for a customer?** window, wherever you add it. The request's condition and highest price don't apply to slabs, so check the slab before you click **Hold**.

## Audits

A [location audit](help:location-audit) leaves slabs alone. Check them by their certification numbers.
