import { useState } from 'react';
import {
  Alert, Box, Button, Checkbox, CircularProgress, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, Link, MenuItem, Radio, RadioGroup,
  Stack, TextField, Typography,
} from '@mui/material';
import EventRepeatIcon from '@mui/icons-material/EventRepeat';
import LocalShippingIcon from '@mui/icons-material/LocalShipping';
import PrintIcon from '@mui/icons-material/Print';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { CardNexusOrderDto, OrderDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { CancellationChip } from './CardNexusBoard';
import { CardNexusPostponeDialog } from './CardNexusPostponeDialog';
import { CORRECTION_REASONS, cleanTracking, isTracking, refreshCardNexusOrders, refusalCode } from './shippingModel';

type Kind = 'label' | 'qr' | 'customs';
type DialogName = 'label' | 'ship' | 'signature' | 'correct' | 'cancel' | 'postpone';

/** Shipping a CardNexus order from the order drawer: packing slip, label, marking it shipped, correcting its tracking number,
 *  accepting a cancellation and postponing a pre-order. Only what the order allows is offered. */
export function CardNexusShipping({ order, cardNexus: o }: { order: OrderDto; cardNexus: CardNexusOrderDto }) {
  const { t } = useTranslation();
  const { can } = usePermissions();
  const [dialog, setDialog] = useState<DialogName | null>(null);
  const [warning, setWarning] = useState<string | null>(null);
  const print = useMutation({ mutationFn: (kind: Kind | null) => api.cardNexusDocument(order.id, kind) });
  const close = () => setDialog(null);

  const mayEdit = can('sales.orders.edit');
  const mayShip = mayEdit || can('sales.orders.ship');
  const waiting = o.status === 'pending_shipment' && !o.shipping && order.status !== 'Cancelled';
  const hasLabel = o.labelState === 'created';
  const managed = o.shippingManagedByCardNexus;
  const shippedHere = order.status === 'Shipped' || order.status === 'Completed';
  // Not known for a label made on CardNexus itself: everything is offered, and what isn't there says so.
  const documents: Kind[] = !hasLabel
    ? []
    : [
        ...(!o.labelDocumentKind || o.labelDocumentKind === 'label' ? (['label'] as const) : []),
        ...(!o.labelDocumentKind || o.labelDocumentKind === 'qr' ? (['qr'] as const) : []),
        ...(o.labelHasCustoms !== false ? (['customs'] as const) : []),
      ];
  const sendsByItself = !managed && (o.shippingService === 'untracked' || isTracking(order.trackingNumber ?? ''));

  return (
    <Stack spacing={1} data-testid="cardnexus-shipping">
      {o.status === 'cancellation_requested' && (
        <Alert
          severity="warning"
          action={
            mayEdit && (
              <Button color="inherit" size="small" onClick={() => setDialog('cancel')}>
                {t('sales.cardNexusCancel.accept')}
              </Button>
            )
          }
        >
          <CancellationChip autoAcceptAt={o.cancelAutoAcceptAt} />
          <Typography variant="body2" sx={{ mt: 0.5 }}>
            {t('sales.cardNexusCancel.help')} {o.cancelReason && t('sales.cardNexusCancel.reason', { reason: o.cancelReason })}
          </Typography>
        </Alert>
      )}
      {warning && <Alert severity="warning" onClose={() => setWarning(null)}>{warning}</Alert>}
      {o.shipping && <Alert severity="info">{t('sales.cardNexusShip.working')}</Alert>}
      {o.shipError && <Alert severity="error">{t('sales.cardNexusShip.failed', { error: o.shipError })}</Alert>}
      {waiting && shippedHere && !o.shipError && (
        <Alert severity={sendsByItself || hasLabel ? 'info' : 'warning'}>
          {t(`sales.cardNexusShip.${hasLabel ? 'waitsForScan' : sendsByItself ? 'willBeTold' : managed ? 'needsLabel' : 'needsNumber'}`)}
        </Alert>
      )}
      {(o.trackingNumber || o.carrier) && (
        <Typography variant="body2">
          {[o.carrier, o.labelService].filter(Boolean).join(' ')}{' '}
          {o.trackingUrl ? (
            <Link href={o.trackingUrl} target="_blank" rel="noopener noreferrer">
              {o.trackingNumber ?? t('sales.cardNexusShip.track')}
            </Link>
          ) : (
            o.trackingNumber
          )}
          {o.trackingStatus && ` · ${o.trackingStatus}`}
        </Typography>
      )}
      {hasLabel && o.labelDocumentKind === 'external' && <Typography variant="body2">{t('sales.cardNexusShip.external')}</Typography>}
      <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
        {waiting && mayShip && managed && !hasLabel && (
          <Button size="small" variant="contained" startIcon={<LocalShippingIcon />} onClick={() => setDialog('label')}>
            {t('sales.cardNexusShip.getLabel')}
          </Button>
        )}
        {waiting && mayShip && !managed && (
          <Button size="small" variant="contained" startIcon={<LocalShippingIcon />} onClick={() => setDialog('ship')}>
            {t('sales.cardNexusShip.mark')}
          </Button>
        )}
        {mayShip &&
          documents.map((kind) => (
            <Button key={kind} size="small" variant="outlined" startIcon={<PrintIcon />} disabled={print.isPending} onClick={() => print.mutate(kind)}>
              {t(`sales.cardNexusShip.document.${kind}`)}
            </Button>
          ))}
        <Button size="small" variant="outlined" startIcon={<PrintIcon />} disabled={print.isPending} onClick={() => print.mutate(null)}>
          {t('sales.cardNexusShip.packingSlip')}
        </Button>
        {o.status === 'shipped' && !managed && mayShip && (
          <Button size="small" onClick={() => setDialog('correct')}>
            {t('sales.cardNexusShip.correct')}
          </Button>
        )}
        {waiting && o.shipsOn && mayEdit && (
          <Button size="small" startIcon={<EventRepeatIcon />} onClick={() => setDialog('postpone')}>
            {t('sales.cardNexusPostpone.save')}
          </Button>
        )}
      </Stack>
      {print.error && <Alert severity="error">{(print.error as Error).message}</Alert>}

      {dialog === 'label' && <LabelDialog orderId={order.id} onClose={close} onWithout={() => setDialog('signature')} />}
      {(dialog === 'ship' || dialog === 'signature') && (
        <MarkShippedDialog order={order} tracked={o.shippingService !== 'untracked'} signature={dialog === 'signature'} onClose={close} />
      )}
      {dialog === 'correct' && <CorrectTrackingDialog orderId={order.id} current={o.trackingNumber ?? ''} onClose={close} />}
      {dialog === 'cancel' && <AcceptCancellationDialog order={order} onClose={close} onWarning={setWarning} />}
      {dialog === 'postpone' && (
        <CardNexusPostponeDialog
          orders={[{ id: order.id, orderNumber: o.orderNumber, customerName: order.customerName, shipsOn: o.shipsOn }]}
          onClose={close}
        />
      )}
    </Stack>
  );
}

/** Picks a carrier service and makes the order's label. CardNexus pays for it, so there is no price. */
function LabelDialog({ orderId, onClose, onWithout }: { orderId: number; onClose: () => void; onWithout: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const [method, setMethod] = useState('');
  const options = useQuery({ queryKey: ['cardnexus-shipping-options', orderId], queryFn: () => api.cardNexusShippingOptions(orderId), retry: false, gcTime: 0 });
  const make = useMutation({
    mutationFn: () => api.cardNexusCreateLabel(orderId, method),
    onSuccess: onClose,
    onSettled: () => refreshCardNexusOrders(qc),
  });
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="xs" data-testid="cardnexus-label-dialog">
      <DialogTitle>{t('sales.cardNexusShip.getLabel')}</DialogTitle>
      <DialogContent>
        <Stack spacing={1.5}>
          <Typography variant="body2">{t('sales.cardNexusShip.labelIntro')}</Typography>
          {options.isLoading && <CircularProgress size={24} />}
          {options.data && (
            <>
              <RadioGroup value={method} onChange={(_, v) => setMethod(v)} aria-label={t('sales.cardNexusShip.service')}>
                {options.data.options.map((s) => (
                  <FormControlLabel
                    key={s.methodId}
                    value={s.methodId}
                    control={<Radio size="small" />}
                    label={
                      <Box sx={{ py: 0.5 }}>
                        {`${s.carrier} ${s.service}`}
                        <Typography variant="caption" color="text.secondary" display="block">
                          {[
                            s.deliveryType && t(`sales.cardNexusShip.delivery.${s.deliveryType}`, { defaultValue: s.deliveryType }),
                            s.dropOff && t('sales.cardNexusShip.dropOff'),
                            s.labelless && t('sales.cardNexusShip.labelless'),
                            s.signatureOnDelivery && t('sales.cardNexusShip.signed'),
                          ].filter(Boolean).join(' · ')}
                        </Typography>
                      </Box>
                    }
                  />
                ))}
              </RadioGroup>
              {options.data.options.length === 0 && <Alert severity="warning">{t('sales.cardNexusShip.noServices')}</Alert>}
              <Typography variant="caption" color="text.secondary">
                {t('sales.cardNexusShip.weight', { grams: fmt.number(options.data.weightGrams) })}{' '}
                {options.data.customsRequired && t('sales.cardNexusShip.customsNeeded')}
              </Typography>
            </>
          )}
          {(make.error ?? options.error) && <Alert severity="error">{((make.error ?? options.error) as Error).message}</Alert>}
          {(refusalCode(options.error) || options.data?.options.length === 0) && (
            <Button size="small" onClick={onWithout}>{t('sales.cardNexusShip.withoutLabel')}</Button>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={!method || make.isPending} onClick={() => make.mutate()}>
          {t('sales.cardNexusShip.makeLabel')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function MarkShippedDialog({ order, tracked, signature, onClose }: { order: OrderDto; tracked: boolean; signature: boolean; onClose: () => void }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const [number, setNumber] = useState(order.trackingNumber ?? '');
  const [carrier, setCarrier] = useState(order.carrier ?? '');
  const [url, setUrl] = useState('');
  const [signed, setSigned] = useState(false);
  const ship = useMutation({
    mutationFn: () =>
      api.cardNexusMarkShipped(order.id, {
        trackingNumber: cleanTracking(number) || null, carrier: carrier.trim() || null, trackingUrl: url.trim() || null, signatureConfirmed: signed,
      }),
    onSuccess: onClose,
    onSettled: () => refreshCardNexusOrders(qc),
  });
  const entered = !!cleanTracking(number);
  const askSignature = signature || refusalCode(ship.error) === 'SIGNATURE_REQUIRED' || signed;
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="xs" data-testid="cardnexus-ship-dialog">
      <DialogTitle>{t('sales.cardNexusShip.mark')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2}>
          <Typography variant="body2">{t('sales.cardNexusShip.markIntro')}</Typography>
          <TextField
            autoFocus
            label={t('sales.orderDetail.tracking')}
            value={number}
            onChange={(e) => setNumber(e.target.value)}
            required={tracked}
            error={entered && !isTracking(number)}
            helperText={t(entered && !isTracking(number) ? 'sales.cardNexusShip.badNumber' : tracked ? 'sales.cardNexusShip.numberNeeded' : 'sales.cardNexusShip.numberOptional')}
          />
          <TextField label={t('sales.orderDetail.carrier')} value={carrier} onChange={(e) => setCarrier(e.target.value)} helperText={t('sales.cardNexusShip.carrierHelp')} />
          <TextField label={t('sales.cardNexusShip.trackingUrl')} value={url} onChange={(e) => setUrl(e.target.value)} placeholder="https://" />
          {askSignature && (
            <FormControlLabel control={<Checkbox checked={signed} onChange={(_, on) => setSigned(on)} />} label={t('sales.cardNexusShip.signatureConfirm')} />
          )}
          {ship.error && <Alert severity="error">{(ship.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          variant="contained"
          disabled={ship.isPending || (entered ? !isTracking(number) : tracked) || (signature && !signed)}
          onClick={() => ship.mutate()}
        >
          {t('sales.cardNexusShip.mark')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function CorrectTrackingDialog({ orderId, current, onClose }: { orderId: number; current: string; onClose: () => void }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const [number, setNumber] = useState(current);
  const [reason, setReason] = useState('typo');
  const [details, setDetails] = useState('');
  const correct = useMutation({
    mutationFn: () => api.cardNexusCorrectTracking(orderId, { trackingNumber: cleanTracking(number), reason, reasonDetails: details.trim() || null }),
    onSuccess: onClose,
    onSettled: () => refreshCardNexusOrders(qc),
  });
  const length = details.trim().length;
  const detailsOk = length === 0 ? reason !== 'other' : length >= 10 && length <= 500;
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="xs" data-testid="cardnexus-correct-dialog">
      <DialogTitle>{t('sales.cardNexusShip.correct')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2}>
          <Typography variant="body2">{t('sales.cardNexusShip.correctIntro')}</Typography>
          <TextField
            autoFocus
            label={t('sales.orderDetail.tracking')}
            value={number}
            onChange={(e) => setNumber(e.target.value)}
            error={!!cleanTracking(number) && !isTracking(number)}
          />
          <SelectField label={t('sales.cardNexusShip.correctReason')} value={reason} onChange={(e) => setReason(e.target.value)}>
            {CORRECTION_REASONS.map((r) => (
              <MenuItem key={r} value={r}>{t(`sales.cardNexusShip.reason.${r}`)}</MenuItem>
            ))}
          </SelectField>
          <TextField
            label={t('sales.cardNexusShip.details')}
            value={details}
            onChange={(e) => setDetails(e.target.value)}
            required={reason === 'other'}
            error={length > 0 && !detailsOk}
            helperText={t('sales.cardNexusShip.detailsHelp')}
            multiline
          />
          {correct.error && <Alert severity="error">{(correct.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          variant="contained"
          disabled={!isTracking(number) || cleanTracking(number) === current || !detailsOk || correct.isPending}
          onClick={() => correct.mutate()}
        >
          {t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function AcceptCancellationDialog({ order, onClose, onWarning }: { order: OrderDto; onClose: () => void; onWarning: (text: string) => void }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const [restock, setRestock] = useState(true);
  const stockLeft = order.status === 'Shipped' || order.status === 'Completed';
  const accept = useMutation({
    mutationFn: () => api.cardNexusAcceptCancellation(order.id, restock),
    onSuccess: (r) => {
      if (r.warning) onWarning(r.warning);
      onClose();
    },
    onSettled: () => {
      refreshCardNexusOrders(qc);
      qc.invalidateQueries({ queryKey: ['collection'] });
    },
  });
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="xs" data-testid="cardnexus-cancel-dialog">
      <DialogTitle>{t('sales.cardNexusCancel.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={1.5}>
          <Typography variant="body2">{t('sales.cardNexusCancel.intro')}</Typography>
          {stockLeft ? (
            <FormControlLabel control={<Checkbox checked={restock} onChange={(_, on) => setRestock(on)} />} label={t('sales.cardNexusCancel.restock')} />
          ) : (
            <Typography variant="body2">{t('sales.cardNexusCancel.freed')}</Typography>
          )}
          {accept.error && <Alert severity="error">{(accept.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('sales.cardNexusCancel.keep')}</Button>
        <Button variant="contained" color="warning" disabled={accept.isPending} onClick={() => accept.mutate()}>
          {t('sales.cardNexusCancel.accept')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
