import { keepPreviousData, useQuery } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  LinearProgress,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableFooter,
  TableHead,
  TableRow,
  Typography,
} from '@mui/material';
import DownloadIcon from '@mui/icons-material/Download';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { WriteOffReason } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { csvMoney, downloadCsv } from '../../lib/csv';
import { useReportLabels } from './useReportLabels';
import { WRITE_OFF_REASONS } from '../inventory/WriteOffDialog';

const COLS = ['date', 'reason', 'name', 'game', 'quantity', 'cost', 'market', 'recipient', 'note', 'site', 'by'] as const;
const RIGHT = new Set<string>(['quantity', 'cost', 'market']);

/** Reports ▸ Write-offs & gifts: copies that left without a sale, at what they cost (the P&L's expense lines) and
 * were worth then, with totals per reason. */
export function WriteOffsReportTab({
  from,
  to,
  siteId,
  multiSite,
}: {
  from: string;
  to: string;
  siteId: number | undefined;
  multiSite: boolean;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const labels = useReportLabels();
  const report = useQuery({
    queryKey: ['report-write-offs', from, to, siteId ?? null],
    queryFn: () => api.reportWriteOffs(from, to, siteId),
    placeholderData: keepPreviousData,
  });
  const rows = report.data ?? [];
  const cols = COLS.filter((c) => multiSite || c !== 'site');
  const col = (c: string) => t(`reports.writeOffs.columns.${c}`);
  const reason = (r: WriteOffReason) => t(`inventory.writeOff.reasons.${r}`);

  const byReason = WRITE_OFF_REASONS.map((r) => {
    const of = rows.filter((w) => w.reason === r);
    return {
      reason: r,
      copies: of.reduce((n, w) => n + w.quantity, 0),
      cost: of.reduce((n, w) => n + w.totalCost, 0),
      market: of.reduce((n, w) => n + w.totalMarket, 0),
    };
  }).filter((x) => x.copies > 0);
  const totalCost = rows.reduce((n, w) => n + w.totalCost, 0);
  const totalMarket = rows.reduce((n, w) => n + w.totalMarket, 0);

  const exportCsv = () =>
    downloadCsv(
      `write-offs-${from}-to-${to}.csv`,
      COLS.map(col),
      rows.map((w) => [
        w.createdAt.slice(0, 10),
        reason(w.reason),
        w.productName,
        labels.game(w.game),
        w.quantity,
        csvMoney(w.totalCost),
        csvMoney(w.totalMarket),
        w.recipientName,
        w.note,
        w.siteName,
        w.createdByName,
      ]),
    );

  return (
    <Stack spacing={2}>
      <Stack direction="row" alignItems="center" spacing={2}>
        <Typography variant="body2" color="text.secondary">
          {t('reports.writeOffs.help')}
        </Typography>
        <Box sx={{ flex: 1 }} />
        <Button startIcon={<DownloadIcon />} onClick={exportCsv} disabled={rows.length === 0} sx={{ flexShrink: 0 }}>
          {t('reports.exportCsv')}
        </Button>
      </Stack>
      {report.isFetching && <LinearProgress />}
      {report.error && <Alert severity="error">{(report.error as Error).message}</Alert>}
      {report.data && rows.length === 0 && <Alert severity="info">{t('reports.writeOffs.empty')}</Alert>}
      {byReason.length > 0 && (
        <TableContainer component={Paper} variant="outlined" sx={{ maxWidth: 560 }}>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{col('reason')}</TableCell>
                <TableCell align="right">{col('quantity')}</TableCell>
                <TableCell align="right">{col('cost')}</TableCell>
                <TableCell align="right">{col('market')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {byReason.map((x) => (
                <TableRow key={x.reason}>
                  <TableCell>{reason(x.reason)}</TableCell>
                  <TableCell align="right">{fmt.number(x.copies)}</TableCell>
                  <TableCell align="right">{fmt.money(x.cost)}</TableCell>
                  <TableCell align="right">{fmt.money(x.market)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
            <TableFooter>
              <TableRow>
                <TableCell>{t('reports.writeOffs.total')}</TableCell>
                <TableCell align="right">{fmt.number(rows.reduce((n, w) => n + w.quantity, 0))}</TableCell>
                <TableCell align="right">{fmt.money(totalCost)}</TableCell>
                <TableCell align="right">{fmt.money(totalMarket)}</TableCell>
              </TableRow>
            </TableFooter>
          </Table>
        </TableContainer>
      )}
      {rows.length > 0 && (
        <TableContainer component={Paper} variant="outlined">
          <Table size="small">
            <TableHead>
              <TableRow>
                {cols.map((c) => (
                  <TableCell key={c} align={RIGHT.has(c) ? 'right' : 'left'} sx={{ whiteSpace: 'nowrap' }}>
                    {col(c)}
                  </TableCell>
                ))}
              </TableRow>
            </TableHead>
            <TableBody>
              {rows.map((w) => (
                <TableRow key={w.id} hover>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>{fmt.dateTime(w.createdAt)}</TableCell>
                  <TableCell>{reason(w.reason)}</TableCell>
                  <TableCell>{w.productName}</TableCell>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>{labels.game(w.game)}</TableCell>
                  <TableCell align="right">{w.quantity}</TableCell>
                  <TableCell align="right">{w.unitCost != null ? fmt.money(w.totalCost) : '—'}</TableCell>
                  <TableCell align="right">{w.unitMarket != null ? fmt.money(w.totalMarket) : '—'}</TableCell>
                  <TableCell>{w.recipientName}</TableCell>
                  <TableCell>{w.note}</TableCell>
                  {multiSite && <TableCell>{w.siteName}</TableCell>}
                  <TableCell>{w.createdByName}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}
    </Stack>
  );
}
