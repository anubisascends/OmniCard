import { useState } from 'react';
import { Link as RouterLink, useNavigate, useParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Box, Button, CircularProgress, Paper, Snackbar, Stack, Typography } from '@mui/material';
import ArrowBackIcon from '@mui/icons-material/ArrowBack';
import { useTranslation } from 'react-i18next';
import { api, ApiError } from '../api/client';
import type { StoreEventDetailDto, StoreEventStatus } from '../api/types';
import { ChangeStatusDialog, KitsDialog, PrizesDialog } from '../components/events/EventDialogs';
import { EventEditorDialog } from '../components/events/EventEditorDialog';
import { EventRoster } from '../components/events/EventRoster';
import { EventStatusChip, EventSyncChip, useEventTimes } from '../components/events/EventParts';
import { useSite } from '../context/SiteContext';
import { usePermissions } from '../context/usePermissions';
import { useFormatters } from '../i18n/format';

/** One store event: its facts, what can be done with it now, and its roster. Sign-ups at the kiosk and payments at the
 *  register show up by themselves. */
export function EventPage() {
  const { t } = useTranslation();
  const id = Number(useParams<{ id: string }>().id);
  const detail = useQuery({ queryKey: ['event', id], queryFn: () => api.event(id), refetchInterval: 15_000, enabled: Number.isInteger(id) });
  return (
    <Box>
      <Button component={RouterLink} to="/events" startIcon={<ArrowBackIcon />} size="small" sx={{ mb: 1 }}>
        {t('events.detail.back')}
      </Button>
      {detail.data ? <Detail detail={detail.data} /> : detail.error ? <Alert severity="error">{detail.error.message}</Alert> : <CircularProgress />}
    </Box>
  );
}

function Detail({ detail }: { detail: StoreEventDetailDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const times = useEventTimes();
  const navigate = useNavigate();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const { sites, multiSite } = useSite();
  const { event } = detail;
  const canWrite = !multiSite || sites.find((s) => s.id === event.siteId)?.access === 'Write';
  const manage = canWrite && can('events.manage');
  const [editor, setEditor] = useState<'edit' | 'duplicate' | null>(null);
  const [changing, setChanging] = useState<StoreEventStatus | null>(null);
  const [kitsOpen, setKitsOpen] = useState(false);
  const [prizesOpen, setPrizesOpen] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);

  const show = (next: StoreEventDetailDto) => {
    qc.setQueryData(['event', event.id], next);
    void qc.invalidateQueries({ queryKey: ['events'] });
  };
  const canKits = canWrite && can('inventory.writeoff') && (event.status === 'InProgress' || event.status === 'Completed');
  const canPrizes = canWrite && can('sales.customers.credit') && event.status === 'Completed';
  /** Once it runs (or is done), the players' kits are asked about. */
  const moved = (next: StoreEventDetailDto) => {
    show(next);
    setChanging(null);
    if ((next.event.status === 'InProgress' || next.event.status === 'Completed') && next.kitsDue > 0 && can('inventory.writeoff')) setKitsOpen(true);
  };
  const act = useMutation({ mutationFn: (fn: () => Promise<StoreEventDetailDto>) => fn(), onSuccess: moved });
  const remove = useMutation({
    mutationFn: () => api.eventDelete(event.id),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['events'] });
      navigate('/events');
    },
  });
  const setStatus = (status: StoreEventStatus) => act.mutate(() => api.eventStatus(event.id, { status }));

  const refunds = detail.registrations.filter((r) => r.needsRefund).length;
  const open = event.status !== 'Completed' && event.status !== 'Cancelled';
  const error = act.error ?? remove.error;

  return (
    <Stack spacing={2}>
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
        <Typography variant="h4" component="h1" sx={{ mr: 1 }}>
          {event.title}
        </Typography>
        <EventStatusChip status={event.status} />
        <EventSyncChip event={event} />
        {manage && event.syncState === 'Failed' && (
          <Button size="small" disabled={act.isPending} onClick={() => act.mutate(() => api.eventSync(event.id))}>
            {t('events.sync.retry')}
          </Button>
        )}
      </Stack>

      {manage && (
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
          {event.status === 'Draft' && (
            <Button variant="contained" disabled={act.isPending} onClick={() => setChanging('Published')}>
              {t('events.detail.publish')}
            </Button>
          )}
          {event.status === 'Published' && (
            <Button variant="contained" disabled={act.isPending} onClick={() => setStatus('InProgress')}>
              {t('events.detail.start')}
            </Button>
          )}
          {event.status === 'InProgress' && (
            <Button variant="contained" onClick={() => setChanging('Completed')}>
              {t('events.detail.complete')}
            </Button>
          )}
          {event.status === 'Completed' && (
            <Button disabled={act.isPending} onClick={() => setStatus('InProgress')}>
              {t('events.detail.reopen')}
            </Button>
          )}
          {open && <Button onClick={() => setEditor('edit')}>{t('events.detail.edit')}</Button>}
          <Button onClick={() => setEditor('duplicate')}>{t('events.detail.duplicate')}</Button>
          {event.status === 'Published' && <Button onClick={() => setChanging('Draft')}>{t('events.detail.unpublish')}</Button>}
          {event.status === 'Draft' && (
            <Button
              color="error"
              disabled={remove.isPending}
              onClick={() => confirm(t('events.detail.deleteConfirm', { title: event.title })) && remove.mutate()}
            >
              {t('events.detail.delete')}
            </Button>
          )}
          {open && event.status !== 'Draft' && (
            <Button color="error" onClick={() => setChanging('Cancelled')}>
              {t('events.detail.cancel')}
            </Button>
          )}
        </Stack>
      )}
      {error && <Alert severity={error instanceof ApiError && error.status === 409 ? 'warning' : 'error'}>{error.message}</Alert>}
      {refunds > 0 && <Alert severity="warning">{t('events.detail.refunds', { count: refunds })}</Alert>}

      <Paper variant="outlined" sx={{ p: 2 }}>
        <Typography fontWeight={600}>{times.range(event)}</Typography>
        <Typography color="text.secondary">
          {[
            t(`events.types.${event.eventType}`),
            event.gameName,
            multiSite ? event.siteName : null,
            event.entryFee > 0 ? (event.isTaxable ? t('events.plusTax', { fee: fmt.money(event.entryFee) }) : fmt.money(event.entryFee)) : t('events.free'),
          ]
            .filter(Boolean)
            .join(' · ')}
        </Typography>
        <Typography variant="body2" color="text.secondary">
          {[
            detail.checkInClosed ? t('events.detail.checkInClosed') : t('events.detail.checkInCloses', { when: times.at(event.checkInClosesAt, event.timeZone) }),
            event.entryFee > 0 ? t('events.detail.hold', { count: event.reservationHoldHours }) : null,
            event.linkedProductName ? t('events.detail.kit', { name: event.linkedProductName, stock: fmt.number(detail.kitsInStock) }) : null,
          ]
            .filter(Boolean)
            .join(' · ')}
        </Typography>
        {event.description && <Typography sx={{ mt: 1.5, whiteSpace: 'pre-line' }}>{event.description}</Typography>}
        {event.prizeSupportNotes && (
          <Box sx={{ mt: 1.5 }}>
            <Typography variant="subtitle2">{t('events.detail.prizes')}</Typography>
            <Typography variant="body2" sx={{ whiteSpace: 'pre-line' }}>
              {event.prizeSupportNotes}
            </Typography>
          </Box>
        )}
      </Paper>

      <EventRoster
        detail={detail}
        canWrite={canWrite}
        onChanged={show}
        onNotice={setNotice}
        actions={
          <>
            {canKits && detail.kitsDue > 0 && <Button onClick={() => setKitsOpen(true)}>{t('events.kits.button', { count: detail.kitsDue })}</Button>}
            {canPrizes && (
              <Button variant="contained" onClick={() => setPrizesOpen(true)}>
                {t('events.prizes.button')}
              </Button>
            )}
          </>
        }
      />

      {editor && (
        <EventEditorDialog
          siteId={event.siteId}
          event={event}
          duplicate={editor === 'duplicate'}
          laterInSeries={detail.laterInSeries}
          onClose={() => setEditor(null)}
          onSaved={(ids) => {
            const copy = editor === 'duplicate';
            setEditor(null);
            if (copy) navigate(`/events/${ids[0]}`);
          }}
        />
      )}
      {changing && <ChangeStatusDialog detail={detail} status={changing} onClose={() => setChanging(null)} onDone={moved} />}
      {kitsOpen && (
        <KitsDialog
          detail={detail}
          onClose={() => setKitsOpen(false)}
          onDone={(r) => {
            setKitsOpen(false);
            show(r.detail);
            setNotice(t('events.kits.done', { count: r.count }));
          }}
        />
      )}
      {prizesOpen && (
        <PrizesDialog
          detail={detail}
          onClose={() => setPrizesOpen(false)}
          onDone={(r) => {
            setPrizesOpen(false);
            show(r.detail);
            void qc.invalidateQueries({ queryKey: ['customers'] });
            setNotice(t('events.prizes.done', { count: r.count }));
          }}
        />
      )}
      <Snackbar open={notice !== null} autoHideDuration={5000} onClose={(_, reason) => reason !== 'clickaway' && setNotice(null)}>
        <Alert severity="success" variant="filled" onClose={() => setNotice(null)}>
          {notice}
        </Alert>
      </Snackbar>
    </Stack>
  );
}
