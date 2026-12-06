import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  FormControlLabel,
  LinearProgress,
  MenuItem,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import CloudUploadIcon from '@mui/icons-material/CloudUpload';
import FolderZipIcon from '@mui/icons-material/FolderZip';
import { ApiError, api } from '../api/client';
import type { ScanZipUploadDto, SetInfoDto } from '../api/types';
import { useFormatters } from '../i18n/format';
import { LanguageSelect } from '../lib/cardLanguages';
import { holdScreenWakeLock, withRetry } from '../lib/resilientUpload';
import { LocationPickerField } from './LocationPickerField';
import { ScannerSelect, defaultScannerFor, scannerName, useScannerProfiles } from './ScannerSelect';
import { SelectField } from './SelectField';
import { SetMultiSelect } from './SetMultiSelect';
import { invalidateScanBatches } from './ScanBatchesPanel';

const CONDITIONS = ['NM', 'LP', 'MP', 'HP', 'DMG'];
/** A piece may take this long before it's tried again (16 MB at ~1 Mbit/s). */
const PIECE_TIMEOUT_MS = 5 * 60_000;
/** Times in a row the server may say a piece is still being written before giving up. */
const MAX_BUSY_RETRIES = 6;

/** What the Scan page is set to, so the dialog starts from it. */
export interface ScanZipDefaults {
  game: string;
  sets: SetInfoDto[];
  condition: string;
  language: string;
  isFoil: boolean;
  containerId: number | null;
  scannerId: string;
}

type Phase =
  | { kind: 'idle' }
  | { kind: 'uploading'; id: string; sent: number; total: number; bytesPerSecond: number | null; retrying: boolean }
  | { kind: 'paused'; id: string; sent: number; total: number; error: string }
  | { kind: 'unpacking'; upload: ScanZipUploadDto }
  | { kind: 'done'; upload: ScanZipUploadDto };

const stem = (fileName: string) => fileName.replace(/\.zip$/i, '');
const sameFile = (u: ScanZipUploadDto, f: File) => u.fileName === f.name && u.size === f.size;
const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));

/**
 * Scan ▸ Upload zip: send a zip of scan images (scanned somewhere else) to the server, where each
 * top-level folder becomes a background scan batch — as if it had been dropped in a watched folder.
 * The zip goes up in pieces, each retried when the connection drops; an upload that stops part-way is
 * kept for a day, and picking the same file again carries on from where it stopped. Once it's all there
 * the server unpacks it (the dialog can be closed) and the batches show up in Scan batches, unclaimed.
 */
export function ScanZipUploadDialog({
  open,
  onClose,
  defaults,
}: {
  open: boolean;
  onClose: () => void;
  defaults: ScanZipDefaults;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const fileInput = useRef<HTMLInputElement>(null);
  const stopRef = useRef<AbortController | null>(null);

  const [file, setFile] = useState<File | null>(null);
  const [name, setName] = useState('');
  const [game, setGame] = useState(defaults.game);
  const [sets, setSets] = useState<SetInfoDto[]>(defaults.sets);
  const [condition, setCondition] = useState(defaults.condition);
  const [language, setLanguage] = useState(defaults.language);
  const [isFoil, setIsFoil] = useState(defaults.isFoil);
  const [containerId, setContainerId] = useState<number | null>(defaults.containerId);
  const [scannerId, setScannerId] = useState(defaults.scannerId);
  const [phase, setPhase] = useState<Phase>({ kind: 'idle' });
  const [error, setError] = useState<string | null>(null);

  const gamesQuery = useQuery({ queryKey: ['games'], queryFn: api.games });
  const limitsQuery = useQuery({ queryKey: ['scan-zip-limits'], queryFn: api.scanZipLimits, enabled: open });
  const uploadsQuery = useQuery({ queryKey: ['scan-zip-uploads'], queryFn: api.scanZipUploads, enabled: open });
  const locations = useQuery({ queryKey: ['locations', undefined], queryFn: () => api.locations(), enabled: open });
  const scannerProfiles = useScannerProfiles();
  const defaultScanner = defaultScannerFor(
    scannerProfiles.data,
    containerId == null ? null : locations.data?.find((l) => l.id === containerId)?.siteId,
  );

  // Each opening starts from the Scan page's current settings.
  useEffect(() => {
    if (!open) return;
    setFile(null);
    setName('');
    setGame(defaults.game);
    setSets(defaults.sets);
    setCondition(defaults.condition);
    setLanguage(defaults.language);
    setIsFoil(defaults.isFoil);
    setContainerId(defaults.containerId);
    setScannerId(defaults.scannerId);
    setPhase({ kind: 'idle' });
    setError(null);
    // eslint-disable-next-line react-hooks/exhaustive-deps -- only when it opens
  }, [open]);

  // While the server unpacks, follow it; the batches appear in Scan batches as each folder is done.
  const unpackingId = phase.kind === 'unpacking' ? phase.upload.id : null;
  useEffect(() => {
    if (!unpackingId) return;
    let stopped = false;
    const timer = setInterval(() => {
      api
        .scanZipUpload(unpackingId)
        .then((u) => {
          if (stopped) return;
          invalidateScanBatches(qc);
          if (u.state === 'Done' || u.state === 'Failed') {
            setPhase({ kind: 'done', upload: u });
            void qc.invalidateQueries({ queryKey: ['scan-zip-uploads'] });
          } else setPhase({ kind: 'unpacking', upload: u });
        })
        .catch(() => undefined);
    }, 2000);
    return () => {
      stopped = true;
      clearInterval(timer);
    };
  }, [unpackingId, qc]);

  const bytes = (n: number) =>
    n >= 1024 ** 3
      ? t('scan.zipUpload.gb', { value: fmt.number(n / 1024 ** 3, { maximumFractionDigits: 2 }) })
      : t('scan.zipUpload.mb', { value: fmt.number(n / 1024 ** 2, { maximumFractionDigits: 1 }) });

  const maxZip = limitsQuery.data?.maxZipBytes;
  const unfinished = (uploadsQuery.data ?? []).filter((u) => u.state === 'Receiving');
  const resumable = file ? unfinished.find((u) => sameFile(u, file)) : undefined;
  const fileProblem = !file
    ? null
    : !/\.zip$/i.test(file.name)
      ? t('scan.zipUpload.notZip')
      : maxZip != null && file.size > maxZip
        ? t('scan.zipUpload.tooLarge', { size: bytes(file.size), max: bytes(maxZip) })
        : null;
  const busy = phase.kind === 'uploading';
  // Carrying on with an earlier upload: it keeps the settings it started with (held on the server).
  const settingsLocked = busy || phase.kind === 'paused' || !!resumable;

  const pickFile = (f: File | null) => {
    setFile(f);
    setError(null);
    setPhase({ kind: 'idle' });
    // An empty name takes the zip's (without .zip).
    if (f && name.trim() === '') setName(stem(f.name));
  };

  /** Send the file from where the server has it up to the end, then hand it over for unpacking. */
  const send = async (upload: ScanZipUploadDto, f: File) => {
    const stop = new AbortController();
    stopRef.current = stop;
    const releaseWakeLock = holdScreenWakeLock();
    let sent = upload.received;
    const startedAt = performance.now();
    const startedFrom = sent;
    let busyRetries = 0;
    const report = (retrying: boolean) => {
      const seconds = (performance.now() - startedAt) / 1000;
      setPhase({
        kind: 'uploading',
        id: upload.id,
        sent,
        total: f.size,
        bytesPerSecond: seconds > 2 && sent > startedFrom ? (sent - startedFrom) / seconds : null,
        retrying,
      });
    };
    try {
      report(false);
      while (sent < f.size) {
        const offset = sent;
        const piece = f.slice(offset, Math.min(f.size, offset + upload.chunkSize));
        try {
          sent = await withRetry((signal) => api.scanZipPiece(upload.id, offset, piece, signal), {
            signal: stop.signal,
            timeoutMs: PIECE_TIMEOUT_MS,
            onRetry: () => report(true),
          });
          busyRetries = 0;
        } catch (e) {
          if (stop.signal.aborted) throw e;
          // A 409 says where the server is (carry on from there), or that a piece is still being written.
          const received = e instanceof ApiError ? (e.body as { received?: number } | undefined)?.received : undefined;
          if (e instanceof ApiError && e.status === 409 && typeof received === 'number') sent = received;
          else if (e instanceof ApiError && e.status === 409 && ++busyRetries <= MAX_BUSY_RETRIES) await sleep(5000);
          else throw e;
        }
        report(false);
      }
      const finished = await withRetry(() => api.scanZipFinish(upload.id), { signal: stop.signal });
      void qc.invalidateQueries({ queryKey: ['scan-zip-uploads'] });
      setPhase({ kind: 'unpacking', upload: finished });
    } catch (e) {
      const message = stop.signal.aborted
        ? t('scan.zipUpload.stopped')
        : e instanceof Error && e.message
          ? e.message
          : String(e);
      // Only a refusal (4xx other than a conflict) ends it; anything else can carry on later.
      if (e instanceof ApiError && e.status >= 400 && e.status < 500 && e.status !== 409 && e.status !== 408) {
        setError(message);
        setPhase({ kind: 'idle' });
      } else setPhase({ kind: 'paused', id: upload.id, sent, total: f.size, error: message });
      void qc.invalidateQueries({ queryKey: ['scan-zip-uploads'] });
    } finally {
      releaseWakeLock();
      stopRef.current = null;
    }
  };

  const start = async () => {
    if (!file || fileProblem) return;
    setError(null);
    try {
      const upload =
        resumable ??
        (phase.kind === 'paused' ? await api.scanZipUpload(phase.id) : null) ??
        (await api.scanZipStart({
          game,
          name: name.trim() || null,
          fileName: file.name,
          size: file.size,
          isFoil,
          condition,
          language: language || null,
          setCodes: sets.map((s) => s.setCode),
          defaultContainerId: containerId,
          scannerProfileId: scannerId || null,
        }));
      await send(upload, file);
    } catch (e) {
      setError(e instanceof Error && e.message ? e.message : String(e));
    }
  };

  const discard = async (id: string) => {
    try {
      await api.scanZipCancel(id);
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    }
    if (phase.kind === 'paused' && phase.id === id) setPhase({ kind: 'idle' });
    void qc.invalidateQueries({ queryKey: ['scan-zip-uploads'] });
  };

  const gameName = (id: string) => gamesQuery.data?.find((g) => g.id === id)?.displayName ?? id;
  const progress =
    phase.kind === 'uploading' || phase.kind === 'paused' ? (phase.sent / Math.max(1, phase.total)) * 100 : 0;
  const secondsLeft =
    phase.kind === 'uploading' && phase.bytesPerSecond ? (phase.total - phase.sent) / phase.bytesPerSecond : null;

  return (
    <Dialog open={open} onClose={() => !busy && onClose()} maxWidth="sm" fullWidth>
      <DialogTitle>{t('scan.zipUpload.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2}>
          <DialogContentText>
            {t('scan.zipUpload.intro', { max: maxZip != null ? bytes(maxZip) : '…' })}
          </DialogContentText>

          {unfinished.length > 0 && phase.kind === 'idle' && !resumable && (
            <Alert severity="info">
              {t('scan.zipUpload.unfinishedIntro')}
              {unfinished.map((u) => (
                <Stack key={u.id} direction="row" spacing={1} alignItems="center" sx={{ mt: 0.5 }}>
                  <Typography variant="body2" sx={{ flex: 1 }}>
                    {t('scan.zipUpload.unfinishedLine', {
                      file: u.fileName,
                      game: gameName(u.game),
                      percent: fmt.percent(u.received / Math.max(1, u.size), 0),
                      date: fmt.dateTime(u.createdUtc),
                    })}
                  </Typography>
                  <Button size="small" color="error" onClick={() => void discard(u.id)}>
                    {t('scan.zipUpload.discard')}
                  </Button>
                </Stack>
              ))}
            </Alert>
          )}

          <Stack direction="row" spacing={2} alignItems="center">
            <Button
              variant="outlined"
              startIcon={<FolderZipIcon />}
              disabled={busy}
              onClick={() => fileInput.current?.click()}
            >
              {file ? t('scan.zipUpload.changeFile') : t('scan.zipUpload.chooseFile')}
            </Button>
            <Typography variant="body2" color={file ? 'text.primary' : 'text.secondary'} noWrap sx={{ minWidth: 0 }}>
              {file ? `${file.name} · ${bytes(file.size)}` : t('scan.zipUpload.noFile')}
            </Typography>
            <input
              ref={fileInput}
              type="file"
              accept=".zip,application/zip,application/x-zip-compressed"
              hidden
              onChange={(e) => {
                pickFile(e.target.files?.[0] ?? null);
                e.target.value = '';
              }}
            />
          </Stack>
          {fileProblem && <Alert severity="error">{fileProblem}</Alert>}
          {resumable && phase.kind === 'idle' && (
            <Alert severity="info">
              {t('scan.zipUpload.resumeFound', {
                percent: fmt.percent(resumable.received / Math.max(1, resumable.size), 0),
                name: resumable.name,
                game: gameName(resumable.game),
              })}
            </Alert>
          )}

          {!resumable && (
          <>
          <TextField
            label={t('scan.zipUpload.name')}
            helperText={t('scan.zipUpload.nameHelp')}
            value={name}
            disabled={settingsLocked}
            onChange={(e) => setName(e.target.value)}
            slotProps={{ htmlInput: { maxLength: 150 } }}
          />
          <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap>
            <SelectField
              size="small"
              label={t('common.labels.game')}
              value={game}
              disabled={settingsLocked}
              onChange={(e) => {
                setGame(String(e.target.value));
                setSets([]);
                setLanguage('');
              }}
              sx={{ minWidth: 200 }}
            >
              {gamesQuery.data?.map((g) => (
                <MenuItem key={g.id} value={g.id}>
                  {g.displayName}
                </MenuItem>
              ))}
            </SelectField>
            <SelectField
              size="small"
              label={t('common.labels.condition')}
              value={condition}
              disabled={settingsLocked}
              onChange={(e) => setCondition(String(e.target.value))}
              sx={{ minWidth: 120 }}
            >
              {CONDITIONS.map((c) => (
                <MenuItem key={c} value={c}>
                  {c}
                </MenuItem>
              ))}
            </SelectField>
            <LanguageSelect
              game={game}
              allowAuto
              label={t('scan.controls.language')}
              value={language}
              disabled={settingsLocked}
              onChange={setLanguage}
            />
            <FormControlLabel
              disabled={settingsLocked}
              control={<Checkbox checked={isFoil} onChange={(e) => setIsFoil(e.target.checked)} />}
              label={t('common.labels.foil')}
            />
          </Stack>
          {!settingsLocked && (
            <SetMultiSelect game={game} value={sets} onChange={setSets} label={t('scan.controls.artSets')} />
          )}
          <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap>
            <LocationPickerField
              label={t('scan.zipUpload.location')}
              value={containerId}
              onChange={setContainerId}
              clearable
              emptyText={t('scan.zipUpload.noLocation')}
              disabled={settingsLocked}
              size="small"
              sx={{ minWidth: 240, flex: 1 }}
            />
            <ScannerSelect
              label={t('scan.controls.scanner')}
              value={scannerId}
              onChange={setScannerId}
              disabled={settingsLocked}
              defaultLabel={t('scan.controls.scannerAutomatic', { name: scannerName(t, defaultScanner) })}
              sx={{ minWidth: 240, flex: 1 }}
            />
          </Stack>
          </>
          )}

          {(phase.kind === 'uploading' || phase.kind === 'paused') && (
            <Box>
              <LinearProgress variant="determinate" value={progress} />
              <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>
                {[
                  t('scan.zipUpload.sent', { sent: bytes(phase.sent), total: bytes(phase.total) }),
                  phase.kind === 'uploading' && phase.bytesPerSecond
                    ? t('scan.zipUpload.speed', { speed: bytes(phase.bytesPerSecond) })
                    : null,
                  secondsLeft != null ? t('scan.zipUpload.timeLeft', { minutes: fmt.number(Math.ceil(secondsLeft / 60)) }) : null,
                ]
                  .filter(Boolean)
                  .join(' · ')}
                {phase.kind === 'uploading' && phase.retrying && <> {t('scan.saveBatch.retrying')}</>}
              </Typography>
              {phase.kind === 'uploading' && (
                <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>
                  {t('scan.zipUpload.keepOpen')}
                </Typography>
              )}
            </Box>
          )}
          {phase.kind === 'paused' && <Alert severity="warning">{t('scan.zipUpload.paused', { error: phase.error })}</Alert>}
          {phase.kind === 'unpacking' && (
            <Box>
              <LinearProgress />
              <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
                {t('scan.zipUpload.unpacking', { count: phase.upload.images })}
              </Typography>
            </Box>
          )}
          {phase.kind === 'done' && phase.upload.state === 'Done' && (
            <Alert severity="success">
              {phase.upload.images > phase.upload.duplicates
                ? t('scan.zipUpload.done', { count: phase.upload.batches, images: phase.upload.images })
                : t('scan.zipUpload.nothingNew')}
              {phase.upload.duplicates > 0 && <> {t('scan.saveBatch.duplicates', { count: phase.upload.duplicates })}</>}
              {phase.upload.skipped > 0 && (
                <>
                  {' '}
                  {t('scan.zipUpload.skipped', { count: phase.upload.skipped })}
                  <Box component="ul" sx={{ my: 0.5, pl: 2.5 }}>
                    {phase.upload.skippedFiles.map((f) => (
                      <li key={f}>{f}</li>
                    ))}
                  </Box>
                </>
              )}
            </Alert>
          )}
          {phase.kind === 'done' && phase.upload.state === 'Failed' && (
            <Alert severity="error">{t('scan.zipUpload.failed', { error: phase.upload.error })}</Alert>
          )}
          {error && <Alert severity="error">{error}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        {busy ? (
          <Button onClick={() => stopRef.current?.abort()}>{t('scan.zipUpload.stop')}</Button>
        ) : (
          <>
            {phase.kind === 'paused' && (
              <Button color="error" onClick={() => void discard(phase.id)}>
                {t('scan.zipUpload.discard')}
              </Button>
            )}
            <Button onClick={onClose}>
              {phase.kind === 'unpacking' || phase.kind === 'done' ? t('common.actions.close') : t('common.actions.cancel')}
            </Button>
            {phase.kind !== 'unpacking' && phase.kind !== 'done' && (
              <Button
                variant="contained"
                startIcon={<CloudUploadIcon />}
                disabled={!file || !!fileProblem || !game}
                onClick={() => void start()}
              >
                {phase.kind === 'paused' || resumable ? t('scan.zipUpload.resume') : t('scan.zipUpload.upload')}
              </Button>
            )}
          </>
        )}
      </DialogActions>
    </Dialog>
  );
}
