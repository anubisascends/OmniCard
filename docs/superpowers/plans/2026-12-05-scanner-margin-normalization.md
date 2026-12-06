# Scanner margin normalization (support scanners without a margin)

**Status:** design agreed, not built. Samples are in, and scanner profiles are chosen (2026-12-06). Still open: clean scanner-settings exports for download, and whether sites get a default profile (see the end).

## Problem

Scans from the Ricoh fi-8170 have a thin white margin around the card. In PaperStream: Cropping ▸ Automatic Size, Background White, Output Size Margin, 1 mm. A Canon RS40 can't add a margin: it crops tight to the card. Its scans make OCR miss on every game, because every OCR region is calibrated on Ricoh-framed images.

The goal is to accept scans from any scanner, with or without a margin, and get the same matching results.

## What the code does today

- **Every OCR region is a fraction of the whole image, margin included.** `OcrCollectorSpec` (`PortraitRegion`/`LandscapeRegion` are `(X, Y, W, H)` fractions), about 30 hard-coded region tuples across 8 files (`OcrMatchingService`, `CyberpunkCodeReader`, `LorcanaCodeReader`, `OptcgCollectorLineLocator`, and the Scryfall, Pokémon, Yu-Gi-Oh! and Final Fantasy services), plus the MTG title, bottom line, text box, set symbol, foil marker, The List glyph and border-band reads. A tight scan moves every one of them off its target. The low, thin collector strips are hit hardest.
- **Some readers also use fixed pixel sizes.** Examples: `CyberpunkCodeReader.GlyphHeight = 56` / `Margin = 24` and `OptcgCollectorLineLocator.RenderGlyphHeight = 48`. Scale matters as well as position.
- **The "1 mm" margin isn't actually even on all sides.** `ClientApp/src/utils/cardDetect.ts` (`scanLayoutFor`) records the measured Ricoh layout, taken as medians over 150 MTG scans at 300 dpi:
  - card body: 742 × 1044 px for a 63 × 88 mm card (the feed stretches cards about 0.5% lengthwise);
  - white bed: **15 px left, 12 px right, 12 px bottom, 0 px top** (the leading edge sits flush);
  - bed grey: about 240.

  One offset applied to every region would therefore be off on at least one side.
- **The webcam/phone path already solves the same problem on the client.** `cardCapture.ts` / `cvWorker.ts` detect the card, straighten it, and **pad it into that Ricoh layout** before upload. This plan does the same thing on the server for every scan.
- **The existing card-edge detector can't find the edge here.** `OcrMatchingService.FindCardBounds` deliberately refuses a white or black background, because it looks the same as a white or black card border. The legacy `CardService.AutoCropScan` only crops; it doesn't pad.
- **The pHash already tolerates a margin.** `WebScanMatchingService.ComputeHashCandidates` tries 0%, 2% and 4% edge trims. Normalizing won't hurt it.

## What the RS40 samples show (2026-12-06, preliminary)

The samples are 75 paired scans in `OmniCard.Tests/TestData/ScannerMargins/` (`Ricoh/` and `RS40/`, the same number = the same card). These figures are from spot checks of a few pairs, not yet measured across the set. Phase 1 should measure them properly.

- **The RS40 crops *into* the card, not to its edge.** Ricoh scans are about 769 × 1058 px; RS40 scans are about 709–725 × 996–1010 px, both tagged 300 dpi.
- **The scale is the same.** Printed features sit about 25 px up and left of their Ricoh position, at the same size. So the 300 dpi tag is right; it's the crop that differs.
- **How much of the card is missing,** against the Ricoh card body: roughly 10 px left, 15 px right, 25 px top and 19 px bottom (about 0.8–2 mm). The amount varies a few px from card to card.
- **Consequences for the design:**
  - The margin can be **negative**. The normalizer must be able to *add back* missing card edge as padding, not only trim bed.
  - "Auto" from dpi + card size reads a negative margin; that is correct, not an error.
  - A per-scanner setting needs per-side values (top ≠ bottom ≠ left ≠ right) or, better, measurement.
- **Measure by alignment, not by the edge.** The card edge isn't in the image, so the edge check in "Auto-detecting the margin" can't find it. A reliable fallback is aligning fixed printed features (frame lines, text boxes) per game; or simply profile values calibrated from these pairs.
- **Collector lines survive.** The bottom code lines (Lorcana `57/204 • EN • 1`, MTG `MB2 • EN`, FFTCG `29-012H`, Riftbound `RAD • 053/167`) are still inside the image, but close to the bottom edge. The padded-back strip must be blank, not stretched card.
- **Image quality:** RS40 output is lower contrast and shows faint horizontal banding on light areas. OCR binarization may need checking once the geometry is right.

## Recommendation: normalize the image, don't move the regions

Add one step at the very start of `WebScanMatchingService.MatchAsync`, before decode, hashing and OCR. It turns any scan into the reference (Ricoh) layout:

1. **Find the card body.** Use the profile's margin (below), or measure it (Auto).
2. **Remove whatever margin the scan has.**
3. **Rescale the card body to the reference size**, about 11.78 px/mm across and 11.86 px/mm down. 600 dpi or 200 dpi scanners then line up with the regions and with the readers' pixel constants.
4. **Pad it into the reference layout:** 15/0/12/12 px of bed at grey 240, with rounded corners like the client's `scanLayoutFor`.
5. **Pass the normalized bytes to everything downstream.** That covers hashing, OCR, the 180° retry, and the image saved for review, so reviewers see what was matched.

Why this beats shifting each region:

- **One place instead of about 30 region tuples and several pixel-tuned readers.** A new reader never has to remember a margin.
- **Ricoh scans already in the reference layout pass through unchanged.** `ImagingBaselineTests` / `OcrBaselineTests` stay valid without re-tuning.
- **Webcam and scanner share one layout definition.** Move the numbers to a single C# source, e.g. `OmniCard.Imaging/ScanLayout.cs`, and keep `cardDetect.ts` in step, or serve the layout to it.
- **Batches get it for free.** Watched-folder batches and Save-as-batch uploads go through the same `IScanMatcher`.

Rules for the step:

- **Card size per game:** Yu-Gi-Oh! is 59 × 86 mm; every other game is 63 × 88 mm. That already exists in `scanLayoutFor`.
- **Landscape cards** (Riftbound battlefields) keep working. The step must normalize in the image's own orientation and let the existing rotation logic decide.
- **No guessing.** If the step can't make sense of the image (wrong aspect for the game, card far smaller than the frame, etc.), it passes the image through untouched and logs it. It must never make a currently working scan worse.

## Where the margin comes from: scanner profiles

A margin belongs to the scanner, not the person, so the setting is a **scanner profile**:

| Field | Meaning |
|---|---|
| Name | e.g. "Ricoh fi-8170 (1 mm)", "Canon RS40 (tight)" |
| Margin | `Auto`, or mm, either one value or per side (L/T/R/B) |
| Background | white / black / other (helps Auto find the edge) |
| Deskew | off / on (only if the scanner doesn't straighten cards itself) |

Which profile applies, first match wins:

1. **The one chosen on the Scan page.** A small picker beside the game/foil controls, so someone moving between scanners switches without opening settings.
2. **The user's own default**, saved with the existing per-user preferences (`UserPreference`, key e.g. `scan.scanner`, through `useUserPreference`), so it follows them between browsers.
3. **The site's default.** Optional; scanners belong to a physical place. Needs a `ScannerProfileId` on `Site`.
4. **The admin's global default.**

**Watched folders** (`scan-folder-settings.json`) get a profile per folder: a folder batch has no user, and each folder is usually fed by one scanner. **Save as batch** uploads carry the uploader's active profile.

Admin CRUD lives under Settings, stored as a settings file (`scanner-profiles.json`) like the other scan settings, or an entity if site defaults need a foreign key. The webcam path keeps doing its own padding and is tagged "already normalized", so the server step is a no-op for it.

### Built-in, verified profiles (decided 2026-12-06)

The app ships read-only profiles for the scanners it has been tested with, marked **Verified** in the picker, so a user with one of these knows it works:

- **Ricoh / Fujitsu fi-8170 (PaperStream, 1 mm margin):** the reference layout; the normalizer leaves these scans unchanged.
- **Canon RS40 (CaptureOnTouch):** the per-side offsets measured from the paired samples (`TestData/ScannerMargins`).

Admins can't edit or delete them, but can copy one to start a custom profile. A test runs both samples through the normalizer and OCR, and gates the Verified label: a built-in profile only ships if its samples pass. A new scanner becomes Verified the same way: paired sample scans, a test, a built-in entry.

Each built-in profile carries **the scanner settings that produce that layout**, shown in the profile and in the Help topic, with an optional download of the scanner software's settings file (see below).

#### Scanner settings

Read from the user's own setup (2026-12-06):

| | Ricoh fi-8170 | Canon RS40 |
|---|---|---|
| Software | PaperStream Capture + PaperStream IP (TWAIN) 3.40, driver profile "004 : TCG Default" | CaptureOnTouch v4, job "TCG Cards" (based on Photo scan), driver "Canon RS40 TWAIN" |
| Colour | Color (24-bit) | 24-bit Color |
| Resolution | 300 dpi | 300 dpi |
| Source / sides | Feeder (Front Side) | Simplex |
| Paper size | Letter | Auto-detection |
| Cropping | Automatic Size, Background White, Output Size: Margin, 1 mm | Automatic (page size auto-detection); no margin option |
| Deskew | (hardware, via Automatic Size) | On |
| Rotation | 0° | — |
| Output | Folder (watched folder) | PNG to a folder |

#### Downloadable settings files: not the backups as they are

The two files supplied (`PaperStream_TCGCards_Settings.dpav`, `CaptureOnTouch_v4_TCGCards_Backup.cot`) are **full program backups**, not single-profile exports. They are not committed, for three reasons:

- **The PaperStream `.dpav` is 71 MB because it carries 104 scanned TIFFs** from PaperStream Capture's storage cache (several CAB layers deep), plus a 660 KB batch XML.
- **Both contain private details:**
  - the `.dpav`: the Windows user name, and the `\\GIZMO\OmniCardScans\MTG` output share;
  - the `.cot`: `Save_Path` under the user's OneDrive.

  Credential fields (FTP, SharePoint, mail) are empty.
- **Restoring a full backup replaces all of the user's existing settings and jobs** in that program. That is the wrong behaviour for a "use these settings" download.

What to ship instead, in order of preference:

1. **Single-profile exports** where the software has them. Candidates are the PaperStream IP driver's profile export (`.pav`, just "TCG Default") and a PaperStream Capture or CaptureOnTouch job export, if those versions offer one. Each must have a blank or generic output folder and be test-imported on a clean machine.
2. **The settings table above** in the Help topic, with screenshots. It always works, and survives software version changes.
3. Sanitized backups only as a last resort, re-exported from a clean install (no cached batches, generic output folder) and labelled as replacing all settings.

Downloads are served as static files from `wwwroot/downloads/scanner-settings/`, linked from the built-in profile and the Help topic. The default `UseStaticFiles` in `Program.cs` won't serve unknown extensions, so map `.pav`/`.cot` to `application/octet-stream` (a `FileExtensionContentTypeProvider` on that path only) and send them as attachments. They are public by design: no sign-in needed. Update `THIRD-PARTY-NOTICES.txt` if a vendor file format needs a note. `.gitattributes` marks `*.pav`/`*.cot` binary.

**Shipped so far:**

- `OmniCard_fi-8170_TCG_Default.pav` (2026-12-06): the PaperStream IP driver's single-profile export of "TCG Default" (driver 3.40.2, fi-8170).
  - It was cleaned with two same-length text swaps (24 bytes): driver setting 41112, a folder path, changed from the owner's OneDrive Documents folder to `C:\Users\Public\Documents\Scanner`, and "Richo" → "Ricoh" in the description.
  - Test-imported successfully by the owner.
  - Import it via PaperStream IP's profile import.
- `OmniCard_RS40_TCG_Cards.cot` (2026-12-06): option 3, since CaptureOnTouch has no job export. The owner's backup with the "TCG Cards" job's save folder changed from their OneDrive folder to CaptureOnTouch's Pictures-folder setting (`Save_Location` 1, empty `Save_Path`) and its usage counter reset; nothing else in it is personal (no serials, credentials or cached scans). Zip entry names keep CaptureOnTouch's backslashes.
  - Test-restored successfully by the owner.
  - It replaces every CaptureOnTouch job and setting: the Settings card shows a warning beside the download, and the Help says so.

## Auto-detecting the margin (safety net)

The scan usually holds enough to measure the margin without a setting:

- **dpi plus known card size.** Both scanners write their resolution into the file (TIFF/JPEG/PNG). A 300 dpi image 768 px wide is 65 mm, against a 63 mm card, so 1 mm per side. A 744 px wide image is tight.
- **Edge check.** A margin shows as rows/columns of uniform bed colour along the edges, with bed colour also visible in the rounded corners. A tight crop shows card content on the edge rows. This works on white beds too, because it compares the edges with each other instead of looking for the card's edge colour.
- **Disagreement warning.** When the active profile says one thing and the measurement clearly says another, flag the scan on the Scan page (e.g. "These scans look tight, but your scanner profile says 1 mm") instead of letting OCR quietly fail.

The plan is to start with explicit profiles and Auto available. If Auto proves reliable on the sample sets, make it the default profile.

## Calibration screen (profile editor)

- Upload 3–5 sample scans.
- It reports the measured margin per side, dpi, skew and background, and suggests the profile values.
- It shows the **normalized image with the OCR regions drawn over it** for a chosen game, so you can see the collector box land on the collector line before running a whole box.

The region overlay is also a useful debugging tool on its own: an admin "show OCR regions" toggle on a scan's review.

## Other notes

- **Skew:** the Ricoh straightens cards in hardware. A tight crop leaves no room for error, so if RS40 scans are slightly rotated, the step should straighten them (edge-line fit on the card's long sides, as `cardDetect.ts` does on the client).
- **RS40 settings:** 300 dpi, colour, lossless or high-quality JPEG if offered, auto-size crop on, "remove blank page" off.
- **Stretch:** the Ricoh feed stretches about 0.5% lengthwise. Rescaling each axis to the card's real size removes any difference between scanners.

## Tests

- Add RS40 samples to `OmniCard.Tests/TestData/ScannerMargins/`, ideally **the same physical cards** that already have Ricoh scans.
- Unit tests for the step:
  - a Ricoh scan passes through pixel-identical;
  - a tight scan comes out within a few px of the reference layout;
  - a 600 dpi scan is rescaled;
  - an unrecognisable image passes through untouched.
- Matching tests: RS40 and Ricoh scans of the same card give the same OCR read and the same match, per game.
- The baseline tests stay green.

## Phase 1 results (2026-12-06)

Built: `ScanLayout`, `ImageResolution`, `ScanNormalizer` (`OmniCard.Imaging/Scanning`); `ScannerCalibration`
and the built-in `ScannerCalibrationProfiles` (`OmniCard.Shared/Scanning`); the admin default
(`scanner-calibration.json`, `ScannerCalibrationSettingsService`); `ScanNormalizationService` in
`CardScanController.Match` (optional `scanner` form field) and `ScanBatchProcessor`; `GET|PUT
/api/scan/scanner-profiles`; the Settings ▸ Scan ▸ Scanner profiles card; webcam/photo captures send
`scanner=reference`. The C# types are `ScannerCalibration*` because the legacy TWAIN `ScannerProfile` /
`scanner-profiles.json` still exist; users see "Scanner profiles".

- **Reference layout** (median of 62 dark-bordered Ricoh cards): card body 742 × 1048 px for 63 × 88 mm,
  pads left 15 / top 0 / right 12 / bottom 13, canvas 769 × 1061, bed grey 217. Yu-Gi-Oh! uses 59 × 86 mm.
- **Placement is centre-anchored**: the RS40 image centre goes to the card centre plus a fitted offset
  (−0.18 mm, +0.30 mm) after a per-axis stretch (0.9985, 1.0044). Spread after placement: 1.4 px across,
  3.0 px down (the Ricoh's own heights vary 4.9 px). The cut-off edge is filled from the nearest card pixel.
- **Tone was the bigger problem.** The RS40 renders blacks grey (~30) and washes out yellows, which broke
  Cyberpunk's yellow-box number and MTG's collector line more than the geometry did. A 17-point per-channel
  curve fitted by median mapping of aligned pairs fixes it.
- **Coverage gate:** a profile only reshapes an image whose size is the card cropped the way that scanner
  crops (RS40: 92–100% of the card). Ricoh and webcam images (≥102%) pass through untouched even under the
  RS40 profile, so a wrong default can't damage them.
- **OCR agreement with the Ricoh** (`ScannerProfileVerificationTests`, 67 identified cards in `cards.json`):
  normalized RS40 65/67, raw RS40 12/67. Held out (fit on even-numbered cards, scored on odd): 34/34 on the
  strict-reading games. The two misses are single MTG collector reads (KHM #33 vs #133, MH2 #253 vs #255),
  which the matcher's multi-pass vote and pHash tie-break recover.
- Not done: skew correction (RS40 deskew is on, and the samples didn't need it); 600 dpi samples.

## Phases

1. **Normalization step + built-in profiles** (done 2026-12-06, see above): built-in Verified fi-8170 + RS40 profiles, one admin default, settings downloads, Settings card.
2. **Scanner profiles everywhere** (done 2026-12-06): custom profiles (copy, edit, delete; admin), the Scan page **Scanner** picker remembered per user (`scan.scanner` preference), a scanner per watched folder (snapshotted on `ScanBatch.ScannerProfileId`; Save-as-batch images keep theirs on `ScanBatchItem.ScannerProfileId`, migration `AddScanBatchScannerProfile`), and **a default per site** keyed by the destination location's site. Order: the scan's own choice (picker / folder / item) → site of the destination location → overall default → fi-8170. The user preference *is* the picker, so it sits above the site: a user who scans at two sites leaves it on Automatic.
3. **Auto-detect + disagreement warning** (done 2026-12-06): `ScannerDetection` judges a scan by its coverage of the card from the file header (size + recorded dpi, else 300); the reference got a real window (0.985–1.08) next to the RS40's (0.92–1.00). On the samples every Ricoh scan fits only the fi-8170 and every RS40 scan only the RS40, with and without the recorded dpi. The edge check was dropped: a tight crop of a white-bordered card has uniform pale edges like a white bed margin, so it can't tell the two apart. `auto` (**Detect from the image**) is a pseudo-profile usable anywhere a profile is; not made the default yet (the owner decides once it has run on real batches). Any other profile flags a scan that fits another scanner but not its own (`ScanMatchDto.Scanner`): warning chip on the card, banner with **Use … and match again** (local: switches the picker and re-matches; batch: rematch with `scanner`, stored on the items).
4. **Calibration screen + OCR region overlay.**
5. **Help topic** (Scanning ▸ Scanner setup) and the README section on scanner settings; i18n strings.

## Needed before building

- [x] **Sample scans:** 75 paired Ricoh + RS40 scans committed 2026-12-06 (Lorcana, MTG, Riftbound, FFTCG and more; no Yu-Gi-Oh! seen in the spot checks, so a few Yu-Gi-Oh! pairs would still help, since its card size differs).
- [x] **Where the margin lives:** scanner profiles, with built-in Verified profiles for the fi-8170 and RS40 (decided 2026-12-06).
- [x] **Site default:** yes, each site gets its own default profile (decided 2026-12-06; phase 2).
- [x] **fi-8170 settings export:** cleaned single-profile `.pav`, test-imported (2026-12-06).
- [x] **RS40 settings export:** CaptureOnTouch can only make a full backup (`.cot`, a zip of XML). Shipped a sanitized copy (`OmniCard_RS40_TCG_Cards.cot`: save folder → Pictures, usage counter reset), test-restored by the owner (2026-12-06). Restoring replaces all CaptureOnTouch settings; the Settings card and Help warn about it.
