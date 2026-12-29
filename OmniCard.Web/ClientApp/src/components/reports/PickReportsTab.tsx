import { useEffect, useState, type FormEvent } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  FormControlLabel,
  InputAdornment,
  LinearProgress,
  Paper,
  Stack,
  Switch,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import ArrowBackIcon from '@mui/icons-material/ArrowBack';
import DownloadIcon from '@mui/icons-material/Download';
import QrCodeScannerIcon from '@mui/icons-material/QrCodeScanner';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { PickReportDto, PickReportLineDto, PickReportStatus, PickVerifyAction } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { useBarcodeWedge } from '../../lib/barcodeWedge';
import { LocationPickerField } from '../LocationPickerField';
import { SINGLES } from '../../lib/locationDepartments';

const STATUS_COLOR: Record<PickReportStatus, 'default' | 'primary' | 'success'> = {
  Open: 'default',
  PartiallyVerified: 'primary',
  Completed: 'success',
};

/**
 * Reports ▸ Pick reports: open a pick report made on Stock aging by its code (typed, or scanned with a barcode scanner,
 * with or without the box focused) and check its lines off: move the copies to where they went, confirm copies moved on
 * another screen, or skip them. Without a code it lists recent pick reports. The open report is `?code=` in the URL.
 */
export function PickReportsTab({ siteId, multiSite }: { siteId: number | undefined; multiSite: boolean }) {
  const { t } = useTranslation();
  const [params, setParams] = useSearchParams();
  const code = params.get('code');
  const open = (value: string) => {
    const trimmed = value.trim();
    if (trimmed) setParams({ code: trimmed.toUpperCase() });
  };
  // A scan anywhere on the page (no box focused) opens that report.
  useBarcodeWedge(open);

  return (
    <Stack spacing={2}>
      <Typography variant="body2" color="text.secondary">{t('reports.pickReports.help')}</Typography>
      <CodeBox onOpen={open} />
      {code ? (
        <PickReportView code={code} onBack={() => setParams({})} />
      ) : (
        <PickReportList siteId={siteId} multiSite={multiSite} onOpen={open} />
      )}
    </Stack>
  );
}

/** The code box: Enter (which barcode scanners send after the code) opens the report. */
function CodeBox({ onOpen }: { onOpen: (code: string) => void }) {
  const { t } = useTranslation();
  const [value, setValue] = useState('');
  const submit = (e: FormEvent) => {
    e.preventDefault();
    onOpen(value);
    setValue('');
  };
  return (
    <Box component="form" onSubmit={submit} sx={{ display: 'flex', gap: 1, alignItems: 'flex-start', maxWidth: 520 }}>
      <TextField
        size="small"
        fullWidth
        autoFocus
        label={t('reports.pickReports.codeLabel')}
        placeholder="PK-…"
        helperText={t('reports.pickReports.codeHint')}
        value={value}
        onChange={(e) => setValue(e.target.value)}
        slotProps={{
          input: {
            startAdornment: (
              <InputAdornment position="start">
                <QrCodeScannerIcon fontSize="small" />
              </InputAdornment>
            ),
          },
          htmlInput: { autoComplete: 'off', spellCheck: false },
        }}
      />
      <Button type="submit" variant="outlined" disabled={!value.trim()}>{t('reports.pickReports.open')}</Button>
    </Box>
  );
}

function PickReportList({ siteId, multiSite, onOpen }: { siteId: number | undefined; multiSite: boolean; onOpen: (code: string) => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [openOnly, setOpenOnly] = useState(true);
  const list = useQuery({
    queryKey: ['pick-reports', siteId ?? null, openOnly],
    queryFn: () => api.pickReports(siteId, openOnly),
  });
  const col = (c: string) => t(`reports.pickReports.columns.${c}`);
  const reports = list.data ?? [];

  return (
    <Stack spacing={1}>
      <Stack direction="row" alignItems="center">
        <Typography variant="subtitle1">{t('reports.pickReports.recent')}</Typography>
        <Box sx={{ flex: 1 }} />
        <FormControlLabel
          control={<Switch size="small" checked={openOnly} onChange={(e) => setOpenOnly(e.target.checked)} />}
          label={t('reports.pickReports.openOnly')}
        />
      </Stack>
      {list.isFetching && <LinearProgress />}
      {list.error && <Alert severity="error">{(list.error as Error).message}</Alert>}
      {list.data && reports.length === 0 && <Alert severity="info">{t('reports.pickReports.empty')}</Alert>}
      {reports.length > 0 && (
        <TableContainer component={Paper} variant="outlined">
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{col('code')}</TableCell>
                <TableCell>{col('created')}</TableCell>
                <TableCell>{col('by')}</TableCell>
                {multiSite && <TableCell>{col('site')}</TableCell>}
                <TableCell align="right">{col('items')}</TableCell>
                <TableCell align="right">{col('checked')}</TableCell>
                <TableCell>{col('status')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {reports.map((r) => (
                <TableRow key={r.id} hover onClick={() => onOpen(r.code)} sx={{ cursor: 'pointer' }}>
                  <TableCell sx={{ fontFamily: 'monospace', whiteSpace: 'nowrap' }}>{r.code}</TableCell>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>{fmt.dateTime(r.createdAt)}</TableCell>
                  <TableCell>{r.createdByName}</TableCell>
                  {multiSite && <TableCell>{r.siteName ?? '—'}</TableCell>}
                  <TableCell align="right">{fmt.number(r.lines)}</TableCell>
                  <TableCell align="right">{t('reports.pickReports.progress', { done: fmt.number(r.verified), total: fmt.number(r.lines) })}</TableCell>
                  <TableCell>
                    <Chip size="small" color={STATUS_COLOR[r.status]} label={t(`reports.pickReports.status.${r.status}`)} />
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}
    </Stack>
  );
}

/** "Section · Pg 3 · Slot 4", skipping what's missing. */
function usePosition() {
  const { t } = useTranslation();
  return (section: string | null, page: number | null, slot: number | null) =>
    [
      section,
      page != null ? t('reports.pickReports.page', { page }) : null,
      slot != null ? t('reports.pickReports.slot', { slot }) : null,
    ]
      .filter(Boolean)
      .join(' · ');
}

function PickReportView({ code, onBack }: { code: string; onBack: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const queryClient = useQueryClient();
  const position = usePosition();
  const query = useQuery({ queryKey: ['pick-report', code], queryFn: () => api.pickReportFind(code), retry: false });
  const report = query.data;
  const [selected, setSelected] = useState<Set<number>>(new Set());
  const [destination, setDestination] = useState<number | null>(null);

  // A different report (or a fresh scan) starts with nothing ticked.
  useEffect(() => setSelected(new Set()), [code]);

  const update = (next: PickReportDto) => {
    queryClient.setQueryData(['pick-report', code], next);
    queryClient.invalidateQueries({ queryKey: ['pick-reports'] });
    queryClient.invalidateQueries({ queryKey: ['report-aging'] });
    setSelected((s) => new Set([...s].filter((id) => next.lines.some((l) => l.id === id && !l.isVerified))));
  };
  const verify = useMutation({
    mutationFn: ({ ids, action }: { ids: number[]; action: PickVerifyAction }) =>
      api.pickReportVerify(report!.id, ids, action, action === 'move' ? (destination ?? undefined) : undefined),
    onSuccess: update,
  });
  const reset = useMutation({ mutationFn: (ids: number[]) => api.pickReportReset(report!.id, ids), onSuccess: update });
  const pdf = useMutation({ mutationFn: (r: PickReportDto) => api.pickReportPdf(r.id, r.code) });
  const busy = verify.isPending || reset.isPending;

  if (query.isLoading) return <LinearProgress />;
  if (query.error || !report)
    return (
      <Stack spacing={1} alignItems="flex-start">
        <Alert severity="warning">{(query.error as Error | null)?.message}</Alert>
        <Button startIcon={<ArrowBackIcon />} onClick={onBack}>{t('reports.pickReports.back')}</Button>
      </Stack>
    );

  const remaining = report.lines.filter((l) => !l.isVerified && l.canWrite);
  const ticked = remaining.filter((l) => selected.has(l.id)).map((l) => l.id);
  const done = report.lines.filter((l) => l.isVerified).length;
  const anyWritable = report.lines.some((l) => l.canWrite);
  const toggle = (id: number) =>
    setSelected((s) => {
      const next = new Set(s);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  const allTicked = remaining.length > 0 && ticked.length === remaining.length;
  const run = (ids: number[], action: PickVerifyAction) => verify.mutate({ ids, action });
  const col = (c: string) => t(`reports.pickReports.columns.${c}`);

  return (
    <Stack spacing={2}>
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} alignItems={{ sm: 'center' }}>
          <Box sx={{ flex: 1, minWidth: 0 }}>
            <Stack direction="row" spacing={1} alignItems="center">
              <Typography variant="h5" sx={{ fontFamily: 'monospace' }}>{report.code}</Typography>
              <Chip size="small" color={STATUS_COLOR[report.status]} label={t(`reports.pickReports.status.${report.status}`)} />
            </Stack>
            <Typography variant="body2" color="text.secondary">
              {t('reports.pickReports.made', { date: fmt.dateTime(report.createdAt), name: report.createdByName })}
              {report.siteName ? ` · ${report.siteName}` : ''}
            </Typography>
            {report.note && <Typography variant="body2" sx={{ fontStyle: 'italic' }}>{report.note}</Typography>}
          </Box>
          <Button startIcon={<DownloadIcon />} disabled={pdf.isPending} onClick={() => pdf.mutate(report)}>
            {t('reports.pickReports.downloadPdf')}
          </Button>
          <Button startIcon={<ArrowBackIcon />} onClick={onBack}>{t('reports.pickReports.back')}</Button>
        </Stack>
        <Box sx={{ mt: 1.5 }}>
          <LinearProgress variant="determinate" value={report.lines.length ? (done / report.lines.length) * 100 : 100} />
          <Typography variant="caption" color="text.secondary">
            {t('reports.pickReports.progress', { done: fmt.number(done), total: fmt.number(report.lines.length) })}
          </Typography>
        </Box>
      </Paper>

      {!anyWritable && <Alert severity="info">{t('reports.pickReports.readOnly')}</Alert>}

      {remaining.length > 0 && (
        <Paper variant="outlined" sx={{ p: 2 }}>
          <Stack spacing={1.5}>
            <Typography variant="body2" color="text.secondary">{t('reports.pickReports.destinationHint')}</Typography>
            <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap alignItems="center">
              <LocationPickerField
                size="small"
                label={t('reports.pickReports.destination')}
                value={destination}
                onChange={setDestination}
                departments={remaining.every((l) => l.category === 'Single') ? SINGLES : undefined}
                clearable
                sx={{ minWidth: 260 }}
              />
              <Button variant="contained" disabled={busy || destination == null || ticked.length === 0} onClick={() => run(ticked, 'move')}>
                {t('reports.pickReports.moveSelected', { count: ticked.length })}
              </Button>
              <Button
                variant="outlined"
                disabled={busy || destination == null}
                onClick={() => run(remaining.map((l) => l.id), 'move')}
              >
                {t('reports.pickReports.moveRemaining', { count: remaining.length })}
              </Button>
              <Box sx={{ flex: 1 }} />
              <Tooltip title={t('reports.pickReports.confirmHint')}>
                <span>
                  <Button disabled={busy || ticked.length === 0} onClick={() => run(ticked, 'confirm')}>
                    {t('reports.pickReports.confirmSelected', { count: ticked.length })}
                  </Button>
                </span>
              </Tooltip>
              <Tooltip title={t('reports.pickReports.skipHint')}>
                <span>
                  <Button color="warning" disabled={busy || ticked.length === 0} onClick={() => run(ticked, 'skip')}>
                    {t('reports.pickReports.skipSelected', { count: ticked.length })}
                  </Button>
                </span>
              </Tooltip>
            </Stack>
          </Stack>
        </Paper>
      )}

      {busy && <LinearProgress />}
      {verify.error && <Alert severity="error">{(verify.error as Error).message}</Alert>}
      {reset.error && <Alert severity="error">{(reset.error as Error).message}</Alert>}
      {pdf.error && <Alert severity="error">{(pdf.error as Error).message}</Alert>}

      <TableContainer component={Paper} variant="outlined">
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell padding="checkbox">
                <Checkbox
                  size="small"
                  disabled={remaining.length === 0}
                  checked={allTicked}
                  indeterminate={ticked.length > 0 && !allTicked}
                  onChange={() => setSelected(allTicked ? new Set() : new Set(remaining.map((l) => l.id)))}
                  inputProps={{ 'aria-label': t('reports.pickReports.selectRemaining') }}
                />
              </TableCell>
              <TableCell>{col('product')}</TableCell>
              <TableCell align="right">{col('qty')}</TableCell>
              <TableCell>{col('from')}</TableCell>
              <TableCell>{col('now')}</TableCell>
              <TableCell>{col('result')}</TableCell>
              <TableCell />
            </TableRow>
          </TableHead>
          <TableBody>
            {report.lines.map((l) => (
              <LineRow
                key={l.id}
                line={l}
                ticked={selected.has(l.id)}
                onToggle={() => toggle(l.id)}
                busy={busy}
                position={position}
                onAction={(action) => run([l.id], action)}
                onUndo={() => reset.mutate([l.id])}
              />
            ))}
          </TableBody>
        </Table>
      </TableContainer>
    </Stack>
  );
}

function LineRow({
  line: l,
  ticked,
  onToggle,
  busy,
  position,
  onAction,
  onUndo,
}: {
  line: PickReportLineDto;
  ticked: boolean;
  onToggle: () => void;
  busy: boolean;
  position: ReturnType<typeof usePosition>;
  onAction: (action: PickVerifyAction) => void;
  onUndo: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const pending = !l.isVerified;
  const details = [
    l.setCode ? (l.collectorNumber ? `${l.setCode.toUpperCase()} #${l.collectorNumber}` : l.setCode.toUpperCase()) : null,
    l.condition,
    l.foil ? t('reports.aging.columns.foil') : null,
    l.category !== 'Single' ? l.category : null,
  ]
    .filter(Boolean)
    .join(' · ');
  const from = position(l.sourceSection, l.sourcePage, l.sourceSlot);
  const place = [l.destinationLocationName, l.destinationSection].filter(Boolean).join(' ▸ ') || t('reports.pickReports.noLocation');
  const stateColor = l.state === 'gone' ? 'warning' : l.state === 'moved' ? 'success' : 'default';

  return (
    <TableRow hover selected={ticked} sx={{ opacity: pending ? 1 : 0.75 }}>
      <TableCell padding="checkbox">
        <Checkbox
          size="small"
          checked={ticked}
          disabled={!pending || !l.canWrite}
          onChange={onToggle}
          inputProps={{ 'aria-label': t('reports.pickReports.selectLine', { name: l.productName }) }}
        />
      </TableCell>
      <TableCell>
        {l.productName}
        {details && (
          <Typography variant="caption" color="text.secondary" display="block">{details}</Typography>
        )}
      </TableCell>
      <TableCell align="right">{fmt.number(l.quantity)}</TableCell>
      <TableCell>
        {l.sourceLocationName ?? t('reports.pickReports.noLocation')}
        {(from || l.sourceSiteName) && (
          <Typography variant="caption" color="text.secondary" display="block">
            {[from, l.sourceSiteName].filter(Boolean).join(' · ')}
          </Typography>
        )}
      </TableCell>
      <TableCell>
        <Chip size="small" variant="outlined" color={stateColor} label={t(`reports.pickReports.state.${l.state}`)} />
        {l.state !== 'gone' && (
          <Typography variant="caption" color="text.secondary" display="block">
            {[l.currentLocationName ?? t('reports.pickReports.noLocation'), l.currentSection].filter(Boolean).join(' ▸ ')}
            {' · '}
            {t('reports.pickReports.copiesNow', { count: l.currentQuantity })}
          </Typography>
        )}
      </TableCell>
      <TableCell>
        {t(`reports.pickReports.outcome.${l.outcome}`, { place })}
        {l.outcome === 'Moved' && l.movedQuantity != null && (
          <Typography variant="caption" color="text.secondary" display="block">
            {t('reports.pickReports.movedCopies', { count: l.movedQuantity })}
          </Typography>
        )}
        {l.verifiedAt && (
          <Typography variant="caption" color="text.secondary" display="block">
            {t('reports.pickReports.verifiedBy', { name: l.verifiedByName ?? '', date: fmt.dateTime(l.verifiedAt) })}
          </Typography>
        )}
      </TableCell>
      <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>
        {l.canWrite && pending && l.state === 'moved' && (
          <Button size="small" disabled={busy} onClick={() => onAction('confirm')}>{t('reports.pickReports.confirm')}</Button>
        )}
        {l.canWrite && pending && l.state === 'gone' && (
          <Button size="small" color="warning" disabled={busy} onClick={() => onAction('skip')}>{t('reports.pickReports.skip')}</Button>
        )}
        {l.canWrite && !pending && l.outcome !== 'Moved' && (
          <Tooltip title={t('reports.pickReports.undoHint')}>
            <Button size="small" disabled={busy} onClick={onUndo}>{t('reports.pickReports.undo')}</Button>
          </Tooltip>
        )}
      </TableCell>
    </TableRow>
  );
}
