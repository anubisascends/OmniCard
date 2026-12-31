import { useEffect, useState } from 'react';
import {
  Alert, Button, Checkbox, Dialog, DialogActions, DialogContent, DialogTitle, Stack, Table, TableBody, TableCell, TableHead, TableRow, TextField, Typography,
} from '@mui/material';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { OrderDto } from '../../api/types';
import { MAX_ORDERS, cleanTracking, isTracking, refreshCardNexusOrders } from './shippingModel';

/** Marks several CardNexus orders shipped at once. CardNexus works through them in the background; each row shows how it went. */
export function CardNexusShipBatchDialog({ orders: initial, onClose }: { orders: OrderDto[]; onClose: () => void }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  // As they were when it opened: shipped orders drop off the board's list, not off this one.
  const [orders] = useState(initial);
  const [tracking, setTracking] = useState<Record<number, string>>(() => Object.fromEntries(orders.map((o) => [o.id, o.trackingNumber ?? ''])));
  const needsNumber = (o: OrderDto) => o.cardNexus?.shippingService !== 'untracked';
  const valid = (o: OrderDto, text = tracking[o.id]) => (cleanTracking(text) ? isTracking(text) : !needsNumber(o));
  const [picked, setPicked] = useState(() => orders.filter((o) => valid(o)).slice(0, MAX_ORDERS).map((o) => o.id));

  const start = useMutation({
    mutationFn: () => api.cardNexusShipBatch(picked.map((orderId) => ({ orderId, trackingNumber: cleanTracking(tracking[orderId]) || null }))),
    onSuccess: () => refreshCardNexusOrders(qc),
  });
  const waiting = start.data?.filter((r) => r.state === 'waiting').map((r) => r.orderId) ?? [];
  const status = useQuery({
    queryKey: ['cardnexus-ship-batch', waiting],
    queryFn: () => api.cardNexusShipBatchStatus(waiting),
    enabled: waiting.length > 0,
    refetchInterval: (q) => (q.state.data?.every((r) => r.state !== 'waiting') ? false : 2500),
    staleTime: 0,
    gcTime: 0,
  });
  const results = new Map([...(start.data ?? []), ...(status.data ?? [])].map((r) => [r.orderId, r]));
  const done = start.isSuccess && [...results.values()].every((r) => r.state !== 'waiting');
  useEffect(() => {
    if (done) refreshCardNexusOrders(qc);
  }, [done, qc]);

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="sm" data-testid="cardnexus-batch-dialog">
      <DialogTitle>{t('sales.cardNexusBatch.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2}>
          <Typography variant="body2">{t('sales.cardNexusBatch.intro')}</Typography>
          <Table size="small" aria-label={t('sales.cardNexusBatch.title')}>
            <TableHead>
              <TableRow>
                <TableCell padding="checkbox" />
                <TableCell>{t('sales.cardNexusBatch.order')}</TableCell>
                <TableCell>{t('sales.orderDetail.tracking')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {orders.map((o) => {
                const result = results.get(o.id);
                return (
                  <TableRow key={o.id}>
                    <TableCell padding="checkbox">
                      <Checkbox
                        size="small"
                        checked={picked.includes(o.id)}
                        disabled={start.isPending || start.isSuccess || !valid(o)}
                        slotProps={{ input: { 'aria-label': t('sales.cardNexusBatch.pick', { number: o.orderNumber }) } }}
                        onChange={(_, on) => setPicked((p) => (on ? [...p, o.id] : p.filter((id) => id !== o.id)))}
                      />
                    </TableCell>
                    <TableCell>
                      {o.orderNumber}
                      <Typography variant="caption" color="text.secondary" display="block">
                        {o.customerName}
                      </Typography>
                    </TableCell>
                    <TableCell>
                      {result ? (
                        <Typography variant="body2" color={result.state === 'failed' ? 'error' : result.state === 'shipped' ? 'success.main' : 'text.secondary'}>
                          {result.state === 'failed' ? result.error : t(`sales.cardNexusBatch.state.${result.state}`)}
                        </Typography>
                      ) : (
                        <TextField
                          size="small"
                          fullWidth
                          value={tracking[o.id]}
                          disabled={start.isPending}
                          error={!!cleanTracking(tracking[o.id]) && !isTracking(tracking[o.id])}
                          placeholder={needsNumber(o) ? t('sales.cardNexusBatch.needed') : t('sales.cardNexusBatch.optional')}
                          slotProps={{ htmlInput: { 'aria-label': t('sales.cardNexusBatch.trackingOf', { number: o.orderNumber }) } }}
                          onChange={(e) => {
                            const text = e.target.value;
                            setTracking((all) => ({ ...all, [o.id]: text }));
                            // A number that is filled in means it goes along.
                            setPicked((p) => (valid(o, text) ? (p.includes(o.id) ? p : [...p, o.id]) : p.filter((id) => id !== o.id)));
                          }}
                        />
                      )}
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
          {picked.length > MAX_ORDERS && <Alert severity="warning">{t('sales.cardNexusBatch.tooMany', { count: MAX_ORDERS })}</Alert>}
          {start.isSuccess && !done && <Alert severity="info">{t('sales.cardNexusBatch.working')}</Alert>}
          {(start.error ?? status.error) && <Alert severity="error">{((start.error ?? status.error) as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.close')}</Button>
        {!start.isSuccess && (
          <Button variant="contained" disabled={picked.length === 0 || picked.length > MAX_ORDERS || start.isPending} onClick={() => start.mutate()}>
            {t('sales.cardNexusBatch.ship', { count: picked.length })}
          </Button>
        )}
      </DialogActions>
    </Dialog>
  );
}
