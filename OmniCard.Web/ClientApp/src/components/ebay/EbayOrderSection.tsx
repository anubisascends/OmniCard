import { Alert, Box, Button, Chip, Divider, Link, Stack, Table, TableBody, TableCell, TableRow, Typography } from '@mui/material';
import OpenInNewIcon from '@mui/icons-material/OpenInNew';
import LocalShippingIcon from '@mui/icons-material/LocalShipping';
import SyncIcon from '@mui/icons-material/Sync';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { EbayOrderDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { usePermissions } from '../../context/usePermissions';
import { payoutStateColor } from './ebayModel';

/**
 * The eBay side of an order in the order drawer: what the buyer paid and what eBay kept (fees, taxes it collects
 * itself), where it ships and by when, whether its money was paid out, and the tracking sent to eBay. Shows nothing
 * for an order eBay doesn't know (made here by hand with the eBay channel).
 */
export function EbayOrderSection({ orderId }: { orderId: number }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const query = useQuery({ queryKey: ['ebay-order', orderId], queryFn: () => api.ebayOrder(orderId), retry: false });
  const apply = (o: EbayOrderDto) => {
    qc.setQueryData(['ebay-order', orderId], o);
    qc.invalidateQueries({ queryKey: ['order', orderId] });
    qc.invalidateQueries({ queryKey: ['orders'] });
  };
  const refresh = useMutation({ mutationFn: () => api.ebayOrderRefresh(orderId), onSuccess: apply });
  const push = useMutation({ mutationFn: () => api.ebayOrderPushTracking(orderId), onSuccess: apply });

  const o = query.data;
  if (!o) return null;
  const money = (v: number | null | undefined) => fmt.money(v ?? 0, o.currency);
  const unmatched = o.lines.reduce((n, l) => n + l.unmatchedQuantity, 0);
  const cancelled = o.cancelState?.toUpperCase() === 'CANCELED';

  const rows: [string, string][] = [
    [t('sales.ebayOrder.subtotal'), money(o.priceSubtotal)],
    [t('sales.ebayOrder.delivery'), money(o.deliveryCost)],
    ...(o.priceDiscount ? ([[t('sales.ebayOrder.discount'), money(o.priceDiscount)]] as [string, string][]) : []),
    ...(o.tax ? ([[t('sales.ebayOrder.tax'), money(o.tax)]] as [string, string][]) : []),
    ...(o.collectAndRemitTax
      ? ([[t('sales.ebayOrder.collectAndRemit'), money(o.collectAndRemitTax)]] as [string, string][])
      : []),
    [t('sales.ebayOrder.total'), money(o.total)],
    [t('sales.ebayOrder.fees'), money(o.financeFees ?? o.totalMarketplaceFee)],
    ...(o.shippingLabelCost != null
      ? ([[t('sales.ebayOrder.label'), money(o.shippingLabelCost)]] as [string, string][])
      : []),
    ...(o.refundTotal ? ([[t('sales.ebayOrder.refunded'), money(o.refundTotal)]] as [string, string][]) : []),
    [t('sales.ebayOrder.dueSeller'), money(o.totalDueSeller)],
    ...(o.netProceeds != null ? ([[t('sales.ebayOrder.net'), money(o.netProceeds)]] as [string, string][]) : []),
  ];

  return (
    <Stack spacing={1} data-testid="ebay-order-section">
      <Divider />
      <Stack direction="row" alignItems="center" spacing={1}>
        <Typography variant="subtitle1" sx={{ flexGrow: 1 }}>
          {t('sales.ebayOrder.title', { id: o.ebayOrderId })}
        </Typography>
        {o.viewUrl && (
          <Link href={o.viewUrl} target="_blank" rel="noopener noreferrer" variant="body2" sx={{ display: 'inline-flex', alignItems: 'center', gap: 0.5 }}>
            {t('sales.ebayOrder.viewOnEbay')}
            <OpenInNewIcon fontSize="inherit" />
          </Link>
        )}
      </Stack>
      <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
        {o.buyerUsername && <Chip size="small" variant="outlined" label={t('sales.ebayOrder.buyer', { name: o.buyerUsername })} />}
        {o.shipByDate && <Chip size="small" color="primary" variant="outlined" label={t('sales.ebayOrder.shipBy', { date: fmt.date(o.shipByDate) })} />}
        <Chip size="small" color={payoutStateColor(o.payoutState)} label={t(`sales.ebayOrder.payout.${o.payoutState}`)} />
        {o.fromBestOffer && <Chip size="small" variant="outlined" label={t('sales.ebayOrder.bestOffer')} />}
        {o.soldViaAdCampaign && <Chip size="small" variant="outlined" label={t('sales.ebayOrder.adCampaign')} />}
        {cancelled && <Chip size="small" color="error" label={t('sales.ebayOrder.cancelled')} />}
      </Stack>
      {unmatched > 0 && <Alert severity="warning">{t('sales.ebayOrder.unmatched', { count: unmatched })}</Alert>}
      <Table size="small" aria-label={t('sales.ebayOrder.money')}>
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
      {o.bankReference && (
        <Typography variant="caption" color="text.secondary">
          {t('sales.ebayOrder.bankReference', { ref: o.bankReference, date: o.payoutDate ? fmt.date(o.payoutDate) : '' })}
        </Typography>
      )}
      {(o.shipToName || o.shipToAddress) && (
        <Box>
          <Typography variant="caption" color="text.secondary">
            {t('sales.ebayOrder.shipTo')}
          </Typography>
          <Typography variant="body2" sx={{ whiteSpace: 'pre-line' }}>
            {[o.shipToName, o.shipToAddress].filter(Boolean).join('\n')}
          </Typography>
        </Box>
      )}
      {o.payments.length > 0 && (
        <Typography variant="caption" color="text.secondary">
          {o.payments
            .map((p) => [p.method, money(p.amount), p.status].filter(Boolean).join(' · '))
            .join(' — ')}
        </Typography>
      )}
      {o.trackingPushedNumber && (
        <Typography variant="body2">
          {t('sales.ebayOrder.trackingSent', {
            number: o.trackingPushedNumber,
            at: o.trackingPushedAt ? fmt.dateTime(o.trackingPushedAt) : '',
          })}
        </Typography>
      )}
      {o.trackingPushError && <Alert severity="error">{t('sales.ebayOrder.trackingFailed', { error: o.trackingPushError })}</Alert>}
      <Stack direction="row" spacing={1}>
        {o.canPushTracking && can('sales.orders.edit') && (
          <Button size="small" variant="outlined" startIcon={<LocalShippingIcon />} disabled={push.isPending} onClick={() => push.mutate()}>
            {t('sales.ebayOrder.pushTracking')}
          </Button>
        )}
        <Button size="small" startIcon={<SyncIcon />} disabled={refresh.isPending} onClick={() => refresh.mutate()}>
          {t('sales.ebayOrder.refresh')}
        </Button>
      </Stack>
      {(push.error || refresh.error) && <Alert severity="error">{((push.error ?? refresh.error) as Error).message}</Alert>}
      <Typography variant="caption" color="text.secondary">
        {t('sales.ebayOrder.synced', { at: fmt.dateTime(o.lastSyncedAt) })}
      </Typography>
    </Stack>
  );
}
