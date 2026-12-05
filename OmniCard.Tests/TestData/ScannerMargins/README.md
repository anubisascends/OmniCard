# Scanner margin samples

Paired scans of the same physical cards from different scanners, for the scanner margin normalization work
(`docs/superpowers/plans/2026-12-05-scanner-margin-normalization.md`).

- `Ricoh/`: Ricoh fi-8170 through PaperStream (Cropping ▸ Automatic Size, Background White, Output Size
  Margin 1 mm), 300 dpi, colour PNG. Files are exactly as the scanner wrote them (no re-saving). This is the
  reference layout the OCR regions are calibrated on. Mixed games (Lorcana, MTG, Riftbound, …).
- `RS40/` (to come): Canon RS40 scans of the same cards. **Keep the same file number for the same card**
  (`0001.png` in both folders is one card), so tests can compare the two scanners card by card.
