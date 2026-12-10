import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link as RouterLink } from 'react-router-dom';
import {
  Alert,
  Box,
  Button,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  IconButton,
  LinearProgress,
  Link,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Tooltip,
  Typography,
} from '@mui/material';
import DeleteIcon from '@mui/icons-material/Delete';
import DownloadIcon from '@mui/icons-material/Download';
import MoveUpIcon from '@mui/icons-material/MoveUp';
import UploadFileIcon from '@mui/icons-material/UploadFile';
import { api, ApiError } from '../../api/client';
import type { TransferFileDto, TransferImportDto, TransferProgressDto } from '../../api/types';
import { useEdition } from '../../context/useEdition';
import { useFormatters } from '../../i18n/format';
import { holdScreenWakeLock, withRetry } from '../../lib/resilientUpload';

const errorText = (e: unknown) => (e instanceof ApiError || e instanceof Error ? e.message : String(e));
const PIECE_TIMEOUT_MS = 5 * 60_000;

function useSize() {
  const fmt = useFormatters();
  return (bytes: number) =>
    bytes >= 1024 * 1024 * 1024
      ? fmt.number(bytes / (1024 * 1024 * 1024), { style: 'unit', unit: 'gigabyte', maximumFractionDigits: 1 })
      : fmt.number(bytes / (1024 * 1024), { style: 'unit', unit: 'megabyte', maximumFractionDigits: 1 });
}

function ProgressLine({ progress }: { progress?: TransferProgressDto | null }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const fraction = progress?.fraction ?? 0;
  return (
    <Box>
      <Typography variant="body2" color="text.secondary">
        {t(`settings.transfer.step.${progress?.step ?? 'checking'}`)} · {fmt.percent(fraction)}
      </Typography>
      <LinearProgress variant="determinate" value={Math.round(fraction * 100)} />
    </Box>
  );
}

/** Settings ▸ Move to OmniCard Server (Personal) or Import from OmniCard Personal (Server admins). */
export function TransferCard() {
  const { isPersonal } = useEdition();
  return isPersonal ? <MoveToServerCard /> : <ImportFromPersonalCard />;
}

/**
 * OmniCard Personal: writes a transfer file (`.omnicard`) of the whole collection to take to OmniCard Server.
 * It is written in the background into `{data folder}/transfer`; the newest three are kept.
 */
function MoveToServerCard() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const size = useSize();
  const qc = useQueryClient();
  const status = useQuery({
    queryKey: ['transfer-export'],
    queryFn: api.transferExport,
    refetchInterval: (q) => (q.state.data?.state === 'Running' ? 1000 : false),
  });
  const [toDelete, setToDelete] = useState<TransferFileDto | null>(null);
  const refresh = () => qc.invalidateQueries({ queryKey: ['transfer-export'] });
  const start = useMutation({
    mutationFn: api.transferExportStart,
    onSuccess: (data) => qc.setQueryData(['transfer-export'], data),
  });
  const remove = useMutation({
    mutationFn: (name: string) => api.transferExportDelete(name),
    onSuccess: () => {
      setToDelete(null);
      void refresh();
    },
  });

  const data = status.data;
  const running = data?.state === 'Running';
  const files = data?.files ?? [];
  const error = start.error ?? remove.error;

  return (
    <Paper sx={{ p: 2 }}>
      <Stack spacing={2}>
        <Typography variant="h6">{t('settings.transfer.personal.title')}</Typography>
        <Typography variant="body2" color="text.secondary">
          {t('settings.transfer.personal.description')}
        </Typography>
        <Box component="ul" sx={{ m: 0, pl: 3 }}>
          <Typography component="li" variant="body2">
            {t('settings.transfer.personal.carried')}
          </Typography>
          <Typography component="li" variant="body2">
            {t('settings.transfer.personal.notCarried')}
          </Typography>
          <Typography component="li" variant="body2">
            {t('settings.transfer.personal.emptyServer')}
          </Typography>
        </Box>
        {data && (
          <Typography variant="body2" color="text.secondary">
            {t('settings.transfer.personal.folder', { folder: data.folder })}
          </Typography>
        )}

        {error && <Alert severity="error">{errorText(error)}</Alert>}
        {data?.state === 'Failed' && data.error && <Alert severity="error">{data.error}</Alert>}
        {running && <ProgressLine progress={data?.progress} />}
        {data?.state === 'Done' && files[0] && (
          <Alert severity="success">{t('settings.transfer.personal.done', { name: files[0].name })}</Alert>
        )}

        <Stack direction="row" spacing={1}>
          <Button
            variant="contained"
            startIcon={running || start.isPending ? <CircularProgress size={16} /> : <MoveUpIcon />}
            disabled={running || start.isPending}
            onClick={() => start.mutate()}
          >
            {t('settings.transfer.personal.create')}
          </Button>
        </Stack>

        {files.length === 0 ? (
          <Typography color="text.secondary">{t('settings.transfer.personal.none')}</Typography>
        ) : (
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t('settings.transfer.personal.colCreated')}</TableCell>
                <TableCell align="right">{t('settings.transfer.personal.colSize')}</TableCell>
                <TableCell align="right" />
              </TableRow>
            </TableHead>
            <TableBody>
              {files.map((f) => (
                <TableRow key={f.name}>
                  <TableCell>{fmt.dateTime(f.createdUtc)}</TableCell>
                  <TableCell align="right">{size(f.sizeBytes)}</TableCell>
                  <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>
                    <Tooltip title={t('settings.transfer.personal.download')}>
                      <IconButton size="small" component="a" href={api.transferExportDownloadUrl(f.name)} download={f.name}>
                        <DownloadIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                    <Tooltip title={t('common.delete')}>
                      <span>
                        <IconButton size="small" disabled={remove.isPending} onClick={() => setToDelete(f)}>
                          <DeleteIcon fontSize="small" />
                        </IconButton>
                      </span>
                    </Tooltip>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </Stack>

      <Dialog open={!!toDelete} onClose={() => setToDelete(null)}>
        <DialogTitle>{t('settings.transfer.personal.deleteTitle')}</DialogTitle>
        <DialogContent>
          <DialogContentText>
            {toDelete && t('settings.transfer.personal.deleteConfirm', { when: fmt.dateTime(toDelete.createdUtc) })}
          </DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setToDelete(null)}>{t('common.cancel')}</Button>
          <Button
            color="error"
            variant="contained"
            disabled={remove.isPending}
            onClick={() => toDelete && remove.mutate(toDelete.name)}
          >
            {t('common.delete')}
          </Button>
        </DialogActions>
      </Dialog>
    </Paper>
  );
}

type UploadPhase =
  | { kind: 'idle' }
  | { kind: 'uploading'; sent: number; total: number }
  | { kind: 'paused'; id: string; error: string };

/**
 * OmniCard Server (admins): imports a transfer file from OmniCard Personal into a server that has no
 * collection yet. The file goes up in pieces (resumable), then the server imports it in the background.
 */
function ImportFromPersonalCard() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const size = useSize();
  const qc = useQueryClient();
  const fileInput = useRef<HTMLInputElement>(null);
  const stopRef = useRef<AbortController | null>(null);
  const [file, setFile] = useState<File | null>(null);
  const [phase, setPhase] = useState<UploadPhase>({ kind: 'idle' });
  const [error, setError] = useState<string | null>(null);
  const status = useQuery({
    queryKey: ['transfer-import'],
    queryFn: api.transferImportStatus,
    refetchInterval: (q) => (q.state.data?.latest?.state === 'Importing' ? 1500 : false),
  });

  useEffect(() => () => stopRef.current?.abort(), []);

  const data = status.data;
  const latest = data?.latest;
  const importing = latest?.state === 'Importing';
  const uploading = phase.kind === 'uploading';

  const send = async (upload: TransferImportDto, f: File, chunkSize: number) => {
    const stop = new AbortController();
    stopRef.current = stop;
    const releaseWakeLock = holdScreenWakeLock();
    let sent = upload.received;
    try {
      setPhase({ kind: 'uploading', sent, total: f.size });
      while (sent < f.size) {
        const offset = sent;
        const piece = f.slice(offset, Math.min(f.size, offset + chunkSize));
        try {
          sent = await withRetry((signal) => api.transferImportPiece(upload.id, offset, piece, signal), {
            signal: stop.signal,
            timeoutMs: PIECE_TIMEOUT_MS,
          });
        } catch (e) {
          const received = e instanceof ApiError ? (e.body as { received?: number } | undefined)?.received : undefined;
          if (e instanceof ApiError && e.status === 409 && typeof received === 'number') sent = received;
          else throw e;
        }
        setPhase({ kind: 'uploading', sent, total: f.size });
      }
      await withRetry(() => api.transferImportFinish(upload.id), { signal: stop.signal });
      setPhase({ kind: 'idle' });
      setFile(null);
    } catch (e) {
      const message = errorText(e);
      if (e instanceof ApiError && e.status >= 400 && e.status < 500 && e.status !== 408) {
        setError(message);
        setPhase({ kind: 'idle' });
      } else setPhase({ kind: 'paused', id: upload.id, error: message });
    } finally {
      releaseWakeLock();
      void qc.invalidateQueries({ queryKey: ['transfer-import'] });
    }
  };

  const begin = async () => {
    if (!file || !data) return;
    setError(null);
    try {
      const upload = await api.transferImportStart({ fileName: file.name, size: file.size });
      await send(upload, file, data.chunkSize);
    } catch (e) {
      setError(errorText(e));
    }
  };

  const resume = async (id: string) => {
    if (!file || !data) return;
    setError(null);
    try {
      await send(await api.transferImport(id), file, data.chunkSize);
    } catch (e) {
      setError(errorText(e));
    }
  };

  const report = latest?.state === 'Done' ? latest.report : null;

  return (
    <Paper sx={{ p: 2 }}>
      <Stack spacing={2}>
        <Typography variant="h6">{t('settings.transfer.server.title')}</Typography>
        <Typography variant="body2" color="text.secondary">
          {t('settings.transfer.server.description')}
        </Typography>

        {status.isLoading && <CircularProgress size={24} />}
        {error && <Alert severity="error">{error}</Alert>}
        {latest?.state === 'Failed' && latest.error && <Alert severity="error">{latest.error}</Alert>}

        {importing && (
          <Alert severity="info" icon={<CircularProgress size={18} />}>
            <Stack spacing={1}>
              <span>{t('settings.transfer.server.importing', { name: latest.fileName })}</span>
              <ProgressLine progress={latest.progress} />
            </Stack>
          </Alert>
        )}

        {report && (
          <Alert severity="success">
            <Stack spacing={1}>
              <span>
                {t('settings.transfer.server.done', {
                  machine: report.machineName,
                  when: fmt.dateTime(report.createdUtc),
                  rows: fmt.number(report.tables.reduce((sum, table) => sum + table.copied, 0)),
                  files: fmt.number(report.filesCopied),
                })}
              </span>
              {report.games.length > 0 && (
                <span>
                  {t('settings.transfer.server.downloadCatalogs', { games: report.games.join(', ') })}{' '}
                  <Link component={RouterLink} to="/settings?tab=catalog">
                    {t('settings.transfer.server.openCatalog')}
                  </Link>
                </span>
              )}
              <span>{t('settings.transfer.server.reconnectEbay')}</span>
              {report.settingsKept.length > 0 && (
                <span>{t('settings.transfer.server.settingsKept', { files: report.settingsKept.join(', ') })}</span>
              )}
              {report.warnings.map((w) => (
                <span key={w}>{w}</span>
              ))}
            </Stack>
          </Alert>
        )}

        {data && !data.canImport && !importing && !report && (
          <Alert severity="warning">
            {t('settings.transfer.server.notEmpty', { tables: data.blocking.join(', ') })}
          </Alert>
        )}

        {data?.canImport && !importing && (
          <>
            <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
              <Button
                startIcon={<UploadFileIcon />}
                disabled={uploading}
                onClick={() => fileInput.current?.click()}
              >
                {t('settings.transfer.server.choose')}
              </Button>
              <input
                ref={fileInput}
                type="file"
                accept=".omnicard"
                hidden
                onChange={(e) => {
                  const chosen = e.target.files?.[0];
                  e.target.value = '';
                  if (chosen) setFile(chosen);
                }}
              />
              {file && (
                <Typography variant="body2">
                  {file.name} · {size(file.size)}
                </Typography>
              )}
            </Stack>
            {file && file.size > data.maxBytes && (
              <Alert severity="error">{t('settings.transfer.server.tooLarge', { max: size(data.maxBytes) })}</Alert>
            )}
            {phase.kind === 'uploading' && (
              <Box>
                <Typography variant="body2" color="text.secondary">
                  {t('settings.transfer.server.uploading', { sent: size(phase.sent), total: size(phase.total) })}
                </Typography>
                <LinearProgress variant="determinate" value={Math.round((phase.sent / Math.max(1, phase.total)) * 100)} />
              </Box>
            )}
            {phase.kind === 'paused' && (
              <Alert
                severity="warning"
                action={
                  <Button color="inherit" size="small" disabled={!file} onClick={() => void resume(phase.id)}>
                    {t('settings.transfer.server.resume')}
                  </Button>
                }
              >
                {t('settings.transfer.server.paused', { error: phase.error })}
              </Alert>
            )}
            <Stack direction="row" spacing={1}>
              <Button
                variant="contained"
                startIcon={uploading ? <CircularProgress size={16} /> : <MoveUpIcon />}
                disabled={!file || uploading || phase.kind === 'paused' || file.size > data.maxBytes}
                onClick={() => void begin()}
              >
                {t('settings.transfer.server.import')}
              </Button>
              {uploading && (
                <Button onClick={() => stopRef.current?.abort()}>{t('settings.transfer.server.stop')}</Button>
              )}
            </Stack>
          </>
        )}
      </Stack>
    </Paper>
  );
}
