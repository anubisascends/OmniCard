import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  AppBar,
  Box,
  Button,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControl,
  FormControlLabel,
  FormHelperText,
  FormLabel,
  IconButton,
  Paper,
  Radio,
  RadioGroup,
  Stack,
  TextField,
  Toolbar,
  Typography,
} from '@mui/material';
import CelebrationIcon from '@mui/icons-material/Celebration';
import CloseIcon from '@mui/icons-material/Close';
import { useTranslation } from 'react-i18next';
import type { KioskEventDto } from '../api/types';
import { useAvailability, useEventTimes } from '../components/events/EventParts';
import { useFormatters } from '../i18n/format';
import { AbandonedGuard } from './AbandonedGuard';
import { ACCOUNT_KEY, useKioskAccount } from './accountContext';
import { AccountButtons } from './KioskAccountProvider';
import { kioskApi, KioskApiError } from './kioskApi';

/** The store's upcoming events, shown on a screen's header while there are any. Signed-out customers see them too; a
 *  seat takes a customer account. */
export function EventsButton() {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const { signedIn } = useKioskAccount();
  const events = useQuery({ queryKey: ['kiosk-events'], queryFn: kioskApi.events, refetchInterval: 60_000 });
  if (!open && !events.data?.length) return null;
  return (
    <>
      <Button color="inherit" startIcon={<CelebrationIcon />} onClick={() => setOpen(true)}>
        {t('events.kiosk.button')}
      </Button>
      {open && <EventsDialog onClose={() => setOpen(false)} />}
      {/* A signed-in customer's own timer covers this screen; nobody's does while signed out. */}
      {open && !signedIn && <AbandonedGuard onAbandoned={() => setOpen(false)} />}
    </>
  );
}

function EventsDialog({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const { signedIn } = useKioskAccount();
  // Their own places are cached with the account, so signing out drops them.
  const events = useQuery({
    queryKey: signedIn ? [ACCOUNT_KEY, 'events'] : ['kiosk-events'],
    queryFn: signedIn ? kioskApi.account.events : kioskApi.events,
    refetchInterval: 30_000,
  });
  const [joining, setJoining] = useState<KioskEventDto | null>(null);
  const [leaving, setLeaving] = useState<KioskEventDto | null>(null);
  return (
    <Dialog fullScreen open onClose={onClose} aria-labelledby="kiosk-events">
      <AppBar position="sticky" color="default" elevation={1}>
        <Toolbar sx={{ gap: 2 }}>
          <CelebrationIcon color="primary" />
          <Typography id="kiosk-events" variant="h5" component="h1" sx={{ flexGrow: 1 }} noWrap>
            {t('events.kiosk.title')}
          </Typography>
          <AccountButtons />
          <IconButton onClick={onClose} aria-label={t('common.actions.close')}>
            <CloseIcon />
          </IconButton>
        </Toolbar>
      </AppBar>
      <Stack spacing={2} sx={{ p: 2, width: '100%', maxWidth: 1000, mx: 'auto' }}>
        {events.isLoading && (
          <Box sx={{ display: 'grid', placeItems: 'center', py: 6 }}>
            <CircularProgress />
          </Box>
        )}
        {events.isError && !events.data && <Alert severity="warning">{t('kiosk.app.error')}</Alert>}
        {events.data?.length === 0 && (
          <Typography variant="h6" component="p" color="text.secondary" sx={{ textAlign: 'center', py: 6 }}>
            {t('events.kiosk.empty')}
          </Typography>
        )}
        {events.data?.map((e) => (
          <EventCard key={e.id} event={e} onJoin={() => setJoining(e)} onLeave={() => setLeaving(e)} />
        ))}
      </Stack>
      {signedIn && joining && <JoinDialog event={joining} onClose={() => setJoining(null)} />}
      {signedIn && leaving && <LeaveDialog event={leaving} onClose={() => setLeaving(null)} />}
    </Dialog>
  );
}

/** What an event is, for the kiosk and the public page alike. */
function EventCard({ event: e, onJoin, onLeave }: { event: KioskEventDto; onJoin: () => void; onLeave: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const times = useEventTimes();
  const availability = useAvailability();
  const { enabled, signedIn, openSignIn } = useKioskAccount();
  const waiting = e.myStatus === 'Waitlisted';
  return (
    <Paper variant="outlined" component="article" aria-label={e.title} sx={{ p: 2 }}>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} alignItems={{ sm: 'flex-start' }}>
        <Box sx={{ flexGrow: 1, minWidth: 0 }}>
          <Typography variant="h6" component="h2">
            {e.title}
          </Typography>
          <Typography>{times.range(e)}</Typography>
          <Typography color="text.secondary">{[t(`events.types.${e.eventType}`), e.gameName].filter(Boolean).join(' · ')}</Typography>
          {e.description && <Typography sx={{ mt: 1, whiteSpace: 'pre-line' }}>{e.description}</Typography>}
          {e.myStatus && (
            <Alert severity={e.myStatus === 'PendingPayment' ? 'warning' : waiting ? 'info' : 'success'} sx={{ mt: 1.5 }}>
              {t(`events.kiosk.status.${e.myStatus}`, { when: times.at(e.myReservationExpiresAt, e.timeZone), position: e.myWaitlistPosition ?? '' })}
              {e.myPaid && ` ${t('events.kiosk.paidLeave')}`}
            </Alert>
          )}
        </Box>
        <Stack spacing={1} alignItems={{ sm: 'flex-end' }} sx={{ flexShrink: 0 }}>
          <Stack direction="row" spacing={1}>
            <Chip label={e.entryFee > 0 ? fmt.money(e.totalWithTax ?? e.entryFee) : t('events.kiosk.free')} />
            <Chip color={e.availability === 'Full' || e.availability === 'Waitlist' ? 'warning' : 'success'} variant="outlined" label={availability(e)} />
          </Stack>
          {e.myStatus ? (
            !e.myPaid && e.myStatus !== 'CheckedIn' && <Button onClick={onLeave}>{t(waiting ? 'events.kiosk.leaveWaitlist' : 'events.kiosk.leave')}</Button>
          ) : (
            enabled &&
            e.availability !== 'Full' &&
            (signedIn ? (
              <Button size="large" variant="contained" onClick={onJoin}>
                {t(e.availability === 'Waitlist' ? 'events.kiosk.joinWaitlist' : 'events.kiosk.signUp')}
              </Button>
            ) : (
              <Button size="large" variant="contained" onClick={openSignIn}>
                {t('events.kiosk.signIn')}
              </Button>
            ))
          )}
        </Stack>
      </Stack>
    </Paper>
  );
}

function useEventChange<T>(mutationFn: (value: T) => Promise<unknown>, onDone: () => void) {
  const qc = useQueryClient();
  const { signOut } = useKioskAccount();
  return useMutation({
    mutationFn,
    gcTime: 0,
    onSuccess: onDone,
    onError: (err) => {
      if (err instanceof KioskApiError && err.code === 'signed-out') signOut();
    },
    // Also after a refusal: the seats moved.
    onSettled: () => {
      void qc.invalidateQueries({ queryKey: [ACCOUNT_KEY] });
      void qc.invalidateQueries({ queryKey: ['kiosk-events'] });
    },
  });
}

/** Signing up: who for, their player id, and for a paid seat how. Paying at the counter is what's picked; store credit is
 *  only spent when the customer chooses it. */
function JoinDialog({ event: e, onClose }: { event: KioskEventDto; onClose: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const times = useEventTimes();
  const { account } = useKioskAccount();
  const [playerId, setPlayerId] = useState(e.lastPlayerId ?? '');
  const [pay, setPay] = useState<'counter' | 'credit'>('counter');
  const waitlist = e.availability === 'Waitlist';
  const total = e.totalWithTax ?? 0;
  const paid = !waitlist && e.entryFee > 0;
  const withCredit = paid && e.canPayWithCredit && pay === 'credit';
  const join = useEventChange(
    () => kioskApi.account.joinEvent(e.id, { playerId: playerId.trim() || null, payWithCredit: withCredit, expectedTotal: withCredit ? total : null }),
    onClose,
  );
  return (
    <Dialog open onClose={join.isPending ? undefined : onClose} fullWidth maxWidth="sm" aria-labelledby="kiosk-event-join">
      <DialogTitle id="kiosk-event-join">{e.title}</DialogTitle>
      <DialogContent>
        <Stack spacing={2}>
          <Typography>{times.range(e)}</Typography>
          {waitlist && <Alert severity="info">{t('events.kiosk.waitlistBody')}</Alert>}
          {account && (
            <Box>
              <Typography color="text.secondary">{t('events.kiosk.contact')}</Typography>
              <Typography fontWeight={600}>{account.name}</Typography>
              <Typography>{[account.contactEmail, account.contactPhone].filter(Boolean).join(' · ')}</Typography>
            </Box>
          )}
          <TextField
            label={t('events.kiosk.playerId')}
            value={playerId}
            onChange={(ev) => setPlayerId(ev.target.value)}
            autoComplete="off"
            inputProps={{ maxLength: 100, spellCheck: false }}
          />
          {paid && (
            <FormControl>
              <FormLabel id="kiosk-event-pay">{t('events.kiosk.how')}</FormLabel>
              <RadioGroup aria-labelledby="kiosk-event-pay" value={pay} onChange={(_, v) => setPay(v as typeof pay)}>
                <FormControlLabel value="counter" control={<Radio />} label={t('events.kiosk.counter')} />
                <FormHelperText sx={{ mt: 0 }}>{t('events.kiosk.counterHelp')}</FormHelperText>
                {e.canPayWithCredit && (
                  <>
                    <FormControlLabel value="credit" control={<Radio />} label={t('events.kiosk.credit', { amount: fmt.money(total) })} />
                    <FormHelperText sx={{ mt: 0 }}>{t('events.kiosk.creditHelp', { balance: fmt.money(account?.storeCreditBalance) })}</FormHelperText>
                  </>
                )}
              </RadioGroup>
            </FormControl>
          )}
          {join.isError && <Alert severity="warning">{join.error.message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions sx={{ p: 2 }}>
        <Button onClick={onClose} disabled={join.isPending}>
          {t('common.actions.cancel')}
        </Button>
        <Button size="large" variant="contained" disabled={join.isPending} onClick={() => join.mutate(undefined)}>
          {waitlist
            ? t('events.kiosk.joinWaitlist')
            : withCredit
              ? t('events.kiosk.payNow', { amount: fmt.money(total) })
              : t(paid ? 'events.kiosk.reserve' : 'events.kiosk.confirm')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function LeaveDialog({ event: e, onClose }: { event: KioskEventDto; onClose: () => void }) {
  const { t } = useTranslation();
  const leave = useEventChange(() => kioskApi.account.leaveEvent(e.id), onClose);
  return (
    <Dialog open onClose={onClose} aria-labelledby="kiosk-event-leave">
      <DialogTitle id="kiosk-event-leave">{t('events.kiosk.leaveConfirm', { title: e.title })}</DialogTitle>
      {leave.isError && (
        <DialogContent>
          <Alert severity="warning">{leave.error.message}</Alert>
        </DialogContent>
      )}
      <DialogActions sx={{ p: 2 }}>
        <Button size="large" onClick={onClose}>
          {t('events.kiosk.stay')}
        </Button>
        <Button size="large" color="warning" variant="contained" disabled={leave.isPending} onClick={() => leave.mutate(undefined)}>
          {t(e.myStatus === 'Waitlisted' ? 'events.kiosk.leaveWaitlist' : 'events.kiosk.leave')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
