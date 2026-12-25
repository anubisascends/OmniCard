import { useState } from 'react';
import { useMutation } from '@tanstack/react-query';
import { Alert, Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, Stack, TextField, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { KioskCustomerAccountDto } from '../api/types';
import { AbandonedGuard } from './AbandonedGuard';
import { PinField } from './PinField';
import { kioskApi, KioskApiError } from './kioskApi';

/** Finding the email on a phone takes longer than typing does. */
const WAITING_FOR_CODE_MS = 300_000;

/** A customer on file sets or resets their PIN with a code sent to their email address. */
export function PinByEmailDialog({
  email: initial,
  onClose,
  onSignedIn,
}: {
  email: string;
  onClose: () => void;
  onSignedIn: (account: KioskCustomerAccountDto) => void;
}) {
  const { t } = useTranslation();
  const [email, setEmail] = useState(initial);
  const [code, setCode] = useState('');
  const [pin, setPin] = useState('');
  const [again, setAgain] = useState('');
  const send = useMutation({ mutationFn: () => kioskApi.account.sendPinCode(email.trim()), gcTime: 0 });
  const save = useMutation({ mutationFn: () => kioskApi.account.usePinCode(code, pin), gcTime: 0, onSuccess: onSignedIn });
  const sent = send.isSuccess;
  const ready = sent ? code.length === 6 && pin.length >= 4 && again === pin && !save.isPending : !!email.trim() && !send.isPending;
  const error = sent ? save.error : send.error;
  const errorCode = error instanceof KioskApiError ? error.code : undefined;

  return (
    <Dialog open onClose={(_, reason) => reason !== 'backdropClick' && onClose()} maxWidth="xs" fullWidth aria-labelledby="kiosk-pin-by-email">
      <AbandonedGuard afterMs={sent ? WAITING_FOR_CODE_MS : undefined} onAbandoned={onClose} />
      <Box
        component="form"
        autoComplete="off"
        noValidate
        onSubmit={(e) => {
          e.preventDefault();
          if (ready) (sent ? save : send).mutate();
        }}
        sx={{ display: 'flex', flexDirection: 'column', minHeight: 0 }}
      >
        <DialogTitle id="kiosk-pin-by-email">{t('kiosk.app.account.pinByEmail.title')}</DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ pt: 1 }}>
            <Typography color="text.secondary">
              {sent ? t('kiosk.app.account.pinByEmail.sent') : t('kiosk.app.account.pinByEmail.body')}
            </Typography>
            {sent ? (
              <>
                <TextField
                  key="code"
                  label={t('kiosk.app.account.pinByEmail.code')}
                  value={code}
                  onChange={(e) => setCode(e.target.value.replace(/\D/g, ''))}
                  autoComplete="off"
                  autoFocus
                  inputProps={{ inputMode: 'numeric', maxLength: 6 }}
                />
                <PinField label={t('kiosk.app.account.newPin')} value={pin} onChange={setPin} helperText={t('kiosk.app.account.pinHelp')} />
                <PinField label={t('kiosk.app.account.repeatPin')} value={again} onChange={setAgain} />
                {again !== '' && again !== pin && <Alert severity="info">{t('kiosk.app.account.pinDiffers')}</Alert>}
              </>
            ) : (
              <TextField
                key="email"
                label={t('kiosk.app.account.signUp.email')}
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                autoComplete="off"
                autoFocus
                inputProps={{ maxLength: 256, inputMode: 'email', autoCapitalize: 'none', spellCheck: false }}
              />
            )}
            {error && (
              <Alert severity="warning">
                {errorCode === 'bad-code'
                  ? t('kiosk.app.account.pinByEmail.badCode')
                  : errorCode === 'too-many'
                    ? t('kiosk.app.account.tooMany')
                    : error.message}
              </Alert>
            )}
          </Stack>
        </DialogContent>
        <DialogActions sx={{ p: 2 }}>
          {sent && (
            <Button
              sx={{ mr: 'auto' }}
              onClick={() => {
                send.reset();
                save.reset();
                setCode('');
              }}
            >
              {t('kiosk.app.account.pinByEmail.again')}
            </Button>
          )}
          <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
          <Button type="submit" size="large" variant="contained" disabled={!ready}>
            {sent ? t('kiosk.app.account.pinByEmail.save') : t('kiosk.app.account.pinByEmail.send')}
          </Button>
        </DialogActions>
      </Box>
    </Dialog>
  );
}
