# Scanner margin normalization (support scanners without a margin)

**Status:** design proposal, not built. Waiting on sample scans and a decision on where the margin setting lives (see the end).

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

## Phases

1. **Normalization step** (`ScanLayout` + `ScanNormalizer` in `OmniCard.Imaging`, wired into `MatchAsync`), with the margin given by a single admin setting. Validate on the RS40 samples. This alone unblocks the new scanner.
2. **Scanner profiles:** admin CRUD, user preference, Scan page picker, per-folder profile, optional site default.
3. **Auto-detect + disagreement warning.**
4. **Calibration screen + OCR region overlay.**
5. **Help topic** (Scanning ▸ Scanner setup) and the README section on scanner settings; i18n strings.

## Needed before building

- [x] **Sample scans:** 75 paired Ricoh + RS40 scans committed 2026-12-06 (Lorcana, MTG, Riftbound, FFTCG and more; no Yu-Gi-Oh! seen in the spot checks, so a few Yu-Gi-Oh! pairs would still help, since its card size differs).
- [ ] **Decide where the margin lives:** scanner profiles with a per-site default (recommended), or a plain per-user value with an admin default (the original idea; simpler, but a user who moves between scanners has to keep changing it, and folder batches need their own setting anyway).
- [ ] **Decide whether a site default is wanted** (the per-site step in the profile order).
