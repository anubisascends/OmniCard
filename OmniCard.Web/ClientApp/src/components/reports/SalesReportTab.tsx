import { useState } from 'react';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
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
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { ReportBreakdown, ReportPeriod, SalesReportRowDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { csvMoney, downloadCsv } from '../../lib/csv';
import { parseDay } from './reportDates';
import { useReportLabels } from './useReportLabels';

type Column = { key: keyof SalesReportRowDto; labelKey: string; kind: 'number' | 'money' | 'percent' };

const COLUMNS: Column[] = [
  { key: 'orders', labelKey: 'orders', kind: 'number' },
  { key: 'items', labelKey: 'items', kind: 'number' },
  { key: 'gross', labelKey: 'gross', kind: 'money' },
  { key: 'discounts', labelKey: 'discounts', kind: 'money' },
  { key: 'returns', labelKey: 'returns', kind: 'money' },
  { key: 'netSales', labelKey: 'netSales', kind: 'money' },
  { key: 'tax', labelKey: 'tax', kind: 'money' },
  { key: 'cost', labelKey: 'cost', kind: 'money' },
  { key: 'margin', labelKey: 'margin', kind: 'money' },
  { key: 'marginPercent', labelKey: 'marginPercent', kind: 'percent' },
  { key: 'giftCardsSold', labelKey: 'giftCards', kind: 'money' },
  { key: 'shipping', labelKey: 'shipping', kind: 'money' },
  { key: 'fees', labelKey: 'fees', kind: 'money' },
  { key: 'shippingCost', labelKey: 'shippingCost', kind: 'money' },
  { key: 'shrinkage', labelKey: 'shrinkage', kind: 'money' },
  { key: 'profit', labelKey: 'profit', kind: 'money' },
];

const PERIODS: ReportPeriod[] = ['day', 'week', 'month', 'total'];

/** Reports ▸ Sales: sales by day/week/month, optionally split by channel, site, game, product type or cashier. */
export function SalesReportTab({ from, to, siteId, multiSite, isPersonal }: {
  from: string;
  to: string;
  siteId: number | undefined;
  multiSite: boolean;
  isPersonal: boolean;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const labels = useReportLabels();
  const [period, setPeriod] = useState<ReportPeriod>('day');
  const [breakdown, setBreakdown] = useState<ReportBreakdown | 'none'>('none');
  const breakdowns: (ReportBreakdown | 'none')[] = [
    'none',
    'channel',
    ...(multiSite ? (['site'] as const) : []),
    'game',
    'category',
    'department',
    ...(isPersonal ? [] : (['cashier'] as const)),
  ];

  const report = useQuery({
    queryKey: ['report-sales', from, to, period, breakdown, siteId ?? null],
    queryFn: () =>
      api.reportSales({ from, to, period, breakdown: breakdown === 'none' ? null : breakdown, siteId: siteId ?? null }),
    placeholderData: keepPreviousData,
    enabled: !!from && !!to,
  });

  // Shrinkage is a store-only feature: OmniCard Personal's profit doesn't count any.
  const columns = isPersonal ? COLUMNS.filter((c) => c.key !== 'shrinkage') : COLUMNS;

  const periodLabel = (p: string | null) => {
    if (!p) return t('reports.sales.total');
    const day = parseDay(p);
    if (period === 'week') return t('reports.sales.weekOf', { date: fmt.date(day) });
    if (period === 'month') return fmt.date(day, { year: 'numeric', month: 'long' });
    return fmt.date(day);
  };
  const keyLabel = (key: string | null) => (breakdown === 'none' ? '' : labels.breakdownKey(breakdown, key));
  const cell = (row: SalesReportRowDto, c: Column) => {
    const v = row[c.key] as number | null;
    if (c.kind === 'money') return fmt.money(v);
    if (c.kind === 'percent') return v === null ? '—' : fmt.percent(v);
    return fmt.number(v);
  };

  const exportCsv = () => {
    if (!report.data) return;
    const header = [
      t('reports.sales.columns.period'),
      ...(breakdown === 'none' ? [] : [t(`reports.sales.breakdowns.${breakdown}`)]),
      ...columns.map((c) => t(`reports.sales.columns.${c.labelKey}`)),
    ];
    const line = (r: SalesReportRowDto, total: boolean) => [
      total ? t('reports.sales.total') : (r.period ?? `${from} – ${to}`),
      ...(breakdown === 'none' ? [] : [total ? '' : keyLabel(r.key)]),
      ...columns.map((c) => {
        const v = r[c.key] as number | null;
        return c.kind === 'money' ? csvMoney(v) : v;
      }),
    ];
    downloadCsv(`sales-${from}-to-${to}.csv`, header, [
      ...report.data.rows.map((r) => line(r, false)),
      line(report.data.totals, true),
    ]);
  };

  const totals = report.data?.totals;
  return (
    <Stack spacing={2}>
      <Stack direction="row" spacing={1.5} flexWrap="wrap" useFlexGap alignItems="center">
        <SelectField size="small" label={t('reports.sales.period')} value={period} onChange={(e) => setPeriod(e.target.value as ReportPeriod)} sx={{ minWidth: 160 }}>
          {PERIODS.map((p) => (
            <MenuItem key={p} value={p}>{t(`reports.sales.periods.${p}`)}</MenuItem>
          ))}
        </SelectField>
        <SelectField size="small" label={t('reports.sales.breakdown')} value={breakdown} onChange={(e) => setBreakdown(e.target.value as ReportBreakdown | 'none')} sx={{ minWidth: 160 }}>
          {breakdowns.map((b) => (
            <MenuItem key={b} value={b}>{t(`reports.sales.breakdowns.${b}`)}</MenuItem>
          ))}
        </SelectField>
        <Box sx={{ flex: 1 }} />
        <Button startIcon={<DownloadIcon />} onClick={exportCsv} disabled={!report.data?.rows.length}>
          {t('reports.exportCsv')}
        </Button>
      </Stack>

      {totals && (
        <Stack direction="row" spacing={1.5} flexWrap="wrap" useFlexGap>
          {[
            { label: t('reports.sales.summary.netSales'), value: fmt.money(totals.netSales) },
            {
              label: t('reports.sales.summary.margin'),
              value: fmt.money(totals.margin),
              sub: totals.marginPercent === null ? undefined : fmt.percent(totals.marginPercent),
            },
            { label: t('reports.sales.summary.tax'), value: fmt.money(totals.tax) },
            { label: t('reports.sales.summary.orders'), value: fmt.number(totals.orders) },
          ].map((s) => (
            <Paper key={s.label} variant="outlined" sx={{ px: 2, py: 1.25, minWidth: 160 }}>
              <Typography variant="overline" color="text.secondary">{s.label}</Typography>
              <Typography variant="h5">
                {s.value}
                {s.sub && (
                  <Typography component="span" variant="body2" color="text.secondary" sx={{ ml: 1 }}>{s.sub}</Typography>
                )}
              </Typography>
            </Paper>
          ))}
        </Stack>
      )}

      {report.isFetching && <LinearProgress />}
      {report.error && <Alert severity="error">{(report.error as Error).message}</Alert>}
      {report.data && report.data.rows.length === 0 && <Alert severity="info">{t('reports.sales.empty')}</Alert>}
      {report.data && report.data.rows.length > 0 && (
        <TableContainer component={Paper} variant="outlined">
          <Table size="small" stickyHeader>
            <TableHead>
              <TableRow>
                <TableCell>{t('reports.sales.columns.period')}</TableCell>
                {breakdown !== 'none' && <TableCell>{t(`reports.sales.breakdowns.${breakdown}`)}</TableCell>}
                {columns.map((c) => (
                  <TableCell key={c.key} align="right" sx={{ whiteSpace: 'nowrap' }}>{t(`reports.sales.columns.${c.labelKey}`)}</TableCell>
                ))}
              </TableRow>
            </TableHead>
            <TableBody>
              {report.data.rows.map((r, i) => (
                <TableRow key={`${r.period}|${r.key}|${i}`} hover>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>{periodLabel(r.period)}</TableCell>
                  {breakdown !== 'none' && <TableCell sx={{ whiteSpace: 'nowrap' }}>{keyLabel(r.key)}</TableCell>}
                  {columns.map((c) => (
                    <TableCell key={c.key} align="right" sx={{ whiteSpace: 'nowrap' }}>{cell(r, c)}</TableCell>
                  ))}
                </TableRow>
              ))}
              <TableRow sx={{ '& td': { fontWeight: 600, borderTop: 2, borderColor: 'divider' } }}>
                <TableCell>{t('reports.sales.total')}</TableCell>
                {breakdown !== 'none' && <TableCell />}
                {columns.map((c) => (
                  <TableCell key={c.key} align="right" sx={{ whiteSpace: 'nowrap' }}>{cell(report.data.totals, c)}</TableCell>
                ))}
              </TableRow>
            </TableBody>
          </Table>
        </TableContainer>
      )}
      <Typography variant="caption" color="text.secondary">{t(isPersonal ? 'reports.sales.helpPersonal' : 'reports.sales.help')}</Typography>
    </Stack>
  );
}
