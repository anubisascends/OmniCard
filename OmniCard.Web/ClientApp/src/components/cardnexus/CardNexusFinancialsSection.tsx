import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link as RouterLink } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Checkbox,
  Chip,
  FormControlLabel,
  LinearProgress,
  Link,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TablePagination,
  TableRow,
  TextField,
  Typography,
} from '@mui/material';
import SyncIcon from '@mui/icons-material/Sync';
import { api } from '../../api/client';
import type { CardNexusFinanceAccountDto, CardNexusStatementDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useSite } from '../../context/SiteContext';
import { DEFAULT_CURRENCY, useFormatters } from '../../i18n/format';
import { Figure } from '../Figure';
import { SelectField } from '../SelectField';

const PERIODS = ['last_7_days', 'last_30_days', 'last_90_days', 'this_month', 'last_month', 'this_year', 'last_year', 'custom'];
const PAGE = 25;

/** Sales ▸ CardNexus financials: the balance, the totals of a period, the monthly statements and what each order brought in. */
export function CardNexusFinancialsSection() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const { siteId } = useSite();
  const key = ['cardnexus-financials', siteId ?? null];
  const accounts = useQuery({ queryKey: key, queryFn: () => api.cardNexusFinancials(siteId) });
  const sync = useMutation({
    mutationFn: () => api.cardNexusFinancialsSync(siteId),
    onSuccess: (data) => {
      qc.setQueryData(key, data);
      qc.invalidateQueries({ queryKey: ['cardnexus-report'] });
    },
  });

  if (accounts.isError) return <Alert severity="error">{(accounts.error as Error).message}</Alert>;
  if (!accounts.data) return <LinearProgress />;
  return (
    <Stack spacing={2} data-testid="cardnexus-financials">
      {accounts.data.length === 0 ? (
        <Alert severity="info">
          {t('sales.cardNexus.notConnected')}{' '}
          <Link component={RouterLink} to="/settings/cardnexus">
            {t('sales.cardNexus.connect')}
          </Link>
        </Alert>
      ) : (
        <div>
          <Button variant="outlined" startIcon={<SyncIcon />} disabled={sync.isPending} onClick={() => sync.mutate()}>
            {t('sales.cardNexusMoney.refresh')}
          </Button>
        </div>
      )}
      {sync.error && <Alert severity="error">{(sync.error as Error).message}</Alert>}
      {accounts.data.map((a) => (
        <AccountMoney key={a.settingsId} account={a} />
      ))}
      <OrderMoney siteId={siteId} />
    </Stack>
  );
}

function AccountMoney({ account: a }: { account: CardNexusFinanceAccountDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const money = (v: number) => fmt.money(v, a.currency ?? undefined);
  return (
    <Paper variant="outlined" sx={{ p: 2 }} data-testid="cardnexus-money-account">
      <Stack spacing={2}>
        <div>
          <Typography variant="subtitle1">
            {[a.siteName ?? t('sales.cardNexus.storeAccount'), a.seller, a.currency].filter(Boolean).join(' · ')}
          </Typography>
          <Typography variant="body2" color="text.secondary">
            {a.lastSyncAt ? t('sales.cardNexusMoney.readAt', { at: fmt.dateTime(a.lastSyncAt) }) : t('sales.cardNexusMoney.neverRead')}
          </Typography>
        </div>
        {a.missingScopes.length > 0 && (
          <Alert severity="warning">{t('sales.cardNexusMoney.missingScopes', { scopes: a.missingScopes.join(', ') })}</Alert>
        )}
        {a.lastError && <Alert severity="error">{t('sales.cardNexusMoney.readFailed', { error: a.lastError })}</Alert>}
        {a.currency && a.currency !== DEFAULT_CURRENCY && (
          <Alert severity="info">{t('sales.cardNexusMoney.otherCurrency', { currency: a.currency, own: DEFAULT_CURRENCY })}</Alert>
        )}
        <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap>
          <Figure
            label={t('sales.cardNexusMoney.available')}
            value={a.available == null ? '—' : money(a.available)}
            hint={a.balanceAt ? t('sales.cardNexusMoney.balanceAt', { at: fmt.dateTime(a.balanceAt) }) : undefined}
          />
          <Figure label={t('sales.cardNexusMoney.pending')} value={a.pending == null ? '—' : money(a.pending)} />
          {a.underWay && (
            <>
              <Figure label={t('sales.cardNexusMoney.pendingFunds')} value={money(a.underWay.pendingFunds)} hint={t('sales.cardNexusMoney.pendingFundsHint')} />
              <Figure
                label={t('sales.cardNexusMoney.toShip')}
                value={money(a.underWay.awaitingShipmentValue)}
                hint={t('sales.cardNexusMoney.orders', { count: a.underWay.awaitingShipment })}
              />
              <Figure
                label={t('sales.cardNexusMoney.onTheWay')}
                value={money(a.underWay.shippedValue)}
                hint={t('sales.cardNexusMoney.orders', { count: a.underWay.shipped })}
              />
            </>
          )}
        </Stack>
        <PeriodTotals settingsId={a.settingsId} />
        <Statements statements={a.statements} />
      </Stack>
    </Paper>
  );
}

function PeriodTotals({ settingsId }: { settingsId: number }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [period, setPeriod] = useState('last_30_days');
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const custom = period === 'custom';
  const report = useQuery({
    queryKey: ['cardnexus-report', settingsId, period, custom && from, custom && to],
    queryFn: () => api.cardNexusReport(settingsId, period, custom ? { from, to } : null),
    enabled: !custom || (!!from && !!to && from <= to),
    retry: false,
    staleTime: 60_000,
  });
  const r = report.data;
  const day = (d: string) => fmt.date(`${d}T00:00:00`);
  const dates = { inputLabel: { shrink: true } };
  return (
    <Stack spacing={1.5} data-testid="cardnexus-period">
      <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap alignItems="center">
        <SelectField size="small" label={t('sales.cardNexusMoney.period')} value={period} onChange={(e) => setPeriod(e.target.value)} sx={{ minWidth: 180 }}>
          {PERIODS.map((p) => (
            <MenuItem key={p} value={p}>
              {t(`sales.cardNexusMoney.periods.${p}`)}
            </MenuItem>
          ))}
        </SelectField>
        {custom && (
          <>
            <TextField size="small" type="date" label={t('sales.cardNexusMoney.from')} value={from} onChange={(e) => setFrom(e.target.value)} slotProps={dates} />
            <TextField size="small" type="date" label={t('sales.cardNexusMoney.to')} value={to} onChange={(e) => setTo(e.target.value)} slotProps={dates} />
          </>
        )}
        {r && (
          <Typography variant="body2" color="text.secondary">
            {t('sales.cardNexusMoney.periodOf', { from: day(r.from), to: day(r.to) })}
          </Typography>
        )}
      </Stack>
      {report.isFetching && <LinearProgress />}
      {report.isError && <Alert severity="warning">{(report.error as Error).message}</Alert>}
      {r && (
        <>
          <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap>
            <Figure
              label={t('sales.cardNexusMoney.totalSales')}
              value={fmt.money(r.revenue, r.currency)}
              hint={t('sales.cardNexusMoney.totalSalesHint', { items: fmt.money(r.itemSales, r.currency), shipping: fmt.money(r.shipping, r.currency) })}
            />
            <Figure label={t('sales.cardNexusMoney.fees')} value={fmt.money(r.sellerFees, r.currency)} />
            <Figure label={t('sales.cardNexusMoney.refunded')} value={fmt.money(r.refunded, r.currency)} />
            <Figure label={t('sales.cardNexusMoney.net')} value={fmt.money(r.net, r.currency)} hint={t('sales.cardNexusMoney.orders', { count: r.orders })} />
          </Stack>
          {r.otherCurrencyOrders > 0 && <Alert severity="info">{t('sales.cardNexusMoney.leftOut', { count: r.otherCurrencyOrders })}</Alert>}
        </>
      )}
    </Stack>
  );
}

function Statements({ statements }: { statements: CardNexusStatementDto[] }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const load = useMutation({ mutationFn: ({ id, format }: { id: number; format: 'invoice' | 'csv' }) => api.cardNexusStatement(id, format) });
  if (statements.length === 0)
    return (
      <Typography variant="body2" color="text.secondary">
        {t('sales.cardNexusMoney.noStatements')}
      </Typography>
    );
  return (
    <div>
      <Typography variant="subtitle2">{t('sales.cardNexusMoney.statements')}</Typography>
      <Typography variant="body2" color="text.secondary">
        {t('sales.cardNexusMoney.statementsHelp')}
      </Typography>
      {load.error && <Alert severity="error">{(load.error as Error).message}</Alert>}
      <TableContainer>
        <Table size="small" aria-label={t('sales.cardNexusMoney.statements')}>
          <TableHead>
            <TableRow>
              <TableCell>{t('sales.cardNexusMoney.month')}</TableCell>
              <TableCell>{t('sales.cardNexusMoney.status')}</TableCell>
              <TableCell align="right">{t('sales.cardNexusMoney.ordersColumn')}</TableCell>
              <TableCell align="right">{t('sales.cardNexusMoney.fees')}</TableCell>
              <TableCell align="right">{t('sales.cardNexusMoney.feesHere')}</TableCell>
              <TableCell />
            </TableRow>
          </TableHead>
          <TableBody>
            {statements.map((s) => {
              const month = fmt.date(new Date(s.year, s.month - 1, 1), { year: 'numeric', month: 'long' });
              return (
                <TableRow key={s.id} hover>
                  <TableCell>{month}</TableCell>
                  <TableCell>
                    <Chip
                      size="small"
                      color={s.status === 'completed' ? 'success' : s.status === 'failed' ? 'error' : 'default'}
                      label={t(`sales.cardNexusMoney.statementStatus.${s.status}`, { defaultValue: s.status })}
                    />
                  </TableCell>
                  <TableCell align="right">{fmt.number(s.orderCount)}</TableCell>
                  <TableCell align="right">{fmt.money(s.sellerFees, s.currency)}</TableCell>
                  <TableCell align="right">{s.omniCardFees == null ? '—' : fmt.money(s.omniCardFees, s.currency)}</TableCell>
                  <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>
                    {(['invoice', 'csv'] as const)
                      .filter((f) => s.status === 'completed' && (f === 'csv' ? s.hasCsv : s.hasInvoice))
                      .map((format) => (
                        <Button
                          key={format}
                          size="small"
                          disabled={load.isPending}
                          aria-label={t(`sales.cardNexusMoney.download.${format}Of`, { month })}
                          onClick={() => load.mutate({ id: s.id, format })}
                        >
                          {t(`sales.cardNexusMoney.download.${format}`)}
                        </Button>
                      ))}
                  </TableCell>
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      </TableContainer>
    </div>
  );
}

/** What each order brought in. */
function OrderMoney({ siteId }: { siteId?: number }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { can } = usePermissions();
  const [page, setPage] = useState(0);
  const [unpaidOnly, setUnpaidOnly] = useState(false);
  const orders = useQuery({
    queryKey: ['cardnexus-order-money', siteId ?? null, unpaidOnly, page],
    queryFn: () => api.cardNexusOrderMoney({ siteId, unpaidOnly, skip: page * PAGE, take: PAGE }),
    placeholderData: (old) => old,
  });
  if (orders.isError) return <Alert severity="error">{(orders.error as Error).message}</Alert>;
  if (!orders.data) return <LinearProgress />;
  const { items, total } = orders.data;
  return (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Stack direction="row" alignItems="center" justifyContent="space-between" flexWrap="wrap" useFlexGap>
        <Typography variant="subtitle1">{t('sales.cardNexusMoney.perOrder')}</Typography>
        <FormControlLabel
          control={
            <Checkbox
              size="small"
              checked={unpaidOnly}
              onChange={(_, on) => {
                setUnpaidOnly(on);
                setPage(0);
              }}
            />
          }
          label={t('sales.cardNexusMoney.unpaidOnly')}
        />
      </Stack>
      {items.length === 0 ? (
        <Typography variant="body2" color="text.secondary">
          {t('sales.cardNexusMoney.noOrders')}
        </Typography>
      ) : (
        <TableContainer>
          <Table size="small" aria-label={t('sales.cardNexusMoney.perOrder')}>
            <TableHead>
              <TableRow>
                <TableCell>{t('sales.cardNexusMoney.order')}</TableCell>
                <TableCell>{t('sales.cardNexusMoney.date')}</TableCell>
                <TableCell align="right">{t('sales.cardNexusMoney.items')}</TableCell>
                <TableCell align="right">{t('sales.cardNexusMoney.shipping')}</TableCell>
                <TableCell align="right">{t('sales.cardNexusMoney.fee')}</TableCell>
                <TableCell align="right">{t('sales.cardNexusMoney.refunded')}</TableCell>
                <TableCell align="right">{t('sales.cardNexusMoney.net')}</TableCell>
                <TableCell align="right">{t('sales.cardNexusMoney.cost')}</TableCell>
                <TableCell>{t('sales.cardNexusMoney.paidOut')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {items.map((o) => (
                <TableRow key={o.orderNumber} hover>
                  <TableCell>
                    {o.orderId && can('sales.orders.view') ? (
                      <Link component={RouterLink} to={`/sales/orders?order=${o.orderId}`}>
                        {o.orderNumber}
                      </Link>
                    ) : (
                      o.orderNumber
                    )}
                  </TableCell>
                  <TableCell>{fmt.date(o.placedAt)}</TableCell>
                  <TableCell align="right">{fmt.money(o.items, o.currency)}</TableCell>
                  <TableCell align="right">{fmt.money(o.shipping, o.currency)}</TableCell>
                  <TableCell align="right">{fmt.money(o.fee, o.currency)}</TableCell>
                  <TableCell align="right">{fmt.money(o.refunded, o.currency)}</TableCell>
                  <TableCell align="right">
                    {fmt.money(o.net, o.currency)}
                    {o.netInStore != null && (
                      <Typography variant="caption" color="text.secondary" component="div">
                        {fmt.money(o.netInStore)}
                      </Typography>
                    )}
                    {!o.netIsFinal && (
                      <Typography variant="caption" color="text.secondary" component="div">
                        {t('sales.cardNexusMoney.expected')}
                      </Typography>
                    )}
                  </TableCell>
                  <TableCell align="right">{o.cost == null ? '—' : fmt.money(o.cost)}</TableCell>
                  <TableCell>{o.paidOutAt ? fmt.date(o.paidOutAt) : t('sales.cardNexusMoney.notYet')}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}
      {total > PAGE && (
        <TablePagination component="div" count={total} page={page} rowsPerPage={PAGE} rowsPerPageOptions={[PAGE]} onPageChange={(_, p) => setPage(p)} />
      )}
    </Paper>
  );
}
