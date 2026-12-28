import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Autocomplete, Button, FormControlLabel, FormHelperText, Paper, Stack, Switch, TextField, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { EventSettingsDto } from '../../api/types';

const ZONES = Intl.supportedValuesOf('timeZone');

/** Settings ▸ Events. */
export function EventSettingsCard() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const settings = useQuery({ queryKey: ['event-settings'], queryFn: api.eventSettings });
  const [draft, setDraft] = useState<EventSettingsDto | null>(null);
  const [hold, setHold] = useState('');
  const save = useMutation({
    mutationFn: api.eventSettingsUpdate,
    onSuccess: (saved) => qc.setQueryData(['event-settings'], saved),
  });
  useEffect(() => {
    if (!settings.data) return;
    setDraft(settings.data);
    setHold(String(settings.data.reservationHoldHours));
  }, [settings.data]);

  if (settings.isError) return <Alert severity="error">{settings.error.message}</Alert>;
  if (!draft || !settings.data) return null;
  const next = { ...draft, reservationHoldHours: Number(hold) };
  const dirty = JSON.stringify(next) !== JSON.stringify(settings.data);
  const change = (patch: Partial<EventSettingsDto>) => {
    save.reset();
    setDraft({ ...draft, ...patch });
  };
  const toggle = (key: 'showOnKiosk' | 'showOnPublicPage', label: string, help: string) => (
    <div>
      <FormControlLabel control={<Switch checked={draft[key]} onChange={(e) => change({ [key]: e.target.checked })} />} label={label} />
      <FormHelperText sx={{ mt: 0 }}>{help}</FormHelperText>
    </div>
  );

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 720 }}>
      <Stack spacing={2}>
        <Typography variant="h6">{t('events.settings.title')}</Typography>
        <Typography variant="body2" color="text.secondary">
          {t('events.settings.intro')}
        </Typography>
        <Autocomplete
          options={draft.timeZoneId && !ZONES.includes(draft.timeZoneId) ? [draft.timeZoneId, ...ZONES] : ZONES}
          value={draft.timeZoneId}
          onChange={(_, timeZoneId) => change({ timeZoneId })}
          renderInput={(params) => (
            <TextField {...params} label={t('events.settings.zone')} helperText={t('events.settings.zoneHelp', { zone: draft.serverTimeZone })} />
          )}
        />
        <TextField
          label={t('events.settings.hold')}
          helperText={t('events.settings.holdHelp')}
          value={hold}
          onChange={(e) => {
            save.reset();
            setHold(e.target.value.replace(/\D/g, ''));
          }}
          slotProps={{ htmlInput: { inputMode: 'numeric' } }}
        />
        {toggle('showOnKiosk', t('events.settings.kiosk'), t('events.settings.kioskHelp'))}
        {toggle('showOnPublicPage', t('events.settings.public'), t('events.settings.publicHelp'))}
        {save.isError && <Alert severity="error">{save.error.message}</Alert>}
        {save.isSuccess && !dirty && <Alert severity="success">{t('events.settings.saved')}</Alert>}
        <div>
          <Button variant="contained" disabled={!dirty || !(Number(hold) >= 1) || save.isPending} onClick={() => save.mutate(next)}>
            {t('common.actions.save')}
          </Button>
        </div>
      </Stack>
    </Paper>
  );
}
