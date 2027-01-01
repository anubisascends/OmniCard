import { useState } from 'react';
import { Alert, Button, Checkbox, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, Stack, TextField, Typography } from '@mui/material';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import { useFormatters } from '../../i18n/format';
import { MAX_ORDERS, MAX_POSTPONE_DAYS, dayFromNow, refreshCardNexusOrders } from './shippingModel';

export interface PostponableOrder {
  id: number;
  orderNumber: string;
  customerName?: string | null;
  shipsOn?: string | null;
}

/** Moves pre-orders to a later ship date on CardNexus, which tells the buyers. With several, they can be picked. */
export function CardNexusPostponeDialog({ orders, onClose }: { orders: PostponableOrder[]; onClose: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const [picked, setPicked] = useState(() => (orders.length === 1 ? [orders[0].id] : []));
  const [shipsOn, setShipsOn] = useState('');
  const [reason, setReason] = useState('');
  const postpone = useMutation({
    mutationFn: () => api.cardNexusPostpone(picked, shipsOn, reason.trim() || null),
    onSuccess: (results) => {
      refreshCardNexusOrders(qc);
      if (results.every((r) => r.outcome === 'postponed')) onClose();
    },
  });
  const day = (d: string) => fmt.date(`${d}T00:00:00`);
  const inRange = shipsOn >= dayFromNow(1) && shipsOn <= dayFromNow(MAX_POSTPONE_DAYS);

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="xs" data-testid="cardnexus-postpone-dialog">
      <DialogTitle>{t('sales.cardNexusPostpone.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <Typography variant="body2">{t('sales.cardNexusPostpone.intro')}</Typography>
          <Stack>
            {orders.map((o) => {
              const outcome = postpone.data?.find((r) => r.orderId === o.id)?.outcome;
              const text = [o.orderNumber, o.customerName, o.shipsOn && day(o.shipsOn)].filter(Boolean).join(' · ');
              return (
                <div key={o.id}>
                  {orders.length === 1 ? (
                    <Typography variant="body2">{text}</Typography>
                  ) : (
                    <FormControlLabel
                      control={
                        <Checkbox
                          size="small"
                          checked={picked.includes(o.id)}
                          onChange={(_, on) => setPicked((p) => (on ? [...p, o.id] : p.filter((id) => id !== o.id)))}
                        />
                      }
                      label={text}
                    />
                  )}
                  {outcome && (
                    <Typography variant="caption" color={outcome === 'postponed' ? 'success.main' : 'error'} display="block">
                      {t(`sales.cardNexusPostpone.outcome.${outcome}`, { defaultValue: outcome })}
                    </Typography>
                  )}
                </div>
              );
            })}
          </Stack>
          <TextField
            type="date"
            label={t('sales.cardNexusPostpone.date')}
            value={shipsOn}
            onChange={(e) => setShipsOn(e.target.value)}
            error={!!shipsOn && !inRange}
            helperText={t('sales.cardNexusPostpone.dateHelp', { count: MAX_POSTPONE_DAYS })}
            slotProps={{ inputLabel: { shrink: true }, htmlInput: { min: dayFromNow(1), max: dayFromNow(MAX_POSTPONE_DAYS) } }}
          />
          <TextField
            label={t('sales.cardNexusPostpone.reason')}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            helperText={t('sales.cardNexusPostpone.reasonHelp')}
            slotProps={{ htmlInput: { maxLength: 300 } }}
          />
          {postpone.error && <Alert severity="error">{(postpone.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.close')}</Button>
        <Button
          variant="contained"
          disabled={!inRange || picked.length === 0 || picked.length > MAX_ORDERS || postpone.isPending}
          onClick={() => postpone.mutate()}
        >
          {t('sales.cardNexusPostpone.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
