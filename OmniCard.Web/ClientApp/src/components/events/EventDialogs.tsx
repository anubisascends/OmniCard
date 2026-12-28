import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  IconButton,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import PersonAddIcon from '@mui/icons-material/PersonAdd';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { CustomerDto, EventActionResultDto, EventRegistrationDto, StoreEventDetailDto, StoreEventStatus } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { NewCustomerDialog } from '../counter/CounterCart';

/** Publishing, unpublishing, completing or cancelling: what it does, and whether the later dates of the series go along. */
export function ChangeStatusDialog({
  detail,
  status,
  onClose,
  onDone,
}: {
  detail: StoreEventDetailDto;
  status: StoreEventStatus;
  onClose: () => void;
  onDone: (detail: StoreEventDetailDto) => void;
}) {
  const { t } = useTranslation();
  const [following, setFollowing] = useState(false);
  const [reason, setReason] = useState('');
  const cancelling = status === 'Cancelled';
  const change = useMutation({
    mutationFn: () => api.eventStatus(detail.event.id, { status, following, reason: reason.trim() || null }),
    onSuccess: onDone,
  });
  return (
    <Dialog open onClose={change.isPending ? undefined : onClose} fullWidth maxWidth="sm" aria-labelledby="event-status">
      <DialogTitle id="event-status">{t(`events.change.${status}.title`)}</DialogTitle>
      <DialogContent>
        <Stack spacing={2}>
          <Typography>{t(`events.change.${status}.body`)}</Typography>
          {detail.laterInSeries > 0 && status !== 'Completed' && (
            <FormControlLabel
              control={<Checkbox checked={following} onChange={(e) => setFollowing(e.target.checked)} />}
              label={t('events.change.following', { count: detail.laterInSeries })}
            />
          )}
          {cancelling && (
            <TextField label={t('events.change.reason')} value={reason} onChange={(e) => setReason(e.target.value)} slotProps={{ htmlInput: { maxLength: 200 } }} />
          )}
          {change.isError && <Alert severity="error">{change.error.message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={change.isPending}>
          {t('events.change.keep')}
        </Button>
        <Button variant="contained" color={cancelling ? 'error' : 'primary'} disabled={change.isPending} onClick={() => change.mutate()}>
          {t(`events.change.${status}.title`)}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** Signs a customer up by hand. */
export function SignUpDialog({
  detail,
  onClose,
  onDone,
}: {
  detail: StoreEventDetailDto;
  onClose: () => void;
  onDone: (detail: StoreEventDetailDto) => void;
}) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const { event } = detail;
  const customers = useQuery({ queryKey: ['customers'], queryFn: api.customers });
  const [customer, setCustomer] = useState<CustomerDto | null>(null);
  const [playerId, setPlayerId] = useState('');
  const [adding, setAdding] = useState(false);
  const signUp = useMutation({
    mutationFn: () => api.eventRegister(event.id, { customerId: customer!.id, playerId: playerId.trim() || null }),
    onSuccess: onDone,
  });
  return (
    <Dialog open onClose={signUp.isPending ? undefined : onClose} fullWidth maxWidth="sm" aria-labelledby="event-sign-up">
      <DialogTitle id="event-sign-up">{t('events.signUp.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <Stack direction="row" spacing={1} alignItems="flex-start">
            <Autocomplete
              sx={{ flexGrow: 1 }}
              options={customers.data ?? []}
              loading={customers.isLoading}
              value={customer}
              onChange={(_, c) => {
                signUp.reset();
                setCustomer(c);
              }}
              getOptionLabel={(c) => c.name}
              getOptionKey={(c) => c.id}
              isOptionEqualToValue={(a, b) => a.id === b.id}
              filterOptions={(options, { inputValue }) => {
                const q = inputValue.trim().toLowerCase();
                return options.filter((c) => [c.name, c.email, c.phone].some((v) => v?.toLowerCase().includes(q))).slice(0, 100);
              }}
              renderOption={(props, c) => (
                <li {...props} key={c.id}>
                  <Box>
                    <Typography variant="body2">{c.name}</Typography>
                    <Typography variant="caption" color="text.secondary">
                      {[c.phone, c.email].filter(Boolean).join(' · ')}
                    </Typography>
                  </Box>
                </li>
              )}
              renderInput={(params) => (
                <TextField {...params} autoFocus label={t('events.signUp.customer')} helperText={t('events.signUp.customerHint')} />
              )}
            />
            <Tooltip title={t('counter.cart.newCustomer')}>
              <IconButton onClick={() => setAdding(true)} aria-label={t('counter.cart.newCustomer')}>
                <PersonAddIcon />
              </IconButton>
            </Tooltip>
          </Stack>
          <TextField
            label={t('events.signUp.playerId')}
            value={playerId}
            onChange={(e) => setPlayerId(e.target.value)}
            slotProps={{ htmlInput: { maxLength: 100, autoComplete: 'off' } }}
          />
          {event.availability === 'Waitlist' ? (
            <Alert severity="info">{t('events.signUp.waitlist')}</Alert>
          ) : (
            event.entryFee > 0 && <Alert severity="info">{t('events.signUp.paid')}</Alert>
          )}
          {signUp.isError && <Alert severity="warning">{signUp.error.message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={signUp.isPending}>
          {t('common.actions.cancel')}
        </Button>
        <Button variant="contained" disabled={!customer || signUp.isPending} onClick={() => signUp.mutate()}>
          {t('events.signUp.submit')}
        </Button>
      </DialogActions>
      <NewCustomerDialog
        open={adding}
        onClose={() => setAdding(false)}
        onCreated={(c) => {
          setAdding(false);
          setCustomer(c);
          void qc.invalidateQueries({ queryKey: ['customers'] });
        }}
      />
    </Dialog>
  );
}

/** Takes a player off. One who paid is refunded on their order (which takes them off), or removed with the fee kept. */
export function RemovePlayerDialog({
  eventId,
  player,
  onOpenOrder,
  onClose,
  onDone,
}: {
  eventId: number;
  player: EventRegistrationDto;
  onOpenOrder?: () => void;
  onClose: () => void;
  onDone: (detail: StoreEventDetailDto) => void;
}) {
  const { t } = useTranslation();
  const paid = player.paymentStatus === 'Paid';
  const [keepFee, setKeepFee] = useState(false);
  const [reason, setReason] = useState('');
  const remove = useMutation({
    mutationFn: () => api.eventCancelRegistration(eventId, player.id, { withoutRefund: paid && keepFee, reason: reason.trim() || null }),
    onSuccess: onDone,
  });
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="sm" aria-labelledby="event-remove">
      <DialogTitle id="event-remove">{t('events.remove.title', { name: player.customerName })}</DialogTitle>
      <DialogContent>
        <Stack spacing={2}>
          <Typography>{paid ? t('events.remove.paid', { id: player.orderId }) : t('events.remove.body')}</Typography>
          {paid && (
            <>
              <FormControlLabel
                control={<Checkbox checked={keepFee} onChange={(e) => setKeepFee(e.target.checked)} />}
                label={t('events.remove.withoutRefund')}
              />
              {keepFee && (
                <TextField label={t('events.change.reason')} value={reason} onChange={(e) => setReason(e.target.value)} slotProps={{ htmlInput: { maxLength: 200 } }} />
              )}
            </>
          )}
          {remove.isError && <Alert severity="warning">{remove.error.message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        {paid && onOpenOrder && <Button onClick={onOpenOrder}>{t('events.remove.openOrder')}</Button>}
        <Button color="error" variant="contained" disabled={(paid && !keepFee) || remove.isPending} onClick={() => remove.mutate()}>
          {t('events.remove.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** Takes one kit per player who has none yet out of inventory. */
export function KitsDialog({
  detail,
  onClose,
  onDone,
}: {
  detail: StoreEventDetailDto;
  onClose: () => void;
  onDone: (result: EventActionResultDto) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const short = detail.kitsInStock < detail.kitsDue;
  const give = useMutation({ mutationFn: () => api.eventKits(detail.event.id), onSuccess: onDone });
  return (
    <Dialog open onClose={give.isPending ? undefined : onClose} fullWidth maxWidth="sm" aria-labelledby="event-kits">
      <DialogTitle id="event-kits">{t('events.kits.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2}>
          <Typography>{t('events.kits.body', { count: detail.kitsDue, name: detail.event.linkedProductName ?? '' })}</Typography>
          {short && <Alert severity="warning">{t('events.kits.short', { stock: fmt.number(detail.kitsInStock) })}</Alert>}
          {give.isError && <Alert severity="error">{give.error.message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={give.isPending}>
          {t('events.kits.later')}
        </Button>
        <Button variant="contained" disabled={short || detail.kitsDue === 0 || give.isPending} onClick={() => give.mutate()}>
          {t('events.kits.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** Store credit for the winners of a completed event. */
export function PrizesDialog({
  detail,
  onClose,
  onDone,
}: {
  detail: StoreEventDetailDto;
  onClose: () => void;
  onDone: (result: EventActionResultDto) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [typed, setTyped] = useState<Record<number, string>>({});
  // As they were when the dialog opened: the server refuses a prize someone else gave meanwhile.
  const [players] = useState(() => detail.registrations.filter((r) => r.status === 'CheckedIn' || r.status === 'Registered'));
  const amountOf = (r: EventRegistrationDto) => Math.round((Number(typed[r.id]) || 0) * 100) / 100;
  const prizes = players.map((r) => ({ registrationId: r.id, amount: amountOf(r), previous: r.prizeCredit })).filter((p) => p.amount !== 0);
  const bad = players.some((r) => (typed[r.id] ?? '').trim() !== '' && !(Number(typed[r.id]) >= 0));
  const total = prizes.reduce((sum, p) => sum + p.amount, 0);
  const give = useMutation({ mutationFn: () => api.eventPrizes(detail.event.id, prizes), onSuccess: onDone });
  return (
    <Dialog open onClose={give.isPending ? undefined : onClose} fullWidth maxWidth="sm" aria-labelledby="event-prizes">
      <DialogTitle id="event-prizes">{t('events.prizes.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={1.5}>
          <Typography color="text.secondary">{t(players.length ? 'events.prizes.body' : 'events.prizes.nobody')}</Typography>
          {players.map((r) => (
            <Stack key={r.id} direction="row" spacing={2} alignItems="center">
              <Box sx={{ flexGrow: 1, minWidth: 0 }}>
                <Typography noWrap>{r.customerName}</Typography>
                {r.prizeCredit > 0 && (
                  <Typography variant="caption" color="text.secondary">
                    {t('events.prizes.given', { amount: fmt.money(r.prizeCredit) })}
                  </Typography>
                )}
              </Box>
              <TextField
                size="small"
                value={typed[r.id] ?? ''}
                onChange={(e) => {
                  give.reset();
                  setTyped({ ...typed, [r.id]: e.target.value });
                }}
                sx={{ width: 120 }}
                slotProps={{ htmlInput: { inputMode: 'decimal', 'aria-label': t('events.prizes.amount', { name: r.customerName }) } }}
              />
            </Stack>
          ))}
          {give.isError && <Alert severity="warning">{give.error.message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={give.isPending}>
          {t('common.actions.cancel')}
        </Button>
        <Button variant="contained" disabled={bad || total <= 0 || give.isPending} onClick={() => give.mutate()}>
          {t('events.prizes.submit', { amount: fmt.money(total) })}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
