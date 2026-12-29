import type { ReactNode } from 'react';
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
import PictureAsPdfIcon from '@mui/icons-material/PictureAsPdf';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { SalesTaxAmountsDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';

const AMOUNTS = ['gross', 'discounts', 'taxable', 'exempt', 'refunds', 'taxCollected', 'taxRefunded', 'netTax'] as const;
const TOTAL_ROW = { '& td': { fontWeight: 600, borderTop: 2, borderColor: 'divider' } };

/** Reports ▸ Sales tax: what the store owes for the dates, by site and rate, by department and why sales weren't taxed;
 * marketplace sales, whose tax the marketplace pays, stay apart. */
export function SalesTaxTab({ from, to, siteId, multiSite }: { from: string; to: string; siteId: number | undefined; multiSite: boolean }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const report = useQuery({
    queryKey: ['report-sales-tax', from, to, siteId ?? null],
    queryFn: () => api.salesTaxReport(from, to, siteId),
    placeholderData: keepPreviousData,
  });
  const data = report.data;
  const col = (c: string) => t(`reports.salesTax.columns.${c}`);
  const amount = (a: SalesTaxAmountsDto, c: (typeof AMOUNTS)[number]) =>
    fmt.money(c === 'refunds' ? a.taxableRefunds + a.exemptRefunds : a[c]);
  const amountCells = (a: SalesTaxAmountsDto) => AMOUNTS.map((c) => <TableCell key={c} align="right">{amount(a, c)}</TableCell>);
  const hasSales = !!data && (data.rates.length > 0 || data.marketplaces.length > 0 || data.giftCardsLoaded !== 0);

  return (
    <Stack spacing={2}>
      <Stack direction="row" alignItems="center" spacing={2} flexWrap="wrap" useFlexGap>
        <Typography variant="body2" color="text.secondary" sx={{ flex: 1, minWidth: 240 }}>{t('reports.salesTax.help')}</Typography>
        <Button startIcon={<DownloadIcon />} component="a" href={api.salesTaxFileUrl('csv', from, to, siteId)}>{t('reports.exportCsv')}</Button>
        <Button startIcon={<PictureAsPdfIcon />} component="a" href={api.salesTaxFileUrl('pdf', from, to, siteId)} target="_blank">
          {t('reports.salesTax.exportPdf')}
        </Button>
      </Stack>
      {report.isFetching && <LinearProgress />}
      {report.error && <Alert severity="error">{(report.error as Error).message}</Alert>}
      {data && !hasSales && <Alert severity="info">{t('reports.salesTax.empty')}</Alert>}
      {data && hasSales && (
        <>
          <Stack direction="row" spacing={1.5} flexWrap="wrap" useFlexGap>
            <Tile label={t('reports.salesTax.gross')} value={fmt.money(data.store.gross)} />
            <Tile label={t('reports.salesTax.refunds')} value={fmt.money(data.store.taxableRefunds + data.store.exemptRefunds)} />
            <Tile label={t('reports.salesTax.exempt')} value={fmt.money(data.store.exempt - data.store.exemptRefunds)} />
            <Tile label={t('reports.salesTax.netTaxable')} value={fmt.money(data.store.netTaxable)} />
            <Tile label={t('reports.salesTax.netTax')} value={fmt.money(data.store.netTax)} strong />
          </Stack>

          {data.rates.length > 0 && (
            <Section title={t('reports.salesTax.byRate')} head={[...(multiSite ? [col('site')] : []), col('rate')]} amounts={AMOUNTS.map(col)}>
              {data.rates.map((r) => (
                <TableRow key={`${r.siteId}-${r.rate ?? 'none'}`} hover>
                  {multiSite && <TableCell>{r.siteName}</TableCell>}
                  <TableCell>{r.rate == null ? t('reports.salesTax.untaxed') : fmt.percent(r.rate / 100, 4)}</TableCell>
                  {amountCells(r.amounts)}
                </TableRow>
              ))}
              <TableRow sx={TOTAL_ROW}>
                <TableCell colSpan={multiSite ? 2 : 1}>{t('reports.sales.total')}</TableCell>
                {amountCells(data.store)}
              </TableRow>
            </Section>
          )}

          {data.departments.length > 0 && (
            <Section title={t('reports.salesTax.byDepartment')} head={[col('department')]} amounts={AMOUNTS.map(col)}>
              {data.departments.map((d) => (
                <TableRow key={d.departmentId ?? 'none'} hover>
                  <TableCell>{d.name ?? t('reports.salesTax.noDepartment')}</TableCell>
                  {amountCells(d.amounts)}
                </TableRow>
              ))}
            </Section>
          )}

          {data.exempt.length > 0 && (
            <Section title={t('reports.salesTax.byReason')} head={[col('reason')]} amounts={[col('sales'), col('refunds'), col('net')]}>
              {data.exempt.map((e) => (
                <TableRow key={e.reason} hover>
                  <TableCell>{t(`reports.salesTax.reasons.${e.reason}`)}</TableCell>
                  <TableCell align="right">{fmt.money(e.sales)}</TableCell>
                  <TableCell align="right">{fmt.money(e.refunds)}</TableCell>
                  <TableCell align="right">{fmt.money(e.net)}</TableCell>
                </TableRow>
              ))}
            </Section>
          )}

          {data.marketplaces.length > 0 && (
            <Section
              title={t('reports.salesTax.marketplaces')}
              help={t('reports.salesTax.marketplacesHelp')}
              head={[col('marketplace')]}
              amounts={['orders', 'sales', 'shipping', 'refunds', 'taxRemitted'].map(col)}
            >
              {data.marketplaces.map((m) => (
                <TableRow key={m.channel} hover>
                  <TableCell>{t(`common.channels.${m.channel}`, { defaultValue: m.channel })}</TableCell>
                  <TableCell align="right">{fmt.number(m.orders)}</TableCell>
                  <TableCell align="right">{fmt.money(m.sales)}</TableCell>
                  <TableCell align="right">{fmt.money(m.shipping)}</TableCell>
                  <TableCell align="right">{fmt.money(m.refunds)}</TableCell>
                  <TableCell align="right">{m.taxRemitted == null ? t('reports.salesTax.notReported') : fmt.money(m.taxRemitted)}</TableCell>
                </TableRow>
              ))}
            </Section>
          )}

          {data.giftCardsLoaded !== 0 && (
            <Typography variant="body2" color="text.secondary">
              {t('reports.salesTax.giftCards', { amount: fmt.money(data.giftCardsLoaded) })}
            </Typography>
          )}
        </>
      )}
    </Stack>
  );
}

function Tile({ label, value, strong }: { label: string; value: string; strong?: boolean }) {
  return (
    <Paper variant="outlined" sx={{ px: 2, py: 1, minWidth: 150, ...(strong && { borderColor: 'primary.main' }) }}>
      <Typography variant="caption" color="text.secondary">{label}</Typography>
      <Typography variant="h6" component="div">{value}</Typography>
    </Paper>
  );
}

function Section({ title, help, head, amounts, children }: { title: string; help?: string; head: string[]; amounts: string[]; children: ReactNode }) {
  return (
    <Box>
      <Typography variant="h6" component="h2" gutterBottom>{title}</Typography>
      {help && <Typography variant="body2" color="text.secondary" gutterBottom>{help}</Typography>}
      <TableContainer component={Paper} variant="outlined">
        <Table size="small" aria-label={title}>
          <TableHead>
            <TableRow>
              {head.map((h) => <TableCell key={h}>{h}</TableCell>)}
              {amounts.map((h) => <TableCell key={h} align="right" sx={{ whiteSpace: 'nowrap' }}>{h}</TableCell>)}
            </TableRow>
          </TableHead>
          <TableBody>{children}</TableBody>
        </Table>
      </TableContainer>
    </Box>
  );
}
