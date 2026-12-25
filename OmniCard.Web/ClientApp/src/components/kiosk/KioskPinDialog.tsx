import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, Stack, TextField, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { CustomerDto } from '../../api/types';

/** The PIN a customer signs in to their account with at a kiosk: set a new one (typed or made up) or take it away. It is
 *  shown once, when it's set, and can't be looked up afterwards. */
export function KioskPinDialog({ customer, onClose }: { customer: CustomerDto | null; onClose: () => void }) {
  return customer && <PinEditor key={customer.id} customer={customer} onClose={onClose} />;
}

function PinEditor({ customer, onClose }: { customer: CustomerDto; onClose: () => void }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const [pin, setPin] = useState('');
  const refresh = () => void qc.invalidateQueries({ queryKey: ['customers'] });
  const set = useMutation({
    mutationFn: () => api.customerKioskPinSet(customer.id, pin || null),
    gcTime: 0, // the PIN isn't kept once this closes
    onSuccess: refresh,
  });
  const clear = useMutation({
    mutationFn: () => api.customerKioskPinClear(customer.id),
    onSuccess: () => {
      refresh();
      onClose();
    },
  });
  const noLogin = !customer.email && !customer.phone;
  const error = set.error ?? clear.error;

  return (
    <Dialog open onClose={onClose} maxWidth="xs" fullWidth aria-labelledby="staff-kiosk-pin">
      <DialogTitle id="staff-kiosk-pin">{t('sales.kioskPin.title', { name: customer.name })}</DialogTitle>
      <DialogContent>
        {set.data ? (
          <Stack spacing={2} alignItems="center">
            <Typography>{t('sales.kioskPin.tell')}</Typography>
            <Typography variant="h3" component="p" sx={{ letterSpacing: 6 }} data-testid="kiosk-pin">
              {set.data.pin}
            </Typography>
            <Typography variant="body2" color="text.secondary">
              {t('sales.kioskPin.once')}
            </Typography>
          </Stack>
        ) : (
          <Stack spacing={2}>
            <Typography>{t(customer.kioskPinSet ? 'sales.kioskPin.isSet' : 'sales.kioskPin.notSet')}</Typography>
            <Typography variant="body2" color="text.secondary">
              {t('sales.kioskPin.intro')}
            </Typography>
            {noLogin && <Alert severity="warning">{t('sales.kioskPin.noLogin')}</Alert>}
            <TextField
              label={t('sales.kioskPin.pin')}
              value={pin}
              onChange={(e) => setPin(e.target.value.replace(/\D/g, ''))}
              helperText={t('sales.kioskPin.pinHelp')}
              autoComplete="off"
              inputProps={{ inputMode: 'numeric', maxLength: 6 }}
              disabled={noLogin}
            />
            {error && <Alert severity="error">{error.message}</Alert>}
          </Stack>
        )}
      </DialogContent>
      <DialogActions>
        {set.data ? (
          <Button variant="contained" onClick={onClose}>
            {t('common.actions.done')}
          </Button>
        ) : (
          <>
            {customer.kioskPinSet && (
              <Button color="error" disabled={clear.isPending} onClick={() => clear.mutate()} sx={{ mr: 'auto' }}>
                {t('sales.kioskPin.remove')}
              </Button>
            )}
            <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
            <Button variant="contained" disabled={noLogin || set.isPending || (pin !== '' && pin.length < 4)} onClick={() => set.mutate()}>
              {t(customer.kioskPinSet ? 'sales.kioskPin.reset' : 'sales.kioskPin.set')}
            </Button>
          </>
        )}
      </DialogActions>
    </Dialog>
  );
}
