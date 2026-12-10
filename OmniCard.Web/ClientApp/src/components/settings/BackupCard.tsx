import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  IconButton,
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
import BackupIcon from '@mui/icons-material/Backup';
import DeleteIcon from '@mui/icons-material/Delete';
import DownloadIcon from '@mui/icons-material/Download';
import RestoreIcon from '@mui/icons-material/Restore';
import UploadFileIcon from '@mui/icons-material/UploadFile';
import { api, ApiError } from '../../api/client';
import type { BackupDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';

const errorText = (e: unknown) => (e instanceof ApiError || e instanceof Error ? e.message : String(e));

/**
 * Settings ▸ Backup (OmniCard Personal only): the backups in `{data folder}/backups`. OmniCard makes one
 * a day and one before every database update or restore; "Back up now" adds one that is kept until
 * deleted. Restoring stops OmniCard and swaps the backup in when it starts again.
 */
export function BackupCard() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const list = useQuery({ queryKey: ['backups'], queryFn: api.backups });
  const fileInput = useRef<HTMLInputElement>(null);
  const [toDelete, setToDelete] = useState<BackupDto | null>(null);
  const [toRestore, setToRestore] = useState<BackupDto | null>(null);
  const [restarting, setRestarting] = useState(false);

  const refresh = () => qc.invalidateQueries({ queryKey: ['backups'] });
  const create = useMutation({ mutationFn: api.backupCreate, onSuccess: refresh });
  const remove = useMutation({
    mutationFn: (name: string) => api.backupDelete(name),
    onSuccess: () => {
      setToDelete(null);
      refresh();
    },
  });
  const upload = useMutation({ mutationFn: (file: File) => api.backupUpload(file), onSuccess: refresh });
  const restore = useMutation({
    mutationFn: (name: string) => api.backupRestore(name),
    onSuccess: () => {
      setToRestore(null);
      setRestarting(true);
    },
  });

  // While OmniCard restarts, keep asking until it answers again, then reload the whole app on the
  // restored data.
  useEffect(() => {
    if (!restarting) return;
    let wentAway = false;
    const timer = window.setInterval(async () => {
      try {
        const response = await fetch('/api/auth/status', { cache: 'no-store' });
        if (response.ok && wentAway) window.location.reload();
        if (!response.ok) wentAway = true;
      } catch {
        wentAway = true;
      }
    }, 2000);
    return () => window.clearInterval(timer);
  }, [restarting]);

  const size = (bytes: number) =>
    bytes >= 1024 * 1024 * 1024
      ? fmt.number(bytes / (1024 * 1024 * 1024), { style: 'unit', unit: 'gigabyte', maximumFractionDigits: 1 })
      : fmt.number(bytes / (1024 * 1024), { style: 'unit', unit: 'megabyte', maximumFractionDigits: 1 });

  const busy = create.isPending || upload.isPending || remove.isPending || restore.isPending;
  const error = create.error ?? upload.error ?? remove.error ?? restore.error;
  const backups = list.data?.backups ?? [];

  return (
    <Paper sx={{ p: 2 }}>
      <Stack spacing={2}>
        <Typography variant="h6">{t('settings.backup.title')}</Typography>
        <Typography variant="body2" color="text.secondary">
          {t('settings.backup.description')}
        </Typography>
        {list.data && (
          <Typography variant="body2" color="text.secondary">
            {t('settings.backup.folder', { folder: list.data.folder })}
            {' · '}
            {list.data.lastDailyUtc
              ? t('settings.backup.lastDaily', { when: fmt.dateTime(list.data.lastDailyUtc) })
              : t('settings.backup.noDailyYet')}
          </Typography>
        )}

        {restarting && (
          <Alert severity="info" icon={<CircularProgress size={18} />}>
            {t('settings.backup.restarting')}
          </Alert>
        )}
        {error && <Alert severity="error">{errorText(error)}</Alert>}
        {create.isSuccess && !busy && (
          <Alert severity="success" onClose={() => create.reset()}>
            {t('settings.backup.created', { name: create.data.name })}
          </Alert>
        )}
        {upload.isSuccess && !busy && (
          <Alert severity="success" onClose={() => upload.reset()}>
            {t('settings.backup.uploaded', { name: upload.data.name })}
          </Alert>
        )}

        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
          <Button
            variant="contained"
            startIcon={create.isPending ? <CircularProgress size={16} /> : <BackupIcon />}
            disabled={busy || restarting}
            onClick={() => create.mutate()}
          >
            {t('settings.backup.backUpNow')}
          </Button>
          <Button
            startIcon={upload.isPending ? <CircularProgress size={16} /> : <UploadFileIcon />}
            disabled={busy || restarting}
            onClick={() => fileInput.current?.click()}
          >
            {t('settings.backup.upload')}
          </Button>
          <input
            ref={fileInput}
            type="file"
            accept=".zip"
            hidden
            onChange={(e) => {
              const file = e.target.files?.[0];
              e.target.value = '';
              if (file) upload.mutate(file);
            }}
          />
        </Stack>

        {list.isLoading ? (
          <CircularProgress size={24} />
        ) : backups.length === 0 ? (
          <Typography color="text.secondary">{t('settings.backup.none')}</Typography>
        ) : (
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t('settings.backup.colCreated')}</TableCell>
                <TableCell>{t('settings.backup.colKind')}</TableCell>
                <TableCell align="right">{t('settings.backup.colSize')}</TableCell>
                <TableCell align="right" />
              </TableRow>
            </TableHead>
            <TableBody>
              {backups.map((b) => (
                <TableRow key={b.name}>
                  <TableCell>{fmt.dateTime(b.createdUtc)}</TableCell>
                  <TableCell>
                    <Tooltip title={t(`settings.backup.kindHint.${b.kind}`)}>
                      <Chip size="small" label={t(`settings.backup.kind.${b.kind}`)} />
                    </Tooltip>
                  </TableCell>
                  <TableCell align="right">{size(b.sizeBytes)}</TableCell>
                  <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>
                    <Tooltip title={t('settings.backup.download')}>
                      <IconButton size="small" component="a" href={api.backupDownloadUrl(b.name)} download={b.name}>
                        <DownloadIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                    <Tooltip title={t('settings.backup.restore')}>
                      <span>
                        <IconButton size="small" disabled={busy || restarting} onClick={() => setToRestore(b)}>
                          <RestoreIcon fontSize="small" />
                        </IconButton>
                      </span>
                    </Tooltip>
                    <Tooltip title={t('common.delete')}>
                      <span>
                        <IconButton size="small" disabled={busy || restarting} onClick={() => setToDelete(b)}>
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

      <Dialog open={!!toRestore} onClose={() => setToRestore(null)}>
        <DialogTitle>{t('settings.backup.restoreTitle')}</DialogTitle>
        <DialogContent>
          <DialogContentText>
            {toRestore && t('settings.backup.restoreConfirm', { when: fmt.dateTime(toRestore.createdUtc) })}
          </DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setToRestore(null)}>{t('common.cancel')}</Button>
          <Button
            color="warning"
            variant="contained"
            disabled={restore.isPending}
            onClick={() => toRestore && restore.mutate(toRestore.name)}
          >
            {t('settings.backup.restoreAndRestart')}
          </Button>
        </DialogActions>
      </Dialog>

      <Dialog open={!!toDelete} onClose={() => setToDelete(null)}>
        <DialogTitle>{t('settings.backup.deleteTitle')}</DialogTitle>
        <DialogContent>
          <DialogContentText>
            {toDelete && t('settings.backup.deleteConfirm', { when: fmt.dateTime(toDelete.createdUtc) })}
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
