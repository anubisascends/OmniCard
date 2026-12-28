import { useEffect, useState, type ReactNode } from 'react';
import { useMutation } from '@tanstack/react-query';
import { Alert, Box, Button, Stack, TextField, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { KioskSessionDto, KioskStatusDto } from '../api/types';
import { kioskApi, KioskApiError } from './kioskApi';
import { Centered } from './Centered';
import { BuyListButton } from './BuyListButton';
import { AccountButtons } from './KioskAccountProvider';
import { EventsButton } from './EventsButton';
import { useKioskAccount } from './accountContext';

/** The server's limit (KioskSession.MaxNameLength). */
const MAX_NAME = 40;

/** The customer gives a name (unique among open pick lists) to start browsing. */
export function WelcomeScreen({
  status,
  logo,
  notice,
  onStarted,
}: {
  status: KioskStatusDto;
  logo: ReactNode;
  notice: string | null;
  onStarted: (session: KioskSessionDto) => void;
}) {
  const { t } = useTranslation();
  const [name, setName] = useState('');
  // Someone signed in needn't type their name, and it leaves the box with them.
  const { account, signedIn, canSignUp, openSignUp } = useKioskAccount();
  const accountName = account?.name.slice(0, MAX_NAME).trim();
  useEffect(() => {
    if (!accountName) return;
    setName((typed) => typed || accountName);
    return () => setName((shown) => (shown === accountName ? '' : shown));
  }, [accountName]);
  const start = useMutation({
    mutationFn: () => kioskApi.startSession(name.trim()),
    onSuccess: (session) => {
      setName('');
      onStarted(session);
    },
  });

  const error = start.error;
  const errorMessage =
    error instanceof KioskApiError && error.code === 'name-taken'
      ? t('kiosk.app.welcome.nameTaken', { name: name.trim() })
      : error instanceof Error
        ? error.message
        : null;

  return (
    <>
      <Box sx={{ position: 'fixed', top: 16, left: 16 }}>{logo}</Box>
      <Stack direction="row" spacing={1} sx={{ position: 'fixed', top: 12, right: 16 }}>
        <EventsButton />
        <AccountButtons />
      </Stack>
      <Centered>
        <Typography variant="h3">{t('kiosk.app.welcome.title')}</Typography>
        <Typography variant="h6" color="text.secondary" sx={{ whiteSpace: 'pre-line' }}>
          {status.welcomeMessage || t('kiosk.app.welcome.body')}
        </Typography>
        {notice && <Alert severity="info">{notice}</Alert>}
        <Stack
          component="form"
          spacing={2}
          sx={{ width: '100%', maxWidth: 420 }}
          onSubmit={(e) => {
            e.preventDefault();
            if (name.trim()) start.mutate();
          }}
        >
          <TextField
            label={t('kiosk.app.welcome.nameLabel')}
            helperText={t('kiosk.app.welcome.nameHelp')}
            value={name}
            onChange={(e) => {
              setName(e.target.value);
              if (start.isError) start.reset();
            }}
            inputProps={{ maxLength: MAX_NAME, style: { fontSize: 24 } }}
            autoComplete="off"
            autoFocus
          />
          {errorMessage && <Alert severity="warning">{errorMessage}</Alert>}
          <Button type="submit" variant="contained" size="large" disabled={!name.trim() || start.isPending} sx={{ py: 1.5 }}>
            {t('kiosk.app.welcome.start')}
          </Button>
          {status.showBuyList && <BuyListButton />}
          {canSignUp && !signedIn && <Button onClick={openSignUp}>{t('kiosk.app.account.newHere')}</Button>}
        </Stack>
      </Centered>
    </>
  );
}
