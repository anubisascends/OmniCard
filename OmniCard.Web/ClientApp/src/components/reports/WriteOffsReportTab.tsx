import { useState } from 'react';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  IconButton,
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
  Tooltip,
  Typography,
} from '@mui/material';
import DownloadIcon from '@mui/icons-material/Download';
import UndoIcon from '@mui/icons-material/Undo';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { WriteOffDto, WriteOffReason } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { VoidWriteOffDialog } from './ShrinkageReportTab';
import { useFormatters } from '../../i18n/format';
import { csvMoney, downloadCsv } from '../../lib/csv';
import { useReportLabels } from './useReportLabels';
import { WRITE_OFF_REASONS } from '../inventory/WriteOffDialog';

// The void action / Voided mark leads, so it never scrolls out of sight on a narrow screen.
const COLS = ['status', 'date', 'reason', 'name', 'game', 'location', 'quantity', 'cost', 'market', 'recipient', 'note', 'site', 'by'] as const;
const RIGHT = new Set<string>(['quantity', 'cost', 'market']);

/** Reports ▸ Write-offs & gifts: copies that left without a sale (by when it happened), at what they cost (the P&L's
 * expense lines) and were worth then, with totals per reason. Voided write-offs are listed, struck through, and never
 * totalled; a write-off made by mistake is voided here (its copies come back). */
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
  const qc = useQueryClient();
  const { can } = usePermissions();
  const [voiding, setVoiding] = useState<WriteOffDto | null>(null);
  const listed = report.data ?? [];
  /** What counts: everything not voided. */
  const rows = listed.filter((w) => !w.voidedAt);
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
      COLS.filter((c) => c !== 'status').map(col),
      rows.map((w) => [
        w.occurredAt.slice(0, 10),
        reason(w.reason),
        w.productName,
        labels.game(w.game),
        w.locationName,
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
      {report.data && listed.length === 0 && <Alert severity="info">{t('reports.writeOffs.empty')}</Alert>}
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
      {listed.length > 0 && (
        <TableContainer component={Paper} variant="outlined">
          <Table size="small">
            <TableHead>
              <TableRow>
                {cols.map((c) => (
                  <TableCell key={c} align={RIGHT.has(c) ? 'right' : 'left'} padding={c === 'status' ? 'checkbox' : 'normal'} sx={{ whiteSpace: 'nowrap' }}>
                    {col(c)}
                  </TableCell>
                ))}
              </TableRow>
            </TableHead>
            <TableBody>
              {listed.map((w) => {
                const struck = w.voidedAt ? { textDecoration: 'line-through', color: 'text.disabled' } : undefined;
                return (
                  <TableRow key={w.id} hover>
                    <TableCell padding="checkbox" sx={{ whiteSpace: 'nowrap', pl: 1 }}>
                      {w.voidedAt ? (
                        <Tooltip
                          title={t('reports.shrinkage.voidedBy', {
                            name: w.voidedByName ?? '',
                            reason: w.voidReason ?? '',
                            date: fmt.dateTime(w.voidedAt),
                          })}
                        >
                          <Chip size="small" label={t('reports.shrinkage.voided')} />
                        </Tooltip>
                      ) : (
                        can('inventory.writeoff') && (
                          <Tooltip title={t('reports.shrinkage.void')}>
                            <IconButton size="small" aria-label={t('reports.shrinkage.void')} onClick={() => setVoiding(w)}>
                              <UndoIcon fontSize="small" />
                            </IconButton>
                          </Tooltip>
                        )
                      )}
                    </TableCell>
                    <TableCell sx={{ whiteSpace: 'nowrap', ...struck }}>
                      <Tooltip title={fmt.dateTime(w.occurredAt)}>
                        <span>{fmt.date(w.occurredAt)}</span>
                      </Tooltip>
                    </TableCell>
                    <TableCell sx={struck}>{reason(w.reason)}</TableCell>
                    <TableCell sx={struck}>{w.productName}</TableCell>
                    <TableCell sx={{ minWidth: 100, ...struck }}>{labels.game(w.game)}</TableCell>
                    <TableCell sx={struck}>{w.locationName ?? '—'}</TableCell>
                    <TableCell align="right" sx={struck}>{w.quantity}</TableCell>
                    <TableCell align="right" sx={struck}>{w.unitCost != null ? fmt.money(w.totalCost) : '—'}</TableCell>
                    <TableCell align="right" sx={struck}>{w.unitMarket != null ? fmt.money(w.totalMarket) : '—'}</TableCell>
                    <TableCell sx={struck}>{w.recipientName}</TableCell>
                    <TableCell sx={struck}>{w.note}</TableCell>
                    {multiSite && <TableCell sx={struck}>{w.siteName}</TableCell>}
                    <TableCell sx={struck}>{w.createdByName}</TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
        </TableContainer>
      )}
      <VoidWriteOffDialog
        writeOff={voiding}
        onClose={() => setVoiding(null)}
        onDone={() => {
          qc.invalidateQueries({ queryKey: ['report-write-offs'] });
          qc.invalidateQueries({ queryKey: ['report-shrinkage'] });
        }}
      />
    </Stack>
  );
}
