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
  TableHead,
  TableRow,
  Typography,
} from '@mui/material';
import DownloadIcon from '@mui/icons-material/Download';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import { useFormatters } from '../../i18n/format';
import { csvMoney, downloadCsv } from '../../lib/csv';
import { useReportLabels } from './useReportLabels';

/** Reports ▸ Payments: money taken and given back by each kind of payment in the dates. */
export function PaymentsReportTab({ from, to, siteId }: { from: string; to: string; siteId: number | undefined }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const labels = useReportLabels();
  const report = useQuery({
    queryKey: ['report-sales', from, to, 'total', 'none', siteId ?? null],
    queryFn: () => api.reportSales({ from, to, period: 'total', breakdown: null, siteId: siteId ?? null }),
    placeholderData: keepPreviousData,
    enabled: !!from && !!to,
  });
  const tenders = report.data?.tenders ?? [];
  const sum = (f: (r: (typeof tenders)[number]) => number) => tenders.reduce((s, r) => s + f(r), 0);
  const cols = ['tender', 'payments', 'taken', 'refunded', 'net'] as const;

  const exportCsv = () =>
    downloadCsv(
      `payments-${from}-to-${to}.csv`,
      cols.map((c) => t(`reports.payments.columns.${c}`)),
      tenders.map((r) => [labels.tender(r.tender), r.payments, csvMoney(r.taken), csvMoney(r.refunded), csvMoney(r.net)]),
    );

  return (
    <Stack spacing={2}>
      <Stack direction="row" alignItems="center">
        <Typography variant="body2" color="text.secondary">{t('reports.payments.help')}</Typography>
        <Box sx={{ flex: 1 }} />
        <Button startIcon={<DownloadIcon />} onClick={exportCsv} disabled={tenders.length === 0}>
          {t('reports.exportCsv')}
        </Button>
      </Stack>
      {report.isFetching && <LinearProgress />}
      {report.error && <Alert severity="error">{(report.error as Error).message}</Alert>}
      {report.data && tenders.length === 0 && <Alert severity="info">{t('reports.payments.empty')}</Alert>}
      {tenders.length > 0 && (
        <TableContainer component={Paper} variant="outlined" sx={{ maxWidth: 720 }}>
          <Table size="small">
            <TableHead>
              <TableRow>
                {cols.map((c) => (
                  <TableCell key={c} align={c === 'tender' ? 'left' : 'right'}>{t(`reports.payments.columns.${c}`)}</TableCell>
                ))}
              </TableRow>
            </TableHead>
            <TableBody>
              {tenders.map((r) => (
                <TableRow key={r.tender} hover>
                  <TableCell>{labels.tender(r.tender)}</TableCell>
                  <TableCell align="right">{fmt.number(r.payments)}</TableCell>
                  <TableCell align="right">{fmt.money(r.taken)}</TableCell>
                  <TableCell align="right">{fmt.money(r.refunded)}</TableCell>
                  <TableCell align="right">{fmt.money(r.net)}</TableCell>
                </TableRow>
              ))}
              <TableRow sx={{ '& td': { fontWeight: 600, borderTop: 2, borderColor: 'divider' } }}>
                <TableCell>{t('reports.sales.total')}</TableCell>
                <TableCell align="right">{fmt.number(sum((r) => r.payments))}</TableCell>
                <TableCell align="right">{fmt.money(sum((r) => r.taken))}</TableCell>
                <TableCell align="right">{fmt.money(sum((r) => r.refunded))}</TableCell>
                <TableCell align="right">{fmt.money(sum((r) => r.net))}</TableCell>
              </TableRow>
            </TableBody>
          </Table>
        </TableContainer>
      )}
    </Stack>
  );
}
