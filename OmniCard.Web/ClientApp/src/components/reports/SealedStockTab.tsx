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

const COLS = ['name', 'game', 'set', 'type', 'site', 'copies', 'cost', 'shelfPrice', 'market', 'sold30', 'lastSold'] as const;
const RIGHT = new Set<string>(['copies', 'cost', 'shelfPrice', 'market', 'sold30']);

/** Reports ▸ Sealed stock: sealed products held per site, with what sold there in the last 30 days. */
export function SealedStockTab({ siteId, game, multiSite }: { siteId: number | undefined; game: string | undefined; multiSite: boolean }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const labels = useReportLabels();
  const report = useQuery({
    queryKey: ['report-sealed', siteId ?? null, game ?? null],
    queryFn: () => api.reportSealed(siteId, game),
    placeholderData: keepPreviousData,
  });
  const rows = report.data ?? [];
  const cols = COLS.filter((c) => multiSite || c !== 'site');
  const col = (c: string) => t(`reports.sealed.columns.${c}`);

  const exportCsv = () =>
    downloadCsv(
      'sealed-stock.csv',
      COLS.map(col),
      rows.map((r) => [
        r.name, labels.game(r.game), r.setCode, labels.category(r.category), r.siteName, r.copies, csvMoney(r.cost),
        csvMoney(r.shelfPrice), csvMoney(r.market), r.sold30, r.lastSold?.slice(0, 10),
      ]),
    );

  return (
    <Stack spacing={2}>
      <Stack direction="row" alignItems="center" spacing={2}>
        <Typography variant="body2" color="text.secondary">{t('reports.sealed.help')}</Typography>
        <Box sx={{ flex: 1 }} />
        <Button startIcon={<DownloadIcon />} onClick={exportCsv} disabled={rows.length === 0} sx={{ flexShrink: 0 }}>
          {t('reports.exportCsv')}
        </Button>
      </Stack>
      {report.isFetching && <LinearProgress />}
      {report.error && <Alert severity="error">{(report.error as Error).message}</Alert>}
      {report.data && rows.length === 0 && <Alert severity="info">{t('reports.sealed.empty')}</Alert>}
      {rows.length > 0 && (
        <TableContainer component={Paper} variant="outlined">
          <Table size="small">
            <TableHead>
              <TableRow>
                {cols.map((c) => (
                  <TableCell key={c} align={RIGHT.has(c) ? 'right' : 'left'} sx={{ whiteSpace: 'nowrap' }}>{col(c)}</TableCell>
                ))}
              </TableRow>
            </TableHead>
            <TableBody>
              {rows.map((r) => (
                <TableRow key={`${r.productId}|${r.siteName}`} hover>
                  <TableCell>{r.name}</TableCell>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>{labels.game(r.game)}</TableCell>
                  <TableCell>{r.setCode?.toUpperCase()}</TableCell>
                  <TableCell>{labels.category(r.category)}</TableCell>
                  {multiSite && <TableCell>{r.siteName}</TableCell>}
                  <TableCell align="right" sx={r.copies === 0 ? { color: 'warning.main', fontWeight: 600 } : undefined}>
                    {fmt.number(r.copies)}
                  </TableCell>
                  <TableCell align="right">{fmt.money(r.cost)}</TableCell>
                  <TableCell align="right">{r.shelfPrice === null ? '—' : fmt.money(r.shelfPrice)}</TableCell>
                  <TableCell align="right">{r.market === null ? '—' : fmt.money(r.market)}</TableCell>
                  <TableCell align="right">{fmt.number(r.sold30)}</TableCell>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>{r.lastSold ? fmt.date(r.lastSold) : '—'}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}
    </Stack>
  );
}
