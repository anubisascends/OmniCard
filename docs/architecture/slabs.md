# Slabs (graded cards)

Read before changing grading details, certificate look-ups, or anything that joins, prices or moves lots.

**Edition scope: Both.** Collectors and stores own slabs. The endpoints use shared permissions (`collection.edit`, `scan.commit`, `settings.*`); the store-only surfaces that touch slabs (kiosk, customer holds, write-offs) keep their own gates.

## Data
A slab is an ordinary single's `InventoryLot` with a `GradingCompany` (`Psa/Bgs/Cgc/Sgc/Tag/Other`, stored by name). `ISlabbed` (`OmniCard.Shared/Slabs`) is the shared shape of the lot, `CollectionCard` and `SlabInfo`; `IsSlab()` is the test, `CopySlabFrom` copies it, `lot.Slab` gets/sets all of it (metadata JSON included) and `SlabLabel()` is "PSA 10 #123". `GradeValue` is a `double?` (SQLite stores decimals as text, which would sort "10" before "9"). Company + certificate number is unique among copies held (`SlabService`, one lock; a filtered index speeds the check up, it isn't a unique one). A slab with no catalog card gets the product id `slab:<company>:<cert>`, so it has no price or art and never joins another card.

**A slab's lot always holds one copy and never joins another lot.** Code that does either checks `IsSlab()`: `WebBinderCardService` (quantity, import duplicates), `InventoryService`, `ReturnService`, `DeckReturnService.CanMerge`, `OrderService.RestoreInventory`, `InventoryWriteOffService`, `LocationBulkService`, `CollectionController.StackKey`, `ListingsController` (never added to an "identical" eBay listing). `OrderLine.SlabSnapshot` and `WriteOffLotSnapshot.Slab` keep the details after the lot is gone, so a return or void brings the slab back.

**The market price is the raw card's.** Nothing suggests or sets it as a slab's price: `PricingRuleService` skips slabs, `SellableStockService` offers them without a price unless listed, the SPA's List for sale starts empty and bulk listing leaves them out, a trade gives them no estimated value (`TradeSessionController`, which also puts the grade in the kept card name). They are never bulk (`BulkRules.Evaluate(graded:)`). Collection totals still count the raw price (there is no source of graded prices).

**Opt-in, off by default** (a slab must never pass for the raw card someone asked for):
- *Kiosk and public browsing:* `KioskSettings.ShowSlabs`. Slabs are a list of their own (`graded=true` on the cards/filters endpoints of both), one group per slab: `GroupKey` ends in its lot id. Read lots through `KioskService.Load`, which gives a slab its in-store listing price (else none: "Ask for price"). Its condition, for show and filtering, is the grade (`ConditionOf`). Customers never get the certificate number; the staff queue line has it.
- *Buy List and customer requests:* `BuyListEntry.IncludeSlabs` / `CustomerBuyListItem.IncludeSlabs` (raw copies always count). `BuyListMatcher.Matches` and the `is:buylist` SQL both check it; `CustomerHoldMath.Takes` skips the condition for slabs, and their price is unknown, so the highest price doesn't stop them either. `SlabService.Add` claims Buy List copies only with `AddSlabRequest.ApplyBuyList` (Scan page, not Collection) and always calls `MatchNewLots`.

**Left out on purpose:** location audits (scanning raw cards says nothing about slabs), tag and lane rules (`TagRuleQueryValidator`: a card is graded after it is filed).

**Imports:** a certificate already held, or twice in the file, is skipped by the Import page (whatever **Skip duplicates** says) and is an error in the all-or-nothing location import (`SlabService.CertHeld`).

## Verification
`ISlabVerificationProvider` (one per company; `PsaSlabVerificationProvider` is the only one) answers with the normalized `SlabVerificationResult`, null for "no such certificate", or a `SlabVerificationException` whose `SlabVerificationError` says why it couldn't be asked. `SlabVerificationService` keeps answers in `SlabCertCaches` (`SlabSettings.CacheDays`, `slab-settings.json`; not found 12 h; failures never), asks once for concurrent look-ups of one number, and ignores a refresh within 10 s. Photos are a second PSA call, made only when asked for and kept with the answer.

- PSA's reply shape is read leniently (`ReadCert`, `ReadImages`): the grade's number can be in `CardGrade` or `GradeDescription`, an unknown number can be a 200 with no certificate, and the image reply isn't documented.
- The token is a credential (`WebCredentialStore`, DataProtection), key `PsaSlabVerificationProvider.TokenKey`. `SlabsController` returns only a mask. PSA's 401/403 becomes **502** with `code: "unauthorized"`: a 401 would tell the SPA the user is signed out.
- A 401/403 that is a web page or has `cf-mitigated` comes from the Cloudflare in front of PSA, not from PSA: `Blocked`, not a bad token. `SlabVerificationException.Detail` is the status and PSA's own message (token removed), logged and shown under **Test connection**. PSA's documentation says a wrong token is "usually" a 500; made-up tokens were seen to get 429 (Dec 2026).
- The header is `bearer <token>` as documented. `CleanToken` takes off quotes, `Bearer` and `Authorization:`, when saving and again when sending.
- `SlabCertParser` turns a barcode, a QR link or typed text into the number. A link that isn't a certificate link is refused.
- `SlabService` saves what PSA said (from the cache) over what the browser sent, so a verified grade can't be edited in the request.
- `SlabCatalogMatcher` guesses the game from the label's words (the one named first) and ranks catalog cards by number, name and set. `Confident` = the number and the whole name match and the runner-up is clearly behind; only then does the SPA preselect.

## SPA
`components/slabs/`: `VerifySlabDialog` (adding, or `target` = grading a copy already owned), `SlabCertDetails`, `SlabChip`, `SlabSection` (card editor), `AddSlabButton` (Collection + Scan), `IncludeSlabsCheckbox` (the wanted-card dialogs). `KindTabs`/`SlabList`/`SlabRow` in `kiosk/browseParts.tsx`. Settings card: `SlabVerificationCard` (`/settings/slabs`). Search: `grader`, `grade`, `cert`, `is:graded`/`is:slab`; grouping: `gradingCompany`, `grade`.

eBay lists a slab as *Graded* (`EbayListingService.ConditionOf`: condition `LIKE_NEW` + descriptors 27501 grader, 27502 grade, 27503 certificate). A grade eBay has no value for is refused before anything is listed.
