import { useState, type ReactNode } from 'react';
import { Link as RouterLink } from 'react-router-dom';
import { useMutation } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  IconButton,
  Link,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import EditIcon from '@mui/icons-material/Edit';
import PersonRemoveIcon from '@mui/icons-material/PersonRemove';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { EventRegistrationDto, StoreEventDetailDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useFormatters } from '../../i18n/format';
import { copyToClipboard } from '../../lib/exportFormats';
import { ROSTER_FILTERS, rosterRows, rosterText, type RosterFilter } from '../../lib/events';
import { OrderDetailDrawer } from '../dialogs/OrderDetailDrawer';
import { SelectField } from '../SelectField';
import { RemovePlayerDialog, SignUpDialog } from './EventDialogs';
import { useEventTimes } from './EventParts';

const STATUS_COLORS: Record<string, 'default' | 'success' | 'warning' | 'info'> = {
  CheckedIn: 'success',
  Registered: 'info',
  PendingPayment: 'warning',
};

/** Who signed up: checking them in, taking them off, seating the waitlist, and exporting the list. */
export function EventRoster({
  detail,
  canWrite,
  actions,
  onChanged,
  onNotice,
}: {
  detail: StoreEventDetailDto;
  canWrite: boolean;
  actions?: ReactNode;
  onChanged: (detail: StoreEventDetailDto) => void;
  onNotice: (text: string) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const times = useEventTimes();
  const { can } = usePermissions();
  const { event } = detail;
  const door = canWrite && can('events.checkin');
  const running = event.status === 'Published' || event.status === 'InProgress';
  const [filter, setFilter] = useState<RosterFilter>('all');
  const [search, setSearch] = useState('');
  const [signingUp, setSigningUp] = useState(false);
  const [removing, setRemoving] = useState<EventRegistrationDto | null>(null);
  const [orderId, setOrderId] = useState<number | null>(null);
  const [editing, setEditing] = useState<{ id: number; value: string } | null>(null);

  const act = useMutation({
    mutationFn: (fn: () => Promise<StoreEventDetailDto>) => fn(),
    onSuccess: (next) => {
      onChanged(next);
      setEditing(null);
    },
  });
  const release = useMutation({
    mutationFn: () => api.eventRelease(event.id),
    onSuccess: (r) => {
      onChanged(r.detail);
      onNotice(t('events.roster.released', { count: r.count }));
    },
  });
  const csv = useMutation({ mutationFn: () => api.eventRosterCsv(event.id) });
  const rows = rosterRows(detail.registrations, filter, search);
  const unclaimed = rosterRows(detail.registrations, 'notCheckedIn').length;
  const error = act.error ?? release.error ?? csv.error;
  const busy = act.isPending || release.isPending;

  return (
    <Paper variant="outlined" component="section" aria-label={t('events.roster.title')} sx={{ p: 2 }}>
      <Stack spacing={2}>
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
          <Typography variant="h6" component="h2" sx={{ flexGrow: 1 }}>
            {t('events.roster.title')}{' '}
            <Typography component="span" color="text.secondary">
              {event.maxSlots == null
                ? t('events.seatsUnlimited', { taken: fmt.number(event.seatsTaken) })
                : t('events.seatsOf', { taken: fmt.number(event.seatsTaken), max: fmt.number(event.maxSlots) })}
            </Typography>
          </Typography>
          {actions}
          {door && running && (
            <Button variant="outlined" onClick={() => setSigningUp(true)} disabled={event.availability === 'Full'}>
              {t('events.roster.signUp')}
            </Button>
          )}
        </Stack>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} alignItems={{ sm: 'center' }} flexWrap="wrap" useFlexGap>
          <SelectField size="small" label={t('events.roster.show')} value={filter} onChange={(e) => setFilter(e.target.value as RosterFilter)} sx={{ minWidth: 180 }}>
            {ROSTER_FILTERS.map((f) => (
              <MenuItem key={f} value={f}>
                {t(`events.roster.filters.${f}`)}
              </MenuItem>
            ))}
          </SelectField>
          <TextField size="small" label={t('events.roster.search')} value={search} onChange={(e) => setSearch(e.target.value)} sx={{ flex: 1, maxWidth: 320 }} />
          <Box sx={{ flexGrow: 1 }} />
          {door && running && (
            <Tooltip title={detail.checkInClosed ? '' : t('events.roster.releaseHint', { when: times.at(event.checkInClosesAt, event.timeZone) })}>
              <span>
                <Button
                  color="warning"
                  disabled={!detail.checkInClosed || unclaimed === 0 || busy}
                  onClick={() => confirm(t('events.roster.releaseConfirm')) && release.mutate()}
                >
                  {t('events.roster.release')}
                </Button>
              </span>
            </Tooltip>
          )}
          <Button
            disabled={detail.registrations.length === 0}
            onClick={() => void copyToClipboard(rosterText(detail.registrations)).then((ok) => ok && onNotice(t('events.roster.copied')))}
          >
            {t('events.roster.copy')}
          </Button>
          <Button disabled={detail.registrations.length === 0 || csv.isPending} onClick={() => csv.mutate()}>
            {t('events.roster.csv')}
          </Button>
        </Stack>
        {error && <Alert severity="warning">{error.message}</Alert>}
        {rows.length === 0 ? (
          <Typography color="text.secondary">{t(detail.registrations.length === 0 ? 'events.roster.empty' : 'events.roster.noMatch')}</Typography>
        ) : (
          <Box sx={{ overflowX: 'auto' }}>
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell>{t('events.roster.columns.player')}</TableCell>
                  <TableCell>{t('events.roster.columns.playerId')}</TableCell>
                  <TableCell>{t('events.roster.columns.payment')}</TableCell>
                  <TableCell>{t('events.roster.columns.status')}</TableCell>
                  <TableCell />
                </TableRow>
              </TableHead>
              <TableBody>
                {rows.map((r) => {
                  const active = ['PendingPayment', 'Registered', 'CheckedIn', 'Waitlisted'].includes(r.status);
                  return (
                    <TableRow key={r.id} hover>
                      <TableCell>
                        {r.customerName}
                        <Typography variant="caption" color="text.secondary" component="div">
                          {[r.email ?? r.phone, r.source === 'Kiosk' ? t('events.roster.atKiosk') : null].filter(Boolean).join(' · ')}
                        </Typography>
                      </TableCell>
                      <TableCell>
                        {editing?.id === r.id ? (
                          <TextField
                            autoFocus
                            size="small"
                            value={editing.value}
                            onChange={(e) => setEditing({ id: r.id, value: e.target.value })}
                            onKeyDown={(e) => {
                              if (e.key === 'Escape') setEditing(null);
                              if (e.key === 'Enter') act.mutate(() => api.eventPlayerId(event.id, r.id, editing.value.trim() || null));
                            }}
                            onBlur={() => {
                              if (act.isPending) return;
                              if (editing.value.trim() === (r.playerId ?? '')) setEditing(null);
                              else act.mutate(() => api.eventPlayerId(event.id, r.id, editing.value.trim() || null));
                            }}
                            slotProps={{ htmlInput: { maxLength: 100, 'aria-label': t('events.roster.editPlayerId') } }}
                          />
                        ) : (
                          <>
                            {r.playerId}
                            {door && active && (
                              <IconButton size="small" aria-label={t('events.roster.editPlayerId')} onClick={() => setEditing({ id: r.id, value: r.playerId ?? '' })}>
                                <EditIcon fontSize="inherit" />
                              </IconButton>
                            )}
                          </>
                        )}
                      </TableCell>
                      <TableCell>
                        {t(`events.roster.payment.${r.paymentStatus}`)}
                        {r.orderId != null && r.paymentStatus !== 'Unpaid' && can('sales.orders.view') && (
                          <>
                            {' · '}
                            <Link component="button" type="button" onClick={() => setOrderId(r.orderId!)}>
                              {t('events.roster.order', { id: r.orderId })}
                            </Link>
                          </>
                        )}
                        {r.reservationExpiresAt && r.status === 'PendingPayment' && (
                          <Typography variant="caption" color="text.secondary" component="div">
                            {t('events.roster.payBy', { when: times.at(r.reservationExpiresAt, event.timeZone) })}
                          </Typography>
                        )}
                      </TableCell>
                      <TableCell>
                        <Stack direction="row" spacing={0.5} flexWrap="wrap" useFlexGap>
                          <Chip
                            size="small"
                            color={STATUS_COLORS[r.status] ?? 'default'}
                            variant={active ? 'filled' : 'outlined'}
                            label={t(`events.roster.status.${r.status}`, { position: r.waitlistPosition ?? '' })}
                          />
                          {r.needsRefund && <Chip size="small" color="warning" label={t('events.roster.needsRefund')} />}
                          {r.kitGiven && <Chip size="small" variant="outlined" label={t('events.roster.kitGiven')} />}
                          {r.prizeCredit > 0 && (
                            <Chip size="small" variant="outlined" label={`${t('events.roster.columns.prize')} ${fmt.money(r.prizeCredit)}`} />
                          )}
                        </Stack>
                      </TableCell>
                      <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>
                        {r.status === 'PendingPayment' && r.orderId != null && canWrite && can('sales.counter.sell') && (
                          <Button size="small" component={RouterLink} to={`/counter?ticket=${r.orderId}`}>
                            {t('events.roster.pay')}
                          </Button>
                        )}
                        {door && running && (r.status === 'Registered' || r.status === 'NoShow') && (
                          <Button size="small" variant="outlined" disabled={busy} onClick={() => act.mutate(() => api.eventCheckIn(event.id, r.id, true))}>
                            {t('events.roster.checkIn')}
                          </Button>
                        )}
                        {door && running && r.status === 'CheckedIn' && (
                          <Button size="small" disabled={busy} onClick={() => act.mutate(() => api.eventCheckIn(event.id, r.id, false))}>
                            {t('events.roster.undo')}
                          </Button>
                        )}
                        {door && running && r.status === 'Waitlisted' && (event.spotsLeft == null || event.spotsLeft > 0) && (
                          <Button size="small" variant="outlined" disabled={busy} onClick={() => act.mutate(() => api.eventSeat(event.id, r.id))}>
                            {t('events.roster.seat')}
                          </Button>
                        )}
                        {door && active && running && (
                          <Tooltip title={t('events.roster.remove')}>
                            <IconButton size="small" aria-label={t('events.roster.remove')} onClick={() => setRemoving(r)}>
                              <PersonRemoveIcon fontSize="small" />
                            </IconButton>
                          </Tooltip>
                        )}
                      </TableCell>
                    </TableRow>
                  );
                })}
              </TableBody>
            </Table>
          </Box>
        )}
      </Stack>
      {signingUp && (
        <SignUpDialog
          detail={detail}
          onClose={() => setSigningUp(false)}
          onDone={(next) => {
            setSigningUp(false);
            onChanged(next);
          }}
        />
      )}
      {removing && (
        <RemovePlayerDialog
          eventId={event.id}
          player={removing}
          onOpenOrder={
            can('sales.orders.view')
              ? () => {
                  setOrderId(removing.orderId ?? null);
                  setRemoving(null);
                }
              : undefined
          }
          onClose={() => setRemoving(null)}
          onDone={(next) => {
            setRemoving(null);
            onChanged(next);
          }}
        />
      )}
      {orderId != null && <OrderDetailDrawer orderId={orderId} onClose={() => setOrderId(null)} />}
    </Paper>
  );
}
