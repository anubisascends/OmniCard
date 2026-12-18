import { useState } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link as RouterLink } from 'react-router-dom';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  LinearProgress,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  Tooltip,
  Typography,
} from '@mui/material';
import CheckIcon from '@mui/icons-material/Check';
import DownloadIcon from '@mui/icons-material/Download';
import FactCheckIcon from '@mui/icons-material/FactCheck';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { PickReportDto } from '../../api/types';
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

  // Lots ticked for a pick report (only those still shown count).
  const queryClient = useQueryClient();
  const [selected, setSelected] = useState<Set<number>>(new Set());
  const [made, setMade] = useState<PickReportDto | null>(null);
  const picked = oldest.filter((i) => selected.has(i.lotId)).map((i) => i.lotId);
  const allPicked = oldest.length > 0 && picked.length === oldest.length;
  const toggle = (lotId: number) =>
    setSelected((s) => {
      const next = new Set(s);
      if (next.has(lotId)) next.delete(lotId);
      else next.add(lotId);
      return next;
    });
  const toggleAll = () => setSelected(allPicked ? new Set() : new Set(oldest.map((i) => i.lotId)));
  const generate = useMutation({
    mutationFn: async () => {
      const created = await api.pickReportCreate(picked, siteId);
      setMade(created);
      setSelected(new Set());
      queryClient.invalidateQueries({ queryKey: ['pick-reports'] });
      await api.pickReportPdf(created.id, created.code);
      return created;
    },
  });
  const downloadAgain = useMutation({ mutationFn: (r: PickReportDto) => api.pickReportPdf(r.id, r.code) });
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

          <Stack direction="row" alignItems="center" spacing={1} flexWrap="wrap" useFlexGap>
            <Typography variant="subtitle1">{t('reports.aging.oldest')}</Typography>
            <Box sx={{ flex: 1 }} />
            {picked.length > 0 && (
              <>
                <Typography variant="body2" color="text.secondary">
                  {t('reports.aging.pick.selected', { count: picked.length })}
                </Typography>
                <Button size="small" onClick={() => setSelected(new Set())}>{t('reports.aging.pick.clear')}</Button>
              </>
            )}
            <Tooltip title={t('reports.aging.pick.generateHint')}>
              <span>
                <Button
                  variant="contained"
                  startIcon={<FactCheckIcon />}
                  disabled={picked.length === 0 || generate.isPending}
                  onClick={() => generate.mutate()}
                >
                  {t('reports.aging.pick.generate', { count: picked.length })}
                </Button>
              </span>
            </Tooltip>
            <Button startIcon={<DownloadIcon />} onClick={exportOldest}>{t('reports.exportCsv')}</Button>
          </Stack>
          {generate.isPending && <LinearProgress />}
          {generate.error && <Alert severity="error">{(generate.error as Error).message}</Alert>}
          {downloadAgain.error && <Alert severity="error">{(downloadAgain.error as Error).message}</Alert>}
          {made && (
            <Alert
              severity="success"
              onClose={() => setMade(null)}
              action={
                <Stack direction="row" spacing={1}>
                  <Button color="inherit" size="small" disabled={downloadAgain.isPending} onClick={() => downloadAgain.mutate(made)}>
                    {t('reports.aging.pick.downloadAgain')}
                  </Button>
                  <Button
                    color="inherit"
                    size="small"
                    component={RouterLink}
                    to={`/reports/pick-reports?code=${encodeURIComponent(made.code)}`}
                  >
                    {t('reports.aging.pick.open')}
                  </Button>
                </Stack>
              }
            >
              {t('reports.aging.pick.made', { code: made.code })}
            </Alert>
          )}
          <TableContainer component={Paper} variant="outlined" sx={{ maxHeight: 520 }}>
            <Table size="small" stickyHeader>
              <TableHead>
                <TableRow>
                  <TableCell padding="checkbox">
                    <Checkbox
                      size="small"
                      checked={allPicked}
                      indeterminate={picked.length > 0 && !allPicked}
                      onChange={toggleAll}
                      inputProps={{ 'aria-label': t('reports.aging.pick.selectAll') }}
                    />
                  </TableCell>
                  {oldestCols.map((c) => (
                    <TableCell key={c} align={['days', 'copies', 'unitCost', 'unitMarket'].includes(c) ? 'right' : 'left'} sx={{ whiteSpace: 'nowrap' }}>
                      {ageCols(c)}
                    </TableCell>
                  ))}
                </TableRow>
              </TableHead>
              <TableBody>
                {oldest.map((i) => (
                  <TableRow key={i.lotId} hover selected={selected.has(i.lotId)} onClick={() => toggle(i.lotId)} sx={{ cursor: 'pointer' }}>
                    <TableCell padding="checkbox">
                      <Checkbox
                        size="small"
                        checked={selected.has(i.lotId)}
                        onClick={(e) => e.stopPropagation()}
                        onChange={() => toggle(i.lotId)}
                        inputProps={{ 'aria-label': t('reports.aging.pick.select', { name: i.name }) }}
                      />
                    </TableCell>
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
