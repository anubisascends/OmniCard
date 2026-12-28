import { Box, Chip, Paper, Stack, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { PublicEventDto } from '../api/types';
import { useAvailability, useEventTimes } from '../components/events/EventParts';
import { useFormatters } from '../i18n/format';

/** The store's upcoming events for anyone: reading only, customers sign up in the store. */
export function EventList({ events }: { events: PublicEventDto[] }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const times = useEventTimes();
  const availability = useAvailability();
  return (
    <Stack spacing={2}>
      <Box>
        <Typography variant="h5" component="h2">
          {t('events.public.title')}
        </Typography>
        <Typography color="text.secondary">{t('events.public.how')}</Typography>
      </Box>
      {events.map((e, i) => (
        <Paper key={i} variant="outlined" component="article" aria-label={e.title} sx={{ p: 2 }}>
          <Typography variant="h6" component="h3">
            {e.title}
          </Typography>
          <Typography>{times.range(e)}</Typography>
          <Typography color="text.secondary">
            {[t(`events.types.${e.eventType}`), e.game, e.publicLocationName].filter(Boolean).join(' · ')}
          </Typography>
          <Stack direction="row" spacing={1} sx={{ mt: 1 }}>
            <Chip label={e.entryFee > 0 ? fmt.money(e.entryFee) : t('events.free')} />
            <Chip variant="outlined" label={availability(e)} />
          </Stack>
          {e.description && <Typography sx={{ mt: 1, whiteSpace: 'pre-line' }}>{e.description}</Typography>}
        </Paper>
      ))}
    </Stack>
  );
}
