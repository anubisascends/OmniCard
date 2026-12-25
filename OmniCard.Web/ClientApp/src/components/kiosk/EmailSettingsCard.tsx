import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, Chip, FormControlLabel, Paper, Stack, Switch, TextField, Typography } from '@mui/material';
import { api } from '../../api/client';
import type { EmailSettingsDto } from '../../api/types';

type Draft = Omit<EmailSettingsDto, 'hasPassword' | 'configured'>;

const draftOf = ({ host, port, useTls, username, fromAddress, fromName }: EmailSettingsDto): Draft => ({
  host,
  port,
  useTls,
  username,
  fromAddress,
  fromName,
});

/** The store's mail server, which sends customers the code to set their kiosk PIN with. The saved password never comes
 *  back from the server; an empty box keeps it. */
export function EmailSettingsCard() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const settings = useQuery({ queryKey: ['email-settings'], queryFn: api.emailSettings });
  const [draft, setDraft] = useState<Draft | null>(null);
  const [password, setPassword] = useState('');
  const [testTo, setTestTo] = useState('');

  useEffect(() => {
    if (settings.data) setDraft(draftOf(settings.data));
  }, [settings.data]);

  const test = useMutation({ mutationFn: () => api.emailTest(testTo.trim()) });
  const save = useMutation({
    mutationFn: (body: Draft) => api.emailSettingsUpdate({ ...body, password: password || null }),
    onSuccess: (saved) => {
      qc.setQueryData(['email-settings'], saved);
      setPassword('');
      test.reset();
    },
  });

  if (settings.isError) return <Alert severity="error">{settings.error.message}</Alert>;
  if (!settings.data || !draft) return null;
  const data = settings.data;
  const dirty = password !== '' || JSON.stringify(draft) !== JSON.stringify(draftOf(data));
  const update = (patch: Partial<Draft>) => {
    save.reset();
    setDraft({ ...draft, ...patch });
  };
  const text = (key: 'host' | 'username' | 'fromAddress' | 'fromName', helperText?: string) => (
    <TextField
      label={t(`kiosk.email.${key}`)}
      helperText={helperText}
      value={draft[key] ?? ''}
      onChange={(e) => update({ [key]: e.target.value })}
      inputProps={{ maxLength: 256, spellCheck: false, autoComplete: 'off' }}
    />
  );

  return (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Stack spacing={2}>
        <Stack direction="row" spacing={1} alignItems="center">
          <Typography variant="h6">{t('kiosk.email.title')}</Typography>
          <Chip
            size="small"
            color={data.configured ? 'success' : 'default'}
            label={data.configured ? t('kiosk.email.configured') : t('kiosk.email.notConfigured')}
          />
        </Stack>
        <Typography variant="body2" color="text.secondary">
          {t('kiosk.email.intro')}
        </Typography>
        {text('host', t('kiosk.email.hostHelp'))}
        <TextField
          type="number"
          label={t('kiosk.email.port')}
          value={draft.port}
          onChange={(e) => update({ port: Number(e.target.value) || 0 })}
          inputProps={{ min: 1, max: 65535 }}
          sx={{ maxWidth: 160 }}
        />
        <FormControlLabel
          control={<Switch checked={draft.useTls} onChange={(e) => update({ useTls: e.target.checked })} />}
          label={t('kiosk.email.useTls')}
        />
        {!draft.useTls && <Alert severity="warning">{t('kiosk.email.noTls')}</Alert>}
        {text('username')}
        <TextField
          type="password"
          label={t('kiosk.email.password')}
          helperText={data.hasPassword ? t('kiosk.email.passwordSaved') : t('kiosk.email.passwordHelp')}
          value={password}
          onChange={(e) => {
            save.reset();
            setPassword(e.target.value);
          }}
          // Keeps password managers from offering the sign-in password here.
          inputProps={{ autoComplete: 'new-password' }}
        />
        {text('fromAddress')}
        {text('fromName', t('kiosk.email.fromNameHelp'))}
        {save.isError && <Alert severity="error">{save.error.message}</Alert>}
        {save.isSuccess && !dirty && <Alert severity="success">{t('kiosk.email.saved')}</Alert>}
        <Stack direction="row" spacing={1}>
          <Button variant="contained" disabled={!dirty || save.isPending} onClick={() => save.mutate(draft)}>
            {t('kiosk.email.save')}
          </Button>
        </Stack>
        {data.configured && !dirty && (
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
            <TextField size="small" label={t('kiosk.email.testTo')} value={testTo} onChange={(e) => setTestTo(e.target.value)} sx={{ flex: 1 }} />
            <Button disabled={!testTo.trim() || test.isPending} onClick={() => test.mutate()}>
              {t('kiosk.email.test')}
            </Button>
          </Stack>
        )}
        {test.isError && <Alert severity="error">{test.error.message}</Alert>}
        {test.data && (
          <Alert severity={test.data.sent ? 'success' : 'error'}>
            {test.data.sent ? t('kiosk.email.testSent') : t('kiosk.email.testFailed', { error: test.data.error })}
          </Alert>
        )}
      </Stack>
    </Paper>
  );
}
