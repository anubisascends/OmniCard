import { Alert, Box, Button, Chip, Divider, Link, Stack, Table, TableBody, TableCell, TableHead, TableRow, Typography } from '@mui/material';
import OpenInNewIcon from '@mui/icons-material/OpenInNew';
import SyncIcon from '@mui/icons-material/Sync';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { OrderDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { CardNexusShipping } from './CardNexusShipping';

/**
 * The CardNexus side of an order in the order drawer: its status and deadlines there, what was sold (with the copies
 * OmniCard couldn't link), shipping it, the money in the account's currency, and where it ships.
 */
export function CardNexusOrderSection({ order }: { order: OrderDto }) {
  const orderId = order.id;
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const queryKey = ['cardnexus-order', orderId];
  const query = useQuery({ queryKey, queryFn: () => api.cardNexusOrder(orderId), retry: false, refetchInterval: (q) => (q.state.data?.shipping ? 4000 : false) });
  const refresh = useMutation({
    mutationFn: () => api.cardNexusOrderRefresh(orderId),
    onSuccess: (data) => {
      qc.setQueryData(queryKey, data);
      qc.invalidateQueries({ queryKey: ['order', orderId] });
      qc.invalidateQueries({ queryKey: ['orders'] });
    },
  });

  const o = query.data;
  if (!o) return query.error ? <Alert severity="error">{(query.error as Error).message}</Alert> : null;
  const money = (v: number) => fmt.money(v, o.currency);
  const unlinked = o.lines.reduce((n, l) => n + l.unlinkedQuantity, 0);
  const cancelled = o.status.startsWith('cancelled');
  const toShip = o.status === 'pending_shipment' || o.status === 'cancellation_requested';
  const payout = o.paidOutAt
    ? t('sales.cardNexusOrder.paidOut', { date: fmt.date(o.paidOutAt) })
    : o.payoutEligibleAt && t('sales.cardNexusOrder.payoutFrom', { date: fmt.date(o.payoutEligibleAt) });

  const rows: [string, string][] = [
    [t('sales.cardNexusOrder.subtotal'), money(o.subtotal)],
    [t(o.shippingManagedByCardNexus ? 'sales.cardNexusOrder.shippingManaged' : 'sales.cardNexusOrder.shipping'), money(o.shippingAmount)],
    [t('sales.cardNexusOrder.fee', { percent: fmt.number(o.sellerFeePercent, { maximumFractionDigits: 2 }) }), money(o.sellerFee)],
  ];
  if (o.refunded) rows.push([t('sales.cardNexusOrder.refunded'), money(o.refunded)]);
  if (o.payoutAmount != null) rows.push([t('sales.cardNexusOrder.payout'), money(o.payoutAmount)]);

  return (
    <Stack spacing={1} data-testid="cardnexus-order-section">
      <Divider />
      <Stack direction="row" alignItems="center" spacing={1}>
        <Typography variant="subtitle1" sx={{ flexGrow: 1 }}>
          {t('sales.cardNexusOrder.title', { number: o.orderNumber })}
        </Typography>
        {o.webUrl && (
          <Link href={o.webUrl} target="_blank" rel="noopener noreferrer" variant="body2" sx={{ display: 'inline-flex', alignItems: 'center', gap: 0.5 }}>
            {t('sales.cardNexusOrder.view')}
            <OpenInNewIcon fontSize="inherit" />
          </Link>
        )}
      </Stack>
      <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
        <Chip
          size="small"
          color={cancelled || o.status.startsWith('dispute') ? 'error' : o.status === 'cancellation_requested' ? 'warning' : 'default'}
          label={t(`sales.cardNexusOrder.status.${o.status}`, { defaultValue: o.status })}
        />
        <Chip size="small" variant="outlined" label={t('sales.cardNexusOrder.buyer', { name: o.buyerUsername })} />
        {toShip && o.shipBy && <Chip size="small" color="primary" variant="outlined" label={t('sales.cardNexusOrder.shipBy', { date: fmt.date(o.shipBy) })} />}
        {toShip && o.shipsOn && <Chip size="small" variant="outlined" label={t('sales.cardNexusOrder.shipsOn', { date: fmt.date(`${o.shipsOn}T00:00:00`) })} />}
        {o.shippingService && (
          <Chip size="small" variant="outlined" label={t(`sales.cardNexusOrder.service.${o.shippingService}`, { defaultValue: o.shippingService })} />
        )}
      </Stack>
      <CardNexusShipping order={order} cardNexus={o} />
      {unlinked > 0 && !cancelled && <Alert severity="warning">{t('sales.cardNexusOrder.unlinkedHelp', { count: unlinked })}</Alert>}
      <Table size="small" aria-label={t('sales.cardNexusOrder.items')}>
        <TableHead>
          <TableRow>
            <TableCell sx={{ pl: 0 }}>{t('sales.cardNexusOrder.item')}</TableCell>
            <TableCell align="right">{t('sales.cardNexusOrder.quantity')}</TableCell>
            <TableCell align="right">{t('sales.cardNexusOrder.price')}</TableCell>
          </TableRow>
        </TableHead>
        <TableBody>
          {o.lines.map((l, i) => (
            <TableRow key={i}>
              <TableCell sx={{ pl: 0 }}>
                {l.productName}
                {l.unlinkedQuantity > 0 && (
                  <Chip size="small" color="warning" variant="outlined" sx={{ ml: 1 }} label={t('sales.cardNexusOrder.unlinked', { count: l.unlinkedQuantity })} />
                )}
                <Typography variant="caption" color="text.secondary" display="block">
                  {[l.condition, l.language?.toUpperCase(), l.finish].filter(Boolean).join(' · ')}
                </Typography>
              </TableCell>
              <TableCell align="right">{fmt.number(l.quantity)}</TableCell>
              <TableCell align="right">{money(l.unitPrice)}</TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
      <Table size="small" aria-label={t('sales.cardNexusOrder.money')}>
        <TableBody>
          {rows.map(([label, value]) => (
            <TableRow key={label}>
              <TableCell sx={{ border: 0, py: 0.25, pl: 0 }}>{label}</TableCell>
              <TableCell sx={{ border: 0, py: 0.25 }} align="right">
                {value}
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
      {o.currency !== o.storeCurrency && (
        <Typography variant="caption" color="text.secondary">
          {o.exchangeRate
            ? t('sales.cardNexusOrder.exchangeRate', {
                from: o.currency,
                to: o.storeCurrency,
                rate: fmt.number(o.exchangeRate, { maximumSignificantDigits: 5 }),
              })
            : t('sales.cardNexusOrder.noExchangeRate', { from: o.currency, to: o.storeCurrency })}
        </Typography>
      )}
      {payout && (
        <Typography variant="caption" color="text.secondary">
          {payout}
        </Typography>
      )}
      {(o.shipToName || o.shipToAddress) && (
        <Box>
          <Typography variant="caption" color="text.secondary">
            {t('sales.cardNexusOrder.shipTo')}
          </Typography>
          <Typography variant="body2" sx={{ whiteSpace: 'pre-line' }}>
            {[o.shipToName, o.shipToAddress].filter(Boolean).join('\n')}
          </Typography>
        </Box>
      )}
      {o.importVatNumber && (
        <Typography variant="body2">
          {t(`sales.cardNexusOrder.importVat.${o.importVatScheme}`, { number: o.importVatNumber, defaultValue: `${o.importVatScheme}: ${o.importVatNumber}` })}
        </Typography>
      )}
      {o.buyerContactEmail && (
        <Typography variant="body2">{t('sales.cardNexusOrder.contactEmail', { email: o.buyerContactEmail })}</Typography>
      )}
      {o.untrackedCloseAt && (
        <Typography variant="caption" color="text.secondary">
          {t('sales.cardNexusOrder.untrackedClose', { date: fmt.date(o.untrackedCloseAt) })}
        </Typography>
      )}
      {o.stampError && <Alert severity="info">{t('sales.cardNexusOrder.stampFailed', { error: o.stampError })}</Alert>}
      <Box>
        <Button size="small" startIcon={<SyncIcon />} disabled={refresh.isPending} onClick={() => refresh.mutate()}>
          {t('sales.cardNexusOrder.refresh')}
        </Button>
      </Box>
      {refresh.error && <Alert severity="error">{(refresh.error as Error).message}</Alert>}
      <Typography variant="caption" color="text.secondary">
        {t('sales.cardNexusOrder.synced', { at: fmt.dateTime(o.lastSyncedAt) })}
      </Typography>
    </Stack>
  );
}
