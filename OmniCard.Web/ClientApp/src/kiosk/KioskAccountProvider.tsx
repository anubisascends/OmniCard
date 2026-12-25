import { useMemo, useState, type ReactNode } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Snackbar,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import AccountCircleIcon from '@mui/icons-material/AccountCircle';
import LogoutIcon from '@mui/icons-material/Logout';
import { useTranslation } from 'react-i18next';
import type { KioskCustomerAccountDto, KioskStatusDto } from '../api/types';
import { ACCOUNT_KEY, KioskAccountContext, useKioskAccount, type AccountTab, type KioskAccount, type WantedCard } from './accountContext';
import { AccountDialog } from './AccountDialog';
import { WantDialog } from './WantDialog';
import { PinField } from './PinField';
import { kioskApi, KioskApiError } from './kioskApi';
import { STATUS_KEY } from './statusKey';
import { useIdle } from './useIdle';

/** The countdown before an unattended account is signed out. */
const GRACE_SECONDS = 15;

/**
 * The customer signed in to their account at this kiosk, if any: the sign-in and account screens, and signing out by
 * itself when nobody touches the kiosk. The account is apart from the pick list: it signs out sooner, and leaves the
 * list as it is.
 */
export function KioskAccountProvider({ status, children }: { status: KioskStatusDto; children: ReactNode }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const enabled = status.enrolled && status.customerAccounts;
  const signedIn = enabled && status.customerSignedIn;
  const [signingIn, setSigningIn] = useState(false);
  const [tab, setTab] = useState<AccountTab | null>(null);
  const [wanted, setWanted] = useState<WantedCard | null>(null);
  const [notice, setNotice] = useState<{ text: string; severity: 'info' | 'success' } | null>(null);

  const me = useQuery({
    queryKey: [ACCOUNT_KEY, 'me'],
    enabled: signedIn,
    queryFn: () => kioskApi.account.get().catch(lostIfSignedOut),
  });
  const account = signedIn ? (me.data ?? null) : null;

  const setSignedIn = (value: boolean) =>
    qc.setQueryData<KioskStatusDto>(STATUS_KEY, (old) => (old ? { ...old, customerSignedIn: value } : old));

  function forget() {
    setTab(null);
    setWanted(null);
    setSigningIn(false);
    setSignedIn(false);
    // Also stops answers still on their way from being kept.
    qc.removeQueries({ queryKey: [ACCOUNT_KEY] });
  }

  function lost() {
    forget();
    setNotice({ text: t('kiosk.app.account.signedOut'), severity: 'info' });
  }

  function lostIfSignedOut(err: unknown): never {
    if (err instanceof KioskApiError && err.code === 'signed-out') lost();
    throw err;
  }

  function signOut() {
    // The screen first: it must not wait for the network. If the call fails, the server times the customer out.
    lost();
    void kioskApi.account.signOut().catch(() => undefined);
  }

  const value = useMemo<KioskAccount>(
    () => ({
      enabled,
      signedIn,
      account,
      openSignIn: () => setSigningIn(true),
      openAccount: (next = 'account') => setTab(next),
      want: (card) => {
        setWanted(card);
        if (!signedIn) setSigningIn(true);
      },
      signOut,
      forget,
    }),
    // The functions only use setters and the query client.
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [enabled, signedIn, account],
  );

  return (
    <KioskAccountContext.Provider value={value}>
      {children}
      {signingIn && !signedIn && (
        <SignInDialog
          forCard={wanted?.name}
          onClose={() => {
            setSigningIn(false);
            setWanted(null);
          }}
          onSignedIn={(next) => {
            qc.removeQueries({ queryKey: [ACCOUNT_KEY] });
            qc.setQueryData([ACCOUNT_KEY, 'me'], next);
            setSignedIn(true);
            setSigningIn(false);
            setNotice(null);
            if (!wanted) setTab('account');
          }}
        />
      )}
      {signedIn && tab && <AccountDialog tab={tab} onTab={setTab} onClose={() => setTab(null)} onLost={lost} />}
      {signedIn && wanted && (
        <WantDialog
          card={wanted}
          onClose={() => setWanted(null)}
          onLost={lost}
          onSaved={(saved) => {
            setWanted(null);
            setNotice({
              text: t(saved.merged ? 'kiosk.app.account.want.raised' : 'kiosk.app.account.want.added', {
                name: saved.name,
                quantity: saved.desiredQuantity,
              }),
              severity: 'success',
            });
          }}
        />
      )}
      {account && <AccountIdleGuard timeoutSeconds={account.timeoutSeconds} onLost={lost} onSignOut={signOut} />}
      <Snackbar
        open={notice !== null}
        autoHideDuration={5000}
        onClose={(_, reason) => reason !== 'clickaway' && setNotice(null)}
        anchorOrigin={{ vertical: 'top', horizontal: 'center' }}
      >
        <Alert severity={notice?.severity ?? 'info'} variant="filled" onClose={() => setNotice(null)}>
          {notice?.text}
        </Alert>
      </Snackbar>
    </KioskAccountContext.Provider>
  );
}

/** For a screen's header: "Sign in", or the way to the account and out of it. */
export function AccountButtons() {
  const { t } = useTranslation();
  const { enabled, signedIn, openSignIn, openAccount, signOut } = useKioskAccount();
  if (!enabled) return null;
  if (!signedIn)
    return (
      <Button color="inherit" startIcon={<AccountCircleIcon />} onClick={openSignIn}>
        {t('kiosk.app.account.signIn')}
      </Button>
    );
  return (
    <>
      <Button color="inherit" startIcon={<AccountCircleIcon />} onClick={() => openAccount()}>
        {t('kiosk.app.account.mine')}
      </Button>
      <Button color="warning" variant="outlined" startIcon={<LogoutIcon />} onClick={signOut}>
        {t('kiosk.app.account.signOut')}
      </Button>
    </>
  );
}

function SignInDialog({
  forCard,
  onClose,
  onSignedIn,
}: {
  forCard?: string;
  onClose: () => void;
  onSignedIn: (account: KioskCustomerAccountDto) => void;
}) {
  const { t } = useTranslation();
  const [login, setLogin] = useState('');
  const [pin, setPin] = useState('');
  const signIn = useMutation({
    mutationFn: () => kioskApi.account.signIn(login.trim(), pin),
    gcTime: 0, // its answer is the account: don't keep it in the mutation cache
    onSuccess: onSignedIn,
    onError: () => setPin(''),
  });
  const code = signIn.error instanceof KioskApiError ? signIn.error.code : undefined;

  return (
    <Dialog open onClose={onClose} maxWidth="xs" fullWidth aria-labelledby="kiosk-sign-in">
      <Box
        component="form"
        autoComplete="off"
        onSubmit={(e) => {
          e.preventDefault();
          if (login.trim() && pin && !signIn.isPending) signIn.mutate();
        }}
      >
        <DialogTitle id="kiosk-sign-in">{t('kiosk.app.account.signInTitle')}</DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ pt: 1 }}>
            <Typography color="text.secondary">
              {forCard ? t('kiosk.app.account.signInForCard', { name: forCard }) : t('kiosk.app.account.signInBody')}
            </Typography>
            <TextField
              label={t('kiosk.app.account.login')}
              value={login}
              onChange={(e) => setLogin(e.target.value)}
              autoComplete="off"
              autoFocus
              inputProps={{ maxLength: 256, autoCapitalize: 'none', spellCheck: false }}
            />
            <PinField label={t('kiosk.app.account.pin')} value={pin} onChange={setPin} />
            {signIn.isError && (
              <Alert severity="warning">
                {code === 'bad-login'
                  ? t('kiosk.app.account.badLogin')
                  : code === 'too-many'
                    ? t('kiosk.app.account.tooMany')
                    : signIn.error.message}
              </Alert>
            )}
            <Typography variant="body2" color="text.secondary">
              {t('kiosk.app.account.noPin')}
            </Typography>
          </Stack>
        </DialogContent>
        <DialogActions sx={{ p: 2 }}>
          <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
          <Button type="submit" size="large" variant="contained" disabled={!login.trim() || !pin || signIn.isPending}>
            {t('kiosk.app.account.signIn')}
          </Button>
        </DialogActions>
      </Box>
    </Dialog>
  );
}

function AccountIdleGuard({ timeoutSeconds, onLost, onSignOut }: { timeoutSeconds: number; onLost: () => void; onSignOut: () => void }) {
  const { t } = useTranslation();
  const { left, stay } = useIdle({
    warnAfterMs: (timeoutSeconds - GRACE_SECONDS) * 1000,
    graceSeconds: GRACE_SECONDS,
    pingEveryMs: Math.min(30, timeoutSeconds / 3) * 1000,
    onPing: () =>
      void kioskApi.account.ping().catch((err: unknown) => {
        if (err instanceof KioskApiError && err.code === 'signed-out') onLost();
      }),
    onExpire: onSignOut,
  });
  return (
    <Dialog open={left !== null} onClose={stay} aria-labelledby="kiosk-account-idle">
      <DialogTitle id="kiosk-account-idle">{t('kiosk.app.account.idle.title')}</DialogTitle>
      <DialogContent>
        <Typography>{t('kiosk.app.account.idle.body', { count: left ?? 0 })}</Typography>
      </DialogContent>
      <DialogActions>
        <Button onClick={onSignOut}>{t('kiosk.app.account.signOut')}</Button>
        <Button variant="contained" size="large" onClick={stay} autoFocus>
          {t('kiosk.app.account.idle.stay')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
