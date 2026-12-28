import { useMemo, useState } from 'react';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  CircularProgress,
  Link,
  MenuItem,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { StoreEventDto } from '../api/types';
import { SelectField } from '../components/SelectField';
import { EventEditorDialog } from '../components/events/EventEditorDialog';
import { EventStatusChip, EventSyncChip, useEventTimes } from '../components/events/EventParts';
import { useSite } from '../context/SiteContext';
import { usePermissions } from '../context/usePermissions';
import { useFormatters } from '../i18n/format';

/** Sales ▸ Events: the store's tournaments, prereleases and open play. Each opens at `/events/:id` with its roster. */
export function EventsPage() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const times = useEventTimes();
  const navigate = useNavigate();
  const { can } = usePermissions();
  const { siteId, sites, multiSite } = useSite();
  const newSite = multiSite ? sites.find((s) => s.id === siteId && s.access === 'Write') : sites[0];
  const [when, setWhen] = useState<'upcoming' | 'past'>('upcoming');
  const [search, setSearch] = useState('');
  const [adding, setAdding] = useState(false);
  const [made, setMade] = useState(0);

  const list = useQuery({ queryKey: ['events', siteId ?? null, when], queryFn: () => api.events(siteId, when === 'past'), refetchInterval: 60_000 });
  const rows = useMemo(() => {
    const words = search.trim().toLowerCase().split(/\s+/).filter(Boolean);
    return (list.data ?? []).filter((e) => {
      const text = `${e.title} ${e.gameName ?? ''} ${t(`events.types.${e.eventType}`)} ${e.siteName}`.toLowerCase();
      return words.every((w) => text.includes(w));
    });
  }, [list.data, search, t]);

  return (
    <Box>
      <Typography variant="overline" color="text.secondary" component="div" sx={{ lineHeight: 1.6 }}>
        {t('nav.groups.sales')}
      </Typography>
      <Typography variant="h4" component="h1">
        {t('events.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
        {t('events.intro')}
      </Typography>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ mb: 2 }} alignItems={{ sm: 'center' }}>
        <SelectField size="small" label={t('events.show')} value={when} onChange={(e) => setWhen(e.target.value as typeof when)} sx={{ minWidth: 180 }}>
          <MenuItem value="upcoming">{t('events.upcoming')}</MenuItem>
          <MenuItem value="past">{t('events.past')}</MenuItem>
        </SelectField>
        <TextField size="small" label={t('events.search')} value={search} onChange={(e) => setSearch(e.target.value)} sx={{ flex: 1, maxWidth: 360 }} />
        <Box sx={{ flexGrow: 1 }} />
        {can('events.manage') && (
          <Button variant="contained" startIcon={<AddIcon />} disabled={!newSite} onClick={() => setAdding(true)}>
            {t('events.new')}
          </Button>
        )}
      </Stack>
      {can('events.manage') && multiSite && !newSite && (
        <Alert severity="info" sx={{ mb: 2 }}>
          {t('events.pickSite')}
        </Alert>
      )}
      {made > 1 && (
        <Alert severity="success" sx={{ mb: 2 }} onClose={() => setMade(0)}>
          {t('events.madeDates', { count: made })}
        </Alert>
      )}
      {list.isLoading ? (
        <CircularProgress />
      ) : list.error ? (
        <Alert severity="error">{list.error.message}</Alert>
      ) : rows.length === 0 ? (
        <Typography color="text.secondary">{t(search.trim() ? 'events.noMatch' : when === 'past' ? 'events.emptyPast' : 'events.empty')}</Typography>
      ) : (
        <Box sx={{ overflowX: 'auto' }}>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t('events.columns.when')}</TableCell>
                <TableCell>{t('events.columns.event')}</TableCell>
                {multiSite && <TableCell>{t('events.columns.site')}</TableCell>}
                <TableCell align="right">{t('events.columns.fee')}</TableCell>
                <TableCell>{t('events.columns.seats')}</TableCell>
                <TableCell>{t('events.columns.status')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {rows.map((e) => (
                <TableRow key={e.id} hover sx={{ cursor: 'pointer' }} onClick={() => navigate(`/events/${e.id}`)}>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>{times.range(e)}</TableCell>
                  <TableCell>
                    <Link component={RouterLink} to={`/events/${e.id}`} onClick={(ev) => ev.stopPropagation()} underline="hover">
                      {e.title}
                    </Link>
                    <Typography variant="caption" color="text.secondary" component="div">
                      {[t(`events.types.${e.eventType}`), e.gameName].filter(Boolean).join(' · ')}
                    </Typography>
                  </TableCell>
                  {multiSite && <TableCell>{e.siteName}</TableCell>}
                  <TableCell align="right">{e.entryFee > 0 ? fmt.money(e.entryFee) : t('events.free')}</TableCell>
                  <TableCell>
                    <Seats event={e} />
                  </TableCell>
                  <TableCell>
                    <Stack direction="row" spacing={0.5} flexWrap="wrap" useFlexGap>
                      <EventStatusChip status={e.status} />
                      <EventSyncChip event={e} />
                    </Stack>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </Box>
      )}
      {adding && newSite && (
        <EventEditorDialog
          siteId={newSite.id}
          onClose={() => setAdding(false)}
          onSaved={(ids) => {
            setAdding(false);
            if (ids.length === 1) navigate(`/events/${ids[0]}`);
            else setMade(ids.length);
          }}
        />
      )}
    </Box>
  );
}

function Seats({ event: e }: { event: StoreEventDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const more = [
    e.pending > 0 && t('events.unpaid', { count: e.pending }),
    e.checkedIn > 0 && t('events.checkedInCount', { count: e.checkedIn }),
    e.waitlisted > 0 && t('events.waiting', { count: e.waitlisted }),
  ].filter(Boolean);
  return (
    <>
      {e.maxSlots == null
        ? t('events.seatsUnlimited', { taken: fmt.number(e.seatsTaken) })
        : t('events.seatsOf', { taken: fmt.number(e.seatsTaken), max: fmt.number(e.maxSlots) })}
      {more.length > 0 && (
        <Typography variant="caption" color="text.secondary" component="div">
          {more.join(' · ')}
        </Typography>
      )}
    </>
  );
}
