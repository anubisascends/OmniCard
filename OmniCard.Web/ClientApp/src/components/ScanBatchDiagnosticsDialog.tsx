import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  FormControlLabel,
  LinearProgress,
  Stack,
  Typography,
} from '@mui/material';
import DownloadIcon from '@mui/icons-material/Download';
import { api } from '../api/client';
import { useFormatters } from '../i18n/format';

/**
 * Prepares a scan batch's diagnostics file: one zip with the batch's scans, what each was matched as, the
 * reviewer's corrections and the batch's match settings (optionally a fresh match of every image with the
 * matcher's log), for sending to the developer so bad matches can be looked at and tested. The server
 * writes it in the background; this polls its progress and downloads it when it's ready.
 */
export function ScanBatchDiagnosticsDialog({
  batchId,
  batchName,
  open,
  onClose,
}: {
  batchId: number | null;
  batchName: string;
  open: boolean;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [problemsOnly, setProblemsOnly] = useState(false);
  const [includeTrace, setIncludeTrace] = useState(false);
  const [jobId, setJobId] = useState<string | null>(null);
  const downloaded = useRef<string | null>(null);

  const start = useMutation({
    mutationFn: () => api.scanBatchDiagnosticsStart(batchId!, { problemsOnly, includeTrace }),
    onSuccess: (job) => setJobId(job.id),
  });
  const resetStart = start.reset;

  // Each opening starts fresh (a file made earlier stays on the server for a day either way).
  useEffect(() => {
    if (!open) return;
    setProblemsOnly(false);
    setIncludeTrace(false);
    setJobId(null);
    resetStart();
  }, [open, batchId, resetStart]);
  const jobQuery = useQuery({
    queryKey: ['scan-batch-diagnostics', jobId],
    queryFn: () => api.scanBatchDiagnostics(jobId!),
    enabled: open && !!jobId,
    refetchInterval: (q) => (q.state.data?.status === 'Running' || !q.state.data ? 1_000 : false),
  });
  const job = jobQuery.data ?? start.data;

  // Download once, as soon as the file is ready; the button stays for a second try.
  const downloadUrl = job?.status === 'Done' ? api.scanBatchDiagnosticsDownloadUrl(job.id) : null;
  useEffect(() => {
    if (!downloadUrl || !job || downloaded.current === job.id) return;
    downloaded.current = job.id;
    const a = document.createElement('a');
    a.href = downloadUrl;
    a.download = job.fileName;
    document.body.appendChild(a);
    a.click();
    a.remove();
  }, [downloadUrl, job]);

  const size = (bytes: number) =>
    bytes >= 1024 * 1024 * 1024
      ? fmt.number(bytes / (1024 * 1024 * 1024), { style: 'unit', unit: 'gigabyte', maximumFractionDigits: 1 })
      : fmt.number(bytes / (1024 * 1024), { style: 'unit', unit: 'megabyte', maximumFractionDigits: 1 });

  const running = start.isPending || job?.status === 'Running';
  // The options can change again after a failure (Create then starts over).
  const locked = running || job?.status === 'Done';
  const error = (start.error as Error | null)?.message ?? (jobQuery.error as Error | null)?.message ?? job?.error;

  return (
    <Dialog open={open} onClose={onClose} maxWidth="sm" fullWidth>
      <DialogTitle>{t('scan.batches.diagnostics.title', { name: batchName })}</DialogTitle>
      <DialogContent>
        <Stack spacing={2}>
          <DialogContentText>{t('scan.batches.diagnostics.intro')}</DialogContentText>
          <Stack>
            <FormControlLabel
              disabled={locked}
              control={<Checkbox checked={problemsOnly} onChange={(e) => setProblemsOnly(e.target.checked)} />}
              label={t('scan.batches.diagnostics.problemsOnly')}
            />
            <FormControlLabel
              disabled={locked}
              control={<Checkbox checked={includeTrace} onChange={(e) => setIncludeTrace(e.target.checked)} />}
              label={t('scan.batches.diagnostics.includeTrace')}
            />
            <Typography variant="caption" color="text.secondary" sx={{ pl: 4 }}>
              {t('scan.batches.diagnostics.includeTraceHint')}
            </Typography>
          </Stack>
          {job?.status === 'Running' && (
            <Stack spacing={0.5}>
              <Typography variant="body2">
                {t('scan.batches.diagnostics.progress', { done: job.done, total: job.total })}
              </Typography>
              <LinearProgress
                variant={job.total > 0 ? 'determinate' : 'indeterminate'}
                value={job.total > 0 ? (job.done / job.total) * 100 : 0}
              />
            </Stack>
          )}
          {job?.status === 'Done' && (
            <Alert severity="success">
              {t('scan.batches.diagnostics.ready', {
                file: job.fileName,
                size: job.sizeBytes != null ? size(job.sizeBytes) : '',
              })}
            </Alert>
          )}
          {error && <Alert severity="error">{error}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{job?.status === 'Done' ? t('common.actions.close') : t('common.actions.cancel')}</Button>
        {downloadUrl && job ? (
          <Button variant="contained" startIcon={<DownloadIcon />} component="a" href={downloadUrl} download={job.fileName}>
            {t('scan.batches.diagnostics.download')}
          </Button>
        ) : (
          <Button
            variant="contained"
            disabled={running || batchId == null}
            onClick={() => start.mutate()}
          >
            {running ? t('scan.batches.diagnostics.preparing') : t('scan.batches.diagnostics.create')}
          </Button>
        )}
      </DialogActions>
    </Dialog>
  );
}
