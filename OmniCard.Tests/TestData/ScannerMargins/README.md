# Scanner margin samples

Paired scans of the same physical cards from different scanners, for the scanner margin normalization work
(`docs/superpowers/plans/2026-12-05-scanner-margin-normalization.md`).

- `Ricoh/`: Ricoh fi-8170 through PaperStream (Cropping ▸ Automatic Size, Background White, Output Size
  Margin 1 mm), 300 dpi, colour PNG. Files are exactly as the scanner wrote them (no re-saving). This is the
  reference layout the OCR regions are calibrated on. Mixed games (Lorcana, MTG, Riftbound, …).
- `RS40/`: Canon RS40 through CaptureOnTouch, PNG tagged 300 dpi, the same 75 cards. **The same file number
  is the same card in both folders**, so tests can compare the two scanners card by card. Files are exactly
  as the scanner wrote them, only renamed. The feed order differed from the Ricoh run, so the original
  `Scan_NNN.png` names map as follows (pairs confirmed by image correlation plus spot checks by eye):
  - `Scan_001`–`Scan_027` → `0001`–`0027`
  - `Scan_028`–`Scan_030` → `0030`–`0032`
  - `Scan_031` → `0029`
  - `Scan_032`–`Scan_057` → `0033`–`0058`
  - `Scan_058` → `0028`
  - `Scan_059`–`Scan_075` → `0059`–`0075`

  Some cards appear twice in a row (e.g. `0001`/`0002`). For those, which copy pairs with which doesn't
  matter.
