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
import CheckIcon from '@mui/icons-material/Check';
import DownloadIcon from '@mui/icons-material/Download';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import { useFormatters } from '../../i18n/format';
import { csvMoney, downloadCsv } from '../../lib/csv';
import { useReportLabels } from './useReportLabels';

const BUCKETS = [0, 1, 2, 3, 4];

/** Reports ▸ Stock aging: unlisted copies by how long ago they came in (the game picked in the top bar). */
export function AgingReportTab({ siteId, game }: { siteId: number | undefined; game: string | undefined }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const labels = useReportLabels();
  const report = useQuery({
    queryKey: ['report-aging', siteId ?? null, game ?? null],
    queryFn: () => api.reportAging(siteId, game, 200),
    placeholderData: keepPreviousData,
  });
  const rows = report.data?.rows ?? [];
  const oldest = report.data?.oldest ?? [];
  const games = [...new Set(rows.map((r) => r.game))];
  const at = (g: string | null, b: number) => {
    const match = rows.filter((r) => (g === null || r.game === g) && r.bucket === b);
    return {
      copies: match.reduce((s, r) => s + r.copies, 0),
      cost: match.reduce((s, r) => s + r.cost, 0),
      market: match.reduce((s, r) => s + r.market, 0),
    };
  };
  const ageCols = (c: string) => t(`reports.aging.columns.${c}`);

  const exportByAge = () =>
    downloadCsv(
      'stock-aging.csv',
      [ageCols('game'), ageCols('age'), ageCols('copies'), ageCols('cost'), ageCols('market')],
      rows.map((r) => [labels.game(r.game), t(`reports.aging.buckets.${r.bucket}`), r.copies, csvMoney(r.cost), csvMoney(r.market)]),
    );
  const oldestCols = ['name', 'game', 'set', 'number', 'condition', 'foil', 'location', 'site', 'acquired', 'days', 'copies', 'unitCost', 'unitMarket'];
  const exportOldest = () =>
    downloadCsv(
      'oldest-unlisted.csv',
      oldestCols.map(ageCols),
      oldest.map((i) => [
        i.name, labels.game(i.game), i.setCode, i.number, i.condition, i.foil ? 'Y' : '', i.location, i.siteName,
        i.acquired.slice(0, 10), i.days, i.copies, csvMoney(i.unitCost), csvMoney(i.unitMarket),
      ]),
    );

  const cell = (g: string | null, b: number) => {
    const v = at(g, b);
    return (
      <TableCell key={b} align="right" sx={{ whiteSpace: 'nowrap' }}>
        {v.copies === 0 ? (
          '—'
        ) : (
          <>
            {fmt.number(v.copies)}
            <Typography variant="caption" color="text.secondary" display="block">
              {fmt.money(v.cost)} · {fmt.money(v.market)}
            </Typography>
          </>
        )}
      </TableCell>
    );
  };

  return (
    <Stack spacing={2}>
      <Typography variant="body2" color="text.secondary">{t('reports.aging.help')}</Typography>
      {report.isFetching && <LinearProgress />}
      {report.error && <Alert severity="error">{(report.error as Error).message}</Alert>}
      {report.data && rows.length === 0 && <Alert severity="info">{t('reports.aging.empty')}</Alert>}
      {rows.length > 0 && (
        <>
          <Stack direction="row" alignItems="center">
            <Typography variant="subtitle1">{t('reports.aging.byAge')}</Typography>
            <Box sx={{ flex: 1 }} />
            <Button startIcon={<DownloadIcon />} onClick={exportByAge}>{t('reports.exportCsv')}</Button>
          </Stack>
          <TableContainer component={Paper} variant="outlined">
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell>{ageCols('game')}</TableCell>
                  {BUCKETS.map((b) => (
                    <TableCell key={b} align="right" sx={{ whiteSpace: 'nowrap' }}>{t(`reports.aging.buckets.${b}`)}</TableCell>
                  ))}
                </TableRow>
              </TableHead>
              <TableBody>
                {games.map((g) => (
                  <TableRow key={g} hover>
                    <TableCell>{labels.game(g)}</TableCell>
                    {BUCKETS.map((b) => cell(g, b))}
                  </TableRow>
                ))}
                {games.length > 1 && (
                  <TableRow sx={{ '& td': { fontWeight: 600, borderTop: 2, borderColor: 'divider' } }}>
                    <TableCell>{t('reports.sales.total')}</TableCell>
                    {BUCKETS.map((b) => cell(null, b))}
                  </TableRow>
                )}
              </TableBody>
            </Table>
          </TableContainer>
          <Typography variant="caption" color="text.secondary">
            {ageCols('copies')} · {ageCols('cost')} · {ageCols('market')}
          </Typography>

          <Stack direction="row" alignItems="center">
            <Typography variant="subtitle1">{t('reports.aging.oldest')}</Typography>
            <Box sx={{ flex: 1 }} />
            <Button startIcon={<DownloadIcon />} onClick={exportOldest}>{t('reports.exportCsv')}</Button>
          </Stack>
          <TableContainer component={Paper} variant="outlined" sx={{ maxHeight: 520 }}>
            <Table size="small" stickyHeader>
              <TableHead>
                <TableRow>
                  {oldestCols.map((c) => (
                    <TableCell key={c} align={['days', 'copies', 'unitCost', 'unitMarket'].includes(c) ? 'right' : 'left'} sx={{ whiteSpace: 'nowrap' }}>
                      {ageCols(c)}
                    </TableCell>
                  ))}
                </TableRow>
              </TableHead>
              <TableBody>
                {oldest.map((i) => (
                  <TableRow key={i.lotId} hover>
                    <TableCell>{i.name}</TableCell>
                    <TableCell sx={{ whiteSpace: 'nowrap' }}>{labels.game(i.game)}</TableCell>
                    <TableCell>{i.setCode?.toUpperCase()}</TableCell>
                    <TableCell>{i.number}</TableCell>
                    <TableCell>{i.condition}</TableCell>
                    <TableCell>{i.foil ? <CheckIcon fontSize="small" /> : null}</TableCell>
                    <TableCell>{i.location}</TableCell>
                    <TableCell>{i.siteName}</TableCell>
                    <TableCell sx={{ whiteSpace: 'nowrap' }}>{fmt.date(i.acquired)}</TableCell>
                    <TableCell align="right">{fmt.number(i.days)}</TableCell>
                    <TableCell align="right">{fmt.number(i.copies)}</TableCell>
                    <TableCell align="right">{i.unitCost === null ? '—' : fmt.money(i.unitCost)}</TableCell>
                    <TableCell align="right">{i.unitMarket === null ? '—' : fmt.money(i.unitMarket)}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </TableContainer>
        </>
      )}
    </Stack>
  );
}
