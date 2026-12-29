import { useState } from 'react';
import { Link as RouterLink } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Accordion,
  AccordionDetails,
  AccordionSummary,
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  FormControlLabel,
  LinearProgress,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  Typography,
} from '@mui/material';
import DownloadIcon from '@mui/icons-material/Download';
import ExpandMoreIcon from '@mui/icons-material/ExpandMore';
import PictureAsPdfIcon from '@mui/icons-material/PictureAsPdf';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { AccountingExportBatchDto, AccountingFormat, AccountingGranularity, AccountingJournalEntryDto, AccountingJournalQuery } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useUserPreference } from '../../lib/userPreferences';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { parseDay } from './reportDates';

const GRANULARITIES: AccountingGranularity[] = ['Daily', 'Monthly', 'Shift'];
const FORMATS: AccountingFormat[] = ['QuickBooks', 'Xero', 'Generic'];
const DEFAULTS: { granularity: AccountingGranularity; format: AccountingFormat } = { granularity: 'Daily', format: 'QuickBooks' };

/**
 * Reports ▸ Accounting export: the journal for the dates, checked before it leaves (accounts not mapped, registers still
 * open, tabs with money on them, dates exported before), its import file, and the exports made earlier.
 */
export function AccountingExportTab({ from, to, siteId, multiSite }: { from: string; to: string; siteId: number | undefined; multiSite: boolean }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const [pref, setPref] = useUserPreference('reports.accounting', DEFAULTS);
  const [unexportedOnly, setUnexportedOnly] = useState(false);
  const [confirming, setConfirming] = useState(false);

  const query: AccountingJournalQuery = { from, to, siteId, granularity: pref.granularity, format: pref.format, unexportedOnly };
  // No placeholder: the figures of other dates must never sit next to this range's Export button.
  const preview = useQuery({ queryKey: ['accounting-journal', query], queryFn: () => api.accountingJournal(query) });
  const history = useQuery({ queryKey: ['accounting-exports', siteId ?? null], queryFn: () => api.accountingExports(siteId) });
  const data = preview.data;

  const exportFile = useMutation({
    mutationFn: (confirmReExport: boolean) => api.accountingExport({ ...query, confirmReExport }),
    onSettled: () => {
      setConfirming(false);
      // Also after a refusal: someone else may have exported these dates meanwhile.
      qc.invalidateQueries({ queryKey: ['accounting-journal'] });
      qc.invalidateQueries({ queryKey: ['accounting-exports'] });
    },
  });
  const day = (d: string) => fmt.date(parseDay(d));
  const again = !!data && data.overlaps.length > 0 && !unexportedOnly;
  const ready = !!data && data.entries.length > 0 && data.balanced && data.unmapped.length === 0;
  const unmapped = data?.unmapped ?? [];
  const exportLabel = (b: AccountingExportBatchDto) =>
    t('reports.accounting.overlapItem', {
      from: day(b.startDate),
      to: day(b.endDate),
      format: t(`reports.accounting.formats.${b.format}`),
      when: fmt.date(b.exportedAt),
      name: b.exportedByName,
    });

  return (
    <Stack spacing={2}>
      <Stack direction="row" spacing={1.5} alignItems="center" flexWrap="wrap" useFlexGap>
        <SelectField
          size="small"
          label={t('reports.accounting.granularity')}
          value={pref.granularity}
          onChange={(e) => setPref({ ...pref, granularity: e.target.value as AccountingGranularity })}
          sx={{ minWidth: 210 }}
        >
          {GRANULARITIES.map((g) => <MenuItem key={g} value={g}>{t(`reports.accounting.granularities.${g}`)}</MenuItem>)}
        </SelectField>
        <SelectField
          size="small"
          label={t('reports.accounting.format')}
          value={pref.format}
          onChange={(e) => setPref({ ...pref, format: e.target.value as AccountingFormat })}
          sx={{ minWidth: 230 }}
        >
          {FORMATS.map((f) => <MenuItem key={f} value={f}>{t(`reports.accounting.formats.${f}`)}</MenuItem>)}
        </SelectField>
        <FormControlLabel
          control={<Checkbox checked={unexportedOnly} onChange={(e) => setUnexportedOnly(e.target.checked)} />}
          label={t('reports.accounting.unexportedOnly')}
        />
        <Box sx={{ flex: 1 }} />
        {can('settings.edit') && unmapped.length === 0 && (
          <Button component={RouterLink} to="/settings/accounting">{t('reports.accounting.chart')}</Button>
        )}
        <Button startIcon={<PictureAsPdfIcon />} component="a" href={api.accountingJournalPdfUrl(query)} target="_blank" disabled={!data?.entries.length}>
          {t('reports.accounting.journalPdf')}
        </Button>
        <Button
          variant="contained"
          startIcon={<DownloadIcon />}
          disabled={!ready || exportFile.isPending}
          onClick={() => (again ? setConfirming(true) : exportFile.mutate(false))}
        >
          {again ? t('reports.accounting.exportAgain') : t('reports.accounting.export')}
        </Button>
      </Stack>
      <Typography variant="body2" color="text.secondary">{t('reports.accounting.help')}</Typography>

      {preview.isFetching && <LinearProgress />}
      {(preview.error || exportFile.error) && <Alert severity="error">{((exportFile.error ?? preview.error) as Error).message}</Alert>}
      {data && (
        <>
          {unmapped.length > 0 && (
            <Alert
              severity="error"
              action={can('settings.edit') && <Button color="inherit" size="small" sx={{ whiteSpace: 'nowrap' }} component={RouterLink} to="/settings/accounting">{t('reports.accounting.chart')}</Button>}
            >
              {t(pref.format === 'Xero' ? 'reports.accounting.unmappedCode' : 'reports.accounting.unmappedName', { accounts: unmapped.join(', ') })}
            </Alert>
          )}
          {again && <Alert severity="warning">{t('reports.accounting.overlap', { exports: data.overlaps.map(exportLabel).join('; ') })}</Alert>}
          {data.openShifts.length > 0 && (
            <Alert severity="warning">
              {t('reports.accounting.openShifts', {
                count: data.openShifts.length,
                shifts: data.openShifts
                  .map((s) => t('reports.accounting.openShift', { site: s.siteName, opened: fmt.dateTime(s.openedAt), name: s.openedByName }))
                  .join(', '),
              })}
            </Alert>
          )}
          {data.includesToday && <Alert severity="warning">{t('reports.accounting.includesToday')}</Alert>}
          {data.partialOrders > 0 && (
            <Alert severity="info">{t('reports.accounting.partial', { count: data.partialOrders, amount: fmt.money(data.partialPayments) })}</Alert>
          )}
          {data.skippedDays > 0 && data.entries.length > 0 && (
            <Alert severity="info">{t('reports.accounting.skipped', { count: data.skippedDays })}</Alert>
          )}
          {data.entries.length === 0 ? (
            <Alert severity="info">{data.skippedDays > 0 ? t('reports.accounting.allExported') : t('reports.accounting.empty')}</Alert>
          ) : (
            <>
              <Stack direction="row" spacing={2} alignItems="center" flexWrap="wrap" useFlexGap data-testid="journal-totals">
                <Typography>{t('reports.accounting.debits')}: <strong>{fmt.money(data.totalDebits)}</strong></Typography>
                <Typography>{t('reports.accounting.credits')}: <strong>{fmt.money(data.totalCredits)}</strong></Typography>
                <Chip
                  size="small"
                  color={data.balanced ? 'success' : 'error'}
                  label={data.balanced ? t('reports.accounting.balanced') : t('reports.accounting.unbalanced')}
                />
                <Typography variant="body2" color="text.secondary">
                  {t('reports.accounting.rows', { count: data.rowCount, formatted: fmt.number(data.rowCount) })}
                </Typography>
              </Stack>
              <Box>
                {data.entries.map((e, i) => <Entry key={e.number} entry={e} open={i === 0} />)}
              </Box>
            </>
          )}
        </>
      )}

      <Box>
        <Typography variant="h6" component="h2" gutterBottom>{t('reports.accounting.history')}</Typography>
        {history.error && <Alert severity="error">{(history.error as Error).message}</Alert>}
        {history.data?.length === 0 && <Typography color="text.secondary">{t('reports.accounting.historyEmpty')}</Typography>}
        {!!history.data?.length && (
          <TableContainer component={Paper} variant="outlined">
            <Table size="small" aria-label={t('reports.accounting.history')}>
              <TableHead>
                <TableRow>
                  {['exported', 'dates', 'format', ...(multiSite ? ['sites'] : [])].map((c) => <TableCell key={c}>{t(`reports.accounting.columns.${c}`)}</TableCell>)}
                  <TableCell align="right">{t('reports.accounting.columns.total')}</TableCell>
                  <TableCell>{t('reports.accounting.columns.by')}</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {history.data.map((b) => (
                  <TableRow key={b.id} hover>
                    <TableCell>{fmt.dateTime(b.exportedAt)}</TableCell>
                    <TableCell>
                      {day(b.startDate)} – {day(b.endDate)}
                      {b.isReExport && <Chip size="small" label={t('reports.accounting.reExport')} sx={{ ml: 1 }} />}
                    </TableCell>
                    <TableCell>{t(`reports.accounting.formats.${b.format}`)}</TableCell>
                    {multiSite && <TableCell>{b.sites ? b.sites.join(', ') : t('reports.accounting.allSites')}</TableCell>}
                    <TableCell align="right">{fmt.money(b.totalDebits)}</TableCell>
                    <TableCell>{b.exportedByName}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </TableContainer>
        )}
      </Box>

      <Dialog open={confirming} onClose={() => setConfirming(false)}>
        <DialogTitle>{t('reports.accounting.confirmTitle')}</DialogTitle>
        <DialogContent>
          <DialogContentText>{t('reports.accounting.confirmBody')}</DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirming(false)}>{t('common.actions.cancel')}</Button>
          <Button variant="contained" color="warning" disabled={exportFile.isPending} onClick={() => exportFile.mutate(true)}>
            {t('reports.accounting.exportAgain')}
          </Button>
        </DialogActions>
      </Dialog>
    </Stack>
  );
}

function Entry({ entry, open }: { entry: AccountingJournalEntryDto; open: boolean }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const day = (d: string) => fmt.date(parseDay(d));
  const col = (c: string) => t(`reports.accounting.columns.${c}`);
  return (
    <Accordion variant="outlined" disableGutters defaultExpanded={open} slotProps={{ transition: { unmountOnExit: true } }}>
      <AccordionSummary expandIcon={<ExpandMoreIcon />}>
        <Stack direction="row" spacing={1.5} alignItems="center" sx={{ width: '100%', pr: 1 }} flexWrap="wrap" useFlexGap>
          <Typography sx={{ fontWeight: 600 }}>
            {entry.from === entry.date
              ? t('reports.accounting.entry', { number: entry.number, date: day(entry.date) })
              : t('reports.accounting.entryRange', { number: entry.number, from: day(entry.from), to: day(entry.date) })}
          </Typography>
          {entry.shiftId != null && <Chip size="small" label={t('reports.accounting.shift', { id: entry.shiftId })} />}
          <Box sx={{ flex: 1 }} />
          <Typography>{fmt.money(entry.debits)}</Typography>
        </Stack>
      </AccordionSummary>
      <AccordionDetails sx={{ p: 0 }}>
        <TableContainer>
          <Table size="small" aria-label={entry.number}>
            <TableHead>
              <TableRow>
                <TableCell>{col('code')}</TableCell>
                <TableCell>{col('account')}</TableCell>
                <TableCell>{col('department')}</TableCell>
                <TableCell align="right">{col('debit')}</TableCell>
                <TableCell align="right">{col('credit')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {entry.lines.map((l) => (
                <TableRow key={`${l.account}-${l.department ?? ''}`} hover>
                  <TableCell>{l.accountCode}</TableCell>
                  <TableCell>{l.accountName}</TableCell>
                  <TableCell>{l.department}</TableCell>
                  <TableCell align="right">{l.debit ? fmt.money(l.debit) : ''}</TableCell>
                  <TableCell align="right">{l.credit ? fmt.money(l.credit) : ''}</TableCell>
                </TableRow>
              ))}
              <TableRow sx={{ '& td': { fontWeight: 600 } }}>
                <TableCell />
                <TableCell colSpan={2}>{t('reports.sales.total')}</TableCell>
                <TableCell align="right">{fmt.money(entry.debits)}</TableCell>
                <TableCell align="right">{fmt.money(entry.credits)}</TableCell>
              </TableRow>
            </TableBody>
          </Table>
        </TableContainer>
      </AccordionDetails>
    </Accordion>
  );
}
