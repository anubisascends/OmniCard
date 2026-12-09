# Condition grading (estimated) — plan

Status: phase 1 (engine) committed (c40421f); phase 2 (Scan page, webcam, intake, storage) built 2026-12-08, uncommitted,
not run live. Tuning waits for the labeled samples. Phases 3–4 not started.

## Goal

An optional **Estimate condition** step in scanning. When it's on, each scanned card gets an estimated
condition on the existing scale (NM / LP / MP / HP / DMG). The estimate comes with a confidence and a short
breakdown (centering, corners, edges, surface), so the reviewer sees *why*. It is an estimate, never a
grade: the UI always says "estimated".

## Decisions (user, 2026-12-08)

| Question | Decision |
|---|---|
| How | **Image analysis on the server** (no AI / external service): free, offline, deterministic. |
| Output | Existing condition codes + confidence + per-axis breakdown. No 1–10 number. |
| Effect | **Fills in the scan's Condition, marked "estimated", editable.** A condition set by hand always wins and is never overwritten by a re-grade. |
| Where | Scan page, watched-folder batches (+ Save as batch / zip upload), Intake, webcam/phone captures (confidence capped). |
| Backs | **Use duplex backs.** The scanner sends front then back; a back is recognised, paired with its front, and graded with it. |
| Tuning | **User scans labeled samples** per condition; they become a baseline test like the OCR samples. |
| Intake | Intake **already** prices by condition (`IntakeSettings.ConditionPercents`, NM 100 / LP 85 / MP 70 / HP 50 / DMG 30, applied in `IntakePricing.PriceLine`). The estimate just fills the condition the existing rules read: no new pricing. |
| Keep it | **Store the estimate with the copy** (new table), show it on the card's details, searchable. |

## Constraints found in the code

- **Grade the raw upload, never the normalized image.** `ScanNormalizer` fills card edges the scanner cut off
  with the card's own border pixels (`MissingEdgeFill.Extend`), which would erase exactly the wear we look for.
  The grader takes the original bytes plus the scanner profile.
- **RS40 scans crop into the card** (see scanner-margin-normalization). Edges and corners aren't in the image,
  so RS40 copies get centering + surface only, at low confidence, with a "scanner cut off the card's edges" note.
  The Ricoh fi-8170 (1 mm margin, 300 dpi) is the scanner this is tuned on.
- **Webcam / phone captures** (`scanner=reference` from `cardDetect.ts`): perspective, glare and uneven light.
  Graded, but confidence is capped at Low and the chip says so.
- **Foils**: holo shift looks like surface damage. Surface weight drops for foils; edges/corners still count.
- **White- or silver-bordered fronts** hide whitening; the back (dark on MTG, most games) carries the edge signal.
  This is why backs matter.
- Card-back reference art already exists per game (`CardBackAssets.Slug` → `wwwroot/img/card-back-{slug}.png`):
  used to recognise a back and as the clean reference to compare it against.
- The matched printing's catalog image (`CardImageCacheService`) is the clean reference for the front.

## Engine — `OmniCard.Imaging/Grading/` (no web/EF dependencies)

`ConditionGrader.Grade(GradingInput) → ConditionEstimate`

- `GradingInput`: front bytes, optional back bytes, optional front reference image (catalog art), back reference
  (card-back asset), game (card size via `ScanLayout.For`), dpi, source (`Flatbed`, `FlatbedCropped`, `Camera`),
  `IsFoil`.
- Steps:
  1. **Locate the card** in the raw scan: the outline against the bed (sub-pixel edge fit per side, corner
     radius), plus deskew. Fails → no estimate ("couldn't find the card's outline").
  2. **Centering** (front, and back where the game's back has a frame): border widths left/right and top/bottom
     from the outer edge to the inner frame → ratios like 55/45. Borderless/full-art → not measured.
  3. **Edges**: a thin band inside each side. Whitening = pixels much lighter than the border's own colour
     (and, on the back, than the card-back reference). Nicks = the outline straying from its fitted line.
     Reported per side.
  4. **Corners**: each corner's area vs an ideal rounded corner (missing material, bends) plus whitening.
  5. **Surface**: register the scan to the reference (the outline gives the transform), match tones,
     difference image → scratch/crease/stain blobs above a size and contrast threshold. Lower weight on foils.
  6. **Combine**: each axis → a condition by thresholds; overall = the worst axis, softened when only one
     axis drags it down marginally (graders work the same way: the worst flaw limits the grade). Confidence =
     how many axes were measured × image quality (source, dpi, back present).
- `ConditionEstimate`: `Condition`, `Confidence` (High/Medium/Low + 0–1), per-axis scores 0–100 and per-axis
  condition, centering ratios, defect list (axis, side/corner, box in image px, for an overlay later),
  `Limitations` (cropped edges, camera, foil, no back, no reference), `GraderVersion`.
- Thresholds live in one `GradingThresholds` record (code, not settings) tuned on the samples.
- **Back recognition**: `CardBackDetector.IsBack(image, game)` = pHash + colour distance to the game's back
  asset. Cheap, and it runs before matching, so a back never goes through the matcher.

## Samples + tests

- `OmniCard.Tests/TestData/ConditionGrading/<game>/<NM|LP|MP|HP|DMG>/`. File pairs `NNNN.jpg` (front) +
  `NNNN-back.jpg`. Plus `cards.json` (card id, foil) for the surface reference.
- **Wanted:** Ricoh fi-8170 duplex at the usual settings. ≥10 cards per condition for MTG plus at least one
  other game (ideally a black-bordered and a white/other-bordered one). Some foils. A few of the same cards
  through the RS40 and the webcam to check the confidence caps.
- `ConditionGradingBaselineTests` (Slow category, `ParallelImages`): exact match and within-one-step rates per
  condition, with documented floors. Back recognition must be 100% on the sample set (no front taken for a back).
- Unit tests on synthetic images: centering ratios, drawn whitening, clipped corner, foil weighting, cropped-
  scanner limitations.

## Persistence

- `ConditionEstimate` entity in `OmniCardDbContext` (one per `InventoryLot`, cascade delete): condition,
  confidence, per-axis scores/conditions, centering ratios, limitations, grader version, `CreatedUtc`. EF
  migration `AddConditionEstimates`.
- Lot split/clone copies the row (alongside `Condition`/`Language`). Merge rule: see open question 1.
- Batch items keep their estimate in `MatchJson` (as part of `ScanMatchDto`) plus a new
  `ScanBatchItem.BackFileName` for the paired back image.

## API + contracts

- `ScanMatchDto.IsCardBack` (match short-circuits for a back) and `ScanMatchDto.ConditionEstimate`
  (`ConditionEstimateDto`). `POST /api/scan/match` takes `grade=true`.
- `POST /api/scan/grade`: front + optional back + game + card id + foil + scanner → `ConditionEstimateDto`.
  Used when a back is paired after the front was matched, and when the identity is corrected (new reference).
- Commit requests (`ScanCommitService`, scan + batch + intake) carry the estimate, and the server stores it
  whenever there is one, even when the reviewer chose a different condition. That difference is what
  `is:gradediff` finds, and the data for retuning later.
- `CollectionCardDto` gets the estimate summary for the card details.

## SPA

- **Toggle** "Estimate condition" in the Scan page toolbar, user preference `scan.grading` (shared by intake,
  separate session key). Batches: per-game folder setting `EstimateCondition` in `ScanFolderSettings`,
  snapshotted on `ScanBatch` like `IsFoil`; Save as batch / zip upload take the Scan page's setting.
- **Back pairing on the Scan page**: a result with `IsCardBack` attaches to the previous non-back image in
  file order (it disappears as its own row, shows as a small flip thumbnail on the front), then `/grade` runs.
  A back with no front before it stays as a row marked "Card back — not matched" so nothing is lost silently.
- **Scan item**: `conditionSource: 'estimated' | 'manual' | 'default'`. The estimate fills Condition only while
  the source isn't manual. Bulk edit / manual pick → manual. Chip "LP (est.)" with a confidence dot; a popover
  shows the breakdown, centering ratios and limitations.
- Card details (CardEditDrawer / card page): "Estimated condition when scanned: LP (medium confidence)" +
  breakdown.
- Intake: the same chip in the quote; the customer view shows only the condition (no "estimated" marker, like
  the Buy List marker rule).
- All strings via i18n (`scan`, `intake`, `collection` namespaces); numbers via `useFormatters()`.

## Search

- `is:graded` (has an estimate), `estcond:` (estimated condition, ordered like `condition:`), `is:gradediff`
  (the copy's condition differs from its estimate). Added to `SharedSearchSchema` (with `ValueKind`/`Choices`
  for the query builder), `CollectionQueryBuilder`, `CollectionCardMatcher`, the query builder templates.
  Tag rules: not allowed (rules steer new cards before an estimate is committed).

## Phases

1. **Engine + samples**: `Grading/` (locate, centering, edges, corners, surface, combine), back detector,
   synthetic unit tests. Then tune on the user's samples → baseline test.
2. **Scan page + webcam + intake**: toggle, `grade` on match, `/grade`, back pairing, chip + popover,
   `conditionSource`, commit carries the estimate, `ConditionEstimate` table + migration, card details.
3. **Batches**: folder setting + snapshot, back pairing at ingest (`ScanFolderIngestor` order + back detector),
   `BackFileName`, grading in `ScanBatchProcessor`, batch review UI, Save as batch / zip carry backs.
4. **Search + docs + overlay**: `is:graded` / `estcond:` / `is:gradediff`, defect overlay on the compare
   image, Help topic (Scan ▸ Estimating condition, with screenshots, no customer data), README, notices if a
   package is added (none planned: SkiaSharp is enough).

## Phase 1 results (2026-12-08)

Built in `OmniCard.Imaging/Grading/` (no packages added): `ConditionGrader` (entry point, combine, confidence),
`CardOutlineLocator` (step scan per scanline + outward-preferring RANSAC per side), `EdgeWearAnalyzer`,
`CornerWearAnalyzer` (rays from the corner point vs the game's radius + per-corner radius fit),
`CenteringMeasurer`, `SurfaceAnalyzer` (mm grid, NCC registration incl. half turn, tone fit, marks),
`CardBackDetector`, `GradingThresholds` (every tunable number), `GradingModels` (`GradedFace`, not
`CardFace`, which `OmniCard.Shared.Cards` already has). Tests: `OmniCard.Tests/Services/Grading/`
(`ConditionGraderTests` on `SyntheticScans`, `CardBackDetectorTests` on the 75 Ricoh fronts), Slow category.

Findings on the real Ricoh fronts (`TestData/ScannerMargins/Ricoh`):
- **The Ricoh's leading (top) edge sits flush with the image** and blurs into a 3–5 px ramp (and a ~12 px
  shadow near the corners), so the top edge and both top corners can't be read. They are skipped and
  reported (`EdgeAtImageBorder`), never guessed. Ask whether PaperStream can leave a margin there too.
- **Corner radii differ by game** (median fitted radius: MTG 2.81, Lorcana 2.90, FFTCG 2.69, Riftbound 3.08,
  Cyberpunk 3.21 mm); a single radius made whole games read LP. Per-game in `GradingThresholds.CornerRadiusMm`.
- **Centering is informational.** Raw condition scales (TCGplayer) grade wear, not centering, so it's
  measured and shown but never lowers the condition.
- **Light/borderless fronts** (FFTCG, white-bordered MTG): whitening can't be told from art and the edge
  against the white background is faint. Points on light or busy borders are skipped; with a back, a
  borderless front's edges don't count (`BorderlessEdges` when there's no back). Some white-bordered MTG and
  light FFTCG fronts get no outline at all (no estimate rather than a wrong one): the backs carry them.
- **Back recognition**: no Ricoh front came near any game's back (best 0.45 correlation vs 0.72 needed).
- Speed: ~0.1 s without a reference, ~0.5–0.7 s with the surface check, single-threaded, 300 or 600 dpi.
- 64 of 75 fronts graded, mostly NM (unlabeled, so accuracy is unknown until the samples arrive).

### Samples wanted (for tuning)

`OmniCard.Tests/TestData/ConditionGrading/<300|600>/<game>/<NM|LP|MP|HP|DMG>/` holding the PaperStream
duplex output exactly as written (front, back, front, back… — the pairing is part of what's tested), plus a
`cards.json` per game folder naming each card (set code + collector number, foil) so the surface check gets
its catalog image. The same cards at 300 and 600 dpi.

## Settled after the plan (user, 2026-12-08)

1. **Stacking → (a)**: a graded copy only joins a stack with the same final condition; the stack keeps the
   worst estimate of its copies.
2. **Scan resolution → test 600 dpi**: the engine works in millimetres (dpi read from the file, else the
   scanner profile's default), so 300 and 600 dpi samples run through the same code. The baseline test
   reports both when the user supplies both.

## Phase 2 results (2026-12-08)

Built, not run live (tests: `OmniCard.Tests/Web/Grading/`, two grading cases in `CardScanControllerTests`).

- **Server.** `ConditionGradingService` (`OmniCard.Web/Services/Grading/`): `IsCardBack` (card-back asset from
  `wwwroot/img`, read once per game) and `GradeAsync` (source from the scanner profile: `reference` → Camera,
  a non-reference profile with `MaxCoverage ≤ 1` → FlatbedCropped; dpi = the profile's default; front
  reference = the printing's catalog art through `CardImageCacheService`, URL from `FindCardById`; at most
  ProcessorCount/2 at once). `POST /api/scan/match` takes `grade=true`: a back returns `IsCardBack` without
  matching. `POST /api/scan/grade` (front, optional back, game, gameCardId, isFoil, scanner, locationId).
- **Storage.** `LotConditionEstimate` (table `ConditionEstimates`, migration `AddConditionEstimates`): one row per
  lot, cascade delete, columns `Condition`/`Confidence`/`GraderVersion`/`HadBack` + the whole
  `ConditionEstimateDto` as `DetailsJson`. `ScanCommitItem.ConditionEstimate` is stored with the lot by
  `WebBinderCardService.AddScannedLots` (same save) whatever condition was chosen; `ConditionEstimateMapping`
  checks/clamps what the browser sent. Intake gets it for free (its lines are `ScanCommitItem`s).
- **Stacks (rule a).** `ConditionEstimates.ForSplit` (OmniCard.Collection/Inventory) next to every split:
  `WebBinderCardService` move/pocket/split/singles, `CardService` partial move, `ListingService` list split,
  `DeckReturnService` split; `ForMerge` (worse estimate wins) where a return rejoins a stack. The binder
  copy/paste pocket copy is a new physical card and takes none. **A new path that splits a lot must call
  `ForSplit`.**
- **Card details.** `GET /api/collection/{id}/condition-estimate` (204 when none); `CardEditDrawer` shows
  "Estimated when scanned (date):" + the chip.
- **SPA.** Switch "Estimate condition" in the Scan/Intake controls (user preference `scan.grading`, hidden in
  audits and batches). With it on, added files are sorted by name (numeric-aware) so duplex output stays
  front, back…; `matchItems` sends `grade`; a back row pairs with the previous image of the same add (`group`)
  once that one has matched, and leaves the list (`ScanItem.back`); unpaired backs stay as "Card back: not
  matched". A front is graded once matched and its next image has resolved (`mayGetBack`), again when
  `gradeSignature` (printing, foil, back) changes; 3 at once. The estimate fills Condition unless
  `conditionSource === 'manual'` (detail edit or bulk edit). Components: `components/ConditionEstimate.tsx`
  (`EstimateChip` + popover, `EstimateBreakdown`). Intake quote shows the chip to staff only.
- **Not yet:** Save as batch / zip upload don't carry estimates or backs (phase 3); audit commits ignore the
  estimate; `CollectionCardDto` has no estimate summary (comes with search, phase 4). Help: Scanning ▸
  Estimate condition + an Intake sentence (no screenshot yet).
