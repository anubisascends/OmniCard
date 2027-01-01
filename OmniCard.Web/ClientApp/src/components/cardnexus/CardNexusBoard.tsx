import { useState } from 'react';
import { Button, Chip, Stack, Tooltip } from '@mui/material';
import EventRepeatIcon from '@mui/icons-material/EventRepeat';
import LocalShippingIcon from '@mui/icons-material/LocalShipping';
import { useTranslation } from 'react-i18next';
import type { CardNexusOrderSummaryDto, OrderDto } from '../../api/types';
import { useEdition } from '../../context/useEdition';
import { usePermissions } from '../../context/usePermissions';
import { useFormatters } from '../../i18n/format';
import { durationText, useNow } from '../customerHolds/holdBits';
import { CardNexusPostponeDialog } from './CardNexusPostponeDialog';
import { CardNexusShipBatchDialog } from './CardNexusShipBatchDialog';
import { bulkShippable, postponable } from './shippingModel';

/** Sales ▸ Orders: what can be done to several CardNexus orders at once. */
export function CardNexusBulkButtons({ orders }: { orders: OrderDto[] }) {
  const { t } = useTranslation();
  const { isPersonal } = useEdition();
  const { can } = usePermissions();
  const [dialog, setDialog] = useState<'ship' | 'postpone' | null>(null);
  const [toShip, preOrders] = [bulkShippable(orders), postponable(orders)];
  if (isPersonal) return null;
  return (
    <>
      {toShip.length > 0 && (can('sales.orders.ship') || can('sales.orders.edit')) && (
        <Button variant="outlined" startIcon={<LocalShippingIcon />} onClick={() => setDialog('ship')}>
          {t('sales.cardNexusBatch.button')}
        </Button>
      )}
      {preOrders.length > 0 && can('sales.orders.edit') && (
        <Button variant="outlined" startIcon={<EventRepeatIcon />} onClick={() => setDialog('postpone')}>
          {t('sales.cardNexusPostpone.button')}
        </Button>
      )}
      {dialog === 'ship' && <CardNexusShipBatchDialog orders={toShip} onClose={() => setDialog(null)} />}
      {dialog === 'postpone' && (
        <CardNexusPostponeDialog
          orders={preOrders.map((o) => ({ id: o.id, orderNumber: o.orderNumber ?? '', customerName: o.customerName, shipsOn: o.cardNexus.shipsOn }))}
          onClose={() => setDialog(null)}
        />
      )}
    </>
  );
}

/** What matters about a CardNexus order on its card: a cancellation to answer, a refusal, the label or the deadline. */
export function CardNexusCardChips({ order }: { order: CardNexusOrderSummaryDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const toShip = order.status === 'pending_shipment';
  return (
    <Stack direction="row" spacing={0.5} flexWrap="wrap" useFlexGap sx={{ mt: 0.5 }}>
      {order.status === 'cancellation_requested' && <CancellationChip autoAcceptAt={order.cancelAutoAcceptAt} />}
      {order.shipError && (
        <Tooltip title={order.shipError}>
          <Chip size="small" color="error" label={t('sales.cardNexusShip.notTold')} />
        </Tooltip>
      )}
      {order.shipping && <Chip size="small" label={t('sales.cardNexusBatch.state.waiting')} />}
      {toShip && order.hasLabel && <Chip size="small" color="success" variant="outlined" label={t('sales.cardNexusShip.labelReady')} />}
      {toShip && order.shipsOn && (
        <Chip size="small" variant="outlined" label={t('sales.cardNexusPostpone.chip', { date: fmt.date(`${order.shipsOn}T00:00:00`) })} />
      )}
      {toShip && !order.shipsOn && order.shipBy && (
        <Chip size="small" variant="outlined" label={t('sales.cardNexusOrder.shipBy', { date: fmt.date(order.shipBy) })} />
      )}
    </Stack>
  );
}

/** "Cancel request: 1d 4h left", counting down to when CardNexus accepts it by itself. */
export function CancellationChip({ autoAcceptAt }: { autoAcceptAt?: string | null }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const now = useNow();
  const left = autoAcceptAt ? new Date(autoAcceptAt).getTime() - now : 0;
  return (
    <Tooltip title={autoAcceptAt ? fmt.dateTime(autoAcceptAt) : ''}>
      <Chip
        size="small"
        color="warning"
        label={left > 0 ? t('sales.cardNexusCancel.left', { time: durationText(t, left) }) : t('sales.cardNexusOrder.status.cancellation_requested')}
      />
    </Tooltip>
  );
}
