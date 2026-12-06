# Scan ▸ Upload zip + parallel batch matching

**Why:** scans made away from the server (another shop) had to go up through **Add images** one image per
request, then be matched in the browser. Slow both ways, and the browser had to stay open.

## Decisions (user, 2026-12-06)

- Upload through the Cloudflare Tunnel **and** on the LAN → pieces small enough for both.
- Each top-level folder in the zip = its own batch ("name / folder"), like watched folders.
- Matching starts as soon as the upload completes; batches start **unclaimed**.
- Anyone with the permission → new `scan.upload` ("Upload zip batches").
- A fixed size limit (4 GB), with a warning in the dialog before anything is sent.
- The scanner is chosen in the dialog.
- How many images are matched at once is an admin setting (see below).

## Design

| Piece | Where |
|---|---|
| Upload sessions, pieces, unpack, resume, purge | `OmniCard.Web/Services/ScanBatches/ScanZipUploadService.cs` |
| API (`/api/scan/batches/zip`) | `OmniCard.Web/Api/Controllers/ScanZipUploadsController.cs` |
| Parallel matching | `ScanBatchProcessor.ProcessAsync(workers, budget)`; `ScanFolderSettings.MatchWorkers` |
| Dialog | `ClientApp/src/components/ScanZipUploadDialog.tsx` (Scan page ▸ **Upload zip**) |
| Setting | Settings ▸ Scan ▸ Watched scan folders ▸ **Images matched at once** |

- **Pieces of 16 MB**: Cloudflare refuses request bodies over 100 MB; IIS's default `maxAllowedContentLength`
  is 30,000,000. A piece names its offset; one at or before the server's length overwrites from there, so a
  lost answer is just resent. 409 + `received` on a gap. Upload kept a day; the dialog resumes it when the
  same file (name + size) is chosen again.
- **No second temp folder**: entries are read from the zip straight into `scan-batches/{id}/` with names the
  server makes (zip-slip proof). Junk (`__MACOSX`, `._*`, `Thumbs.db`, `desktop.ini`, `_`/`.` folders) is
  ignored; non-images and >30 MB images are reported as skipped; SHA-256 duplicates are set aside as in the
  folder ingestor. Caps: 4 GB zip, 16 GB unpacked, disk free ≥ 2× zip + 1 GB at start.
- **Release per folder**: each batch is `Uploading` (hidden) while it fills, then Matching + unclaimed, so
  matching starts on the first folder while the rest unpack. `upload.json` records each folder's batch and
  whether it's done; a restart redoes only the half-made one.
- **Matching workers**: the matcher was already safe to call concurrently (OCR engine pool; the catalog lookup
  is behind `_matchGate`). The processor keeps N `Task.Run` matches in flight, excluding in-flight item ids
  from the next query. Default 2; max = logical processors (≤ 16); the card suggests `processors / 3`
  (1–4).

### Measured (2026-12-06, dev box: Ryzen 5 5600G, 6 cores / 12 threads, 150 MTG scans, HelpDemo DB)

| Workers | Time | Per minute | App peak working set |
|---|---|---|---|
| 1 | 205 s | 44 | 512 MB |
| 2 | 145 s | 62 | — |
| 4 | 78 s | 115 | 547 MB |
| 6 | 68 s | 132 | 555 MB |

Memory per worker is ~10 MB, so it isn't the limit; CPU is. Past 4 the gain flattens (+15 % for 6) while
interactive scans and SQL Server get squeezed.

### Worker count for the i5-12400 server (6 cores / 12 threads, 15.8 GB, 82 % used)

Suggested **4** (what the card suggests for 12 logical processors): same core/thread count as the measured
box. The 82 % memory use isn't a concern for matching (~40 MB more for 4 workers); it's most likely SQL
Server's buffer pool, which grows to whatever it's allowed. Go to 6 only for unattended overnight runs.

## Not done / follow-ups

- Run end to end against the HelpDemo DB on Kestrel/localhost (192 MB in 12 pieces, a dropped connection →
  retries → paused → resumed with the same file, the 4 GB warning, duplicates, junk). Not yet over the
  Cloudflare Tunnel / IIS with a real 2–3 GB zip.
- No client-side checksum per piece (TLS + the length check only).
- Interactive scans share the CPU with the workers; there is no priority between them.
