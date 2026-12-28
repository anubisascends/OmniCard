import { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, Chip, IconButton, InputAdornment, MenuItem, Paper, Stack, TextField, Tooltip, Typography } from '@mui/material';
import ContentCopyIcon from '@mui/icons-material/ContentCopy';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { GoogleCalendarStatusDto } from '../../api/types';
import { copyToClipboard } from '../../lib/exportFormats';
import { SelectField } from '../SelectField';

/** Settings ▸ Google Calendar: the store's own OAuth client, the sign-in, and which calendar events are copied to. The
 *  saved secret never comes back from the server; an empty box keeps it. */
export function GoogleCalendarCard() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const [params] = useSearchParams();
  // Google sent the administrator back here.
  const outcome = params.get('google');
  const status = useQuery({ queryKey: ['google-calendar'], queryFn: api.googleCalendar });
  const [clientId, setClientId] = useState('');
  const [secret, setSecret] = useState('');
  useEffect(() => {
    if (status.data) setClientId(status.data.clientId ?? '');
  }, [status.data]);
  const usable = !!status.data?.connected && !status.data.needsReconnect;
  const calendars = useQuery({ queryKey: ['google-calendars'], queryFn: api.googleCalendars, enabled: usable });

  const shown = (next: GoogleCalendarStatusDto) => {
    qc.setQueryData(['google-calendar'], next);
    void qc.invalidateQueries({ queryKey: ['event-settings'] });
  };
  const save = useMutation({
    mutationFn: () => api.googleCalendarClient(clientId.trim(), secret.trim() || null),
    onSuccess: (next) => {
      setSecret('');
      shown(next);
    },
  });
  const connect = useMutation({ mutationFn: api.googleCalendarConnect, onSuccess: ({ url }) => window.location.assign(url) });
  const disconnect = useMutation({
    mutationFn: api.googleCalendarDisconnect,
    onSuccess: (next) => {
      qc.removeQueries({ queryKey: ['google-calendars'] });
      shown(next);
    },
  });
  const pick = useMutation({ mutationFn: api.googleCalendarPick, onSuccess: shown });

  if (status.isError) return <Alert severity="error">{status.error.message}</Alert>;
  if (!status.data) return null;
  const data = status.data;
  const dirty = clientId.trim() !== (data.clientId ?? '') || secret !== '';
  const error = save.error ?? connect.error ?? disconnect.error ?? pick.error ?? calendars.error;

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 720 }}>
      <Stack spacing={2}>
        <Stack direction="row" spacing={1} alignItems="center">
          <Typography variant="h6">{t('events.google.title')}</Typography>
          <Chip size="small" color={usable ? 'success' : 'default'} label={t(usable ? 'events.google.connected' : 'events.google.notConnected')} />
        </Stack>
        <Typography variant="body2" color="text.secondary">
          {t('events.google.intro')}
        </Typography>
        {outcome === 'failed' && !usable && <Alert severity="error">{t('events.google.failed')}</Alert>}
        {outcome === 'connected' && usable && <Alert severity="success">{t('events.google.ok')}</Alert>}
        {data.needsReconnect && <Alert severity="warning">{t('events.google.needsReconnect')}</Alert>}
        {data.failed > 0 && !data.needsReconnect && <Alert severity="warning">{t('events.google.failedEvents', { count: data.failed })}</Alert>}
        {data.pending > 0 && <Alert severity="info">{t('events.google.pending', { count: data.pending })}</Alert>}

        <Typography variant="body2">{t('events.google.steps')}</Typography>
        <TextField
          size="small"
          value={data.redirectUri}
          slotProps={{
            htmlInput: { 'aria-label': t('events.google.steps') },
            input: {
              readOnly: true,
              endAdornment: (
                <InputAdornment position="end">
                  <Tooltip title={t('events.google.copyUri')}>
                    <IconButton size="small" aria-label={t('events.google.copyUri')} onClick={() => void copyToClipboard(data.redirectUri)}>
                      <ContentCopyIcon fontSize="small" />
                    </IconButton>
                  </Tooltip>
                </InputAdornment>
              ),
            },
          }}
        />
        <TextField
          label={t('events.google.clientId')}
          value={clientId}
          onChange={(e) => setClientId(e.target.value)}
          slotProps={{ htmlInput: { maxLength: 300, spellCheck: false, autoComplete: 'off' } }}
        />
        <TextField
          type="password"
          label={t('events.google.clientSecret')}
          helperText={t(data.hasClientSecret ? 'events.google.secretSaved' : 'events.google.secretHelp')}
          value={secret}
          onChange={(e) => setSecret(e.target.value)}
          slotProps={{ htmlInput: { maxLength: 300, autoComplete: 'new-password' } }}
        />
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
          <Button variant={dirty ? 'contained' : 'outlined'} disabled={!dirty || !clientId.trim() || save.isPending} onClick={() => save.mutate()}>
            {t('events.google.save')}
          </Button>
          <Button
            variant={dirty || usable ? 'outlined' : 'contained'}
            disabled={dirty || !data.clientId || !data.hasClientSecret || connect.isPending}
            onClick={() => connect.mutate()}
          >
            {t(data.connected ? 'events.google.reconnect' : 'events.google.connect')}
          </Button>
          {data.connected && (
            <Button color="warning" disabled={disconnect.isPending} onClick={() => confirm(t('events.google.disconnectConfirm')) && disconnect.mutate()}>
              {t('events.google.disconnect')}
            </Button>
          )}
        </Stack>
        {usable && calendars.data && (
          <SelectField
            label={t('events.google.calendar')}
            helperText={t(data.calendarId ? 'events.google.calendarHelp' : 'events.google.noCalendar')}
            value={data.calendarId ?? ''}
            disabled={pick.isPending}
            onChange={(e) => pick.mutate(e.target.value)}
          >
            {data.calendarId && !calendars.data.some((c) => c.id === data.calendarId) && (
              <MenuItem value={data.calendarId}>{data.calendarName ?? data.calendarId}</MenuItem>
            )}
            {calendars.data.map((c) => (
              <MenuItem key={c.id} value={c.id}>
                {c.name}
              </MenuItem>
            ))}
          </SelectField>
        )}
        {error && <Alert severity="error">{error.message}</Alert>}
      </Stack>
    </Paper>
  );
}
