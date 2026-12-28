import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, Chip, Paper, Stack, TextField, Typography } from '@mui/material';
import OpenInNewIcon from '@mui/icons-material/OpenInNew';
import { api } from '../../api/client';
import type { SlabSettingsDto, SlabTestResultDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { PSA_TOKEN_URL } from '../../lib/slabs';

const MIN_DAYS = 1;
const MAX_DAYS = 365;

/**
 * Settings ▸ Slab Verification (PSA): how to get a PSA API token, saving it (encrypted on the server, which only ever
 * sends back its last characters) and testing it, and how long an answer is kept before PSA is asked again.
 */
export function SlabVerificationCard() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const canEdit = can('settings.edit');
  const settings = useQuery({ queryKey: ['slab-settings'], queryFn: api.slabSettings });
  const [token, setToken] = useState('');
  const [days, setDays] = useState('');

  const loaded = settings.data?.cacheDays;
  useEffect(() => {
    if (loaded != null) setDays(String(loaded));
  }, [loaded]);

  const apply = (s: SlabSettingsDto) => qc.setQueryData(['slab-settings'], s);
  const test = useMutation({ mutationFn: api.slabTest });
  const save = useMutation({
    mutationFn: () => api.slabSaveToken(token),
    onMutate: () => test.reset(),
    onSuccess: (s) => {
      apply(s);
      setToken('');
      test.mutate();
    },
  });
  const remove = useMutation({
    mutationFn: api.slabDeleteToken,
    onSuccess: (s) => {
      apply(s);
      test.reset();
    },
  });
  const saveDays = useMutation({ mutationFn: () => api.slabSaveSettings(Number(days)), onSuccess: apply });

  const data = settings.data;
  if (settings.error) return <Alert severity="error">{(settings.error as Error).message}</Alert>;
  if (!data) return null;
  const busy = save.isPending || remove.isPending || test.isPending;
  const daysOk = /^\d+$/.test(days.trim()) && Number(days) >= MIN_DAYS && Number(days) <= MAX_DAYS;
  const error = save.error ?? remove.error ?? test.error ?? saveDays.error;

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 640 }}>
      <Stack spacing={2}>
        <Stack direction="row" spacing={1} alignItems="center">
          <Typography variant="h6">{t('slabs.settings.title')}</Typography>
          <Chip
            size="small"
            color={data.configured ? 'success' : 'default'}
            label={data.configured ? t('slabs.settings.configured') : t('slabs.settings.notConfigured')}
          />
        </Stack>
        <Typography variant="body2" color="text.secondary">
          {t('slabs.settings.intro')}
        </Typography>

        <Stack component="ol" spacing={1.5} sx={{ m: 0, pl: 3 }}>
          <li>
            <Typography variant="body2" gutterBottom>
              {t('slabs.settings.step1')}
            </Typography>
            <Button variant="outlined" size="small" endIcon={<OpenInNewIcon />} href={PSA_TOKEN_URL} target="_blank" rel="noopener noreferrer">
              {t('slabs.settings.getToken')}
            </Button>
          </li>
          <li>
            <Typography variant="body2">{t('slabs.settings.step2')}</Typography>
          </li>
          <li>
            <Typography variant="body2" sx={{ mb: 1 }}>
              {t('slabs.settings.step3')}
            </Typography>
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
              <TextField
                size="small"
                type="password"
                fullWidth
                label={data.configured ? t('slabs.settings.replaceToken') : t('slabs.settings.token')}
                value={token}
                disabled={!canEdit}
                onChange={(e) => setToken(e.target.value)}
                // Keeps password managers from offering the sign-in password here.
                slotProps={{ htmlInput: { autoComplete: 'new-password', spellCheck: false } }}
              />
              <Button
                variant="contained"
                onClick={() => save.mutate()}
                disabled={!canEdit || !token.trim() || busy}
                sx={{ whiteSpace: 'nowrap', minWidth: 120 }}
              >
                {save.isPending ? t('common.states.saving') : t('slabs.settings.saveAndTest')}
              </Button>
            </Stack>
          </li>
        </Stack>

        {data.configured && (
          <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
            <Typography variant="body2">
              {t('slabs.settings.saved')} <code data-testid="slab-token">{data.maskedToken}</code>
            </Typography>
            <Button size="small" onClick={() => test.mutate()} disabled={!canEdit || busy}>
              {test.isPending ? t('slabs.settings.testing') : t('slabs.settings.test')}
            </Button>
            <Button
              size="small"
              color="error"
              disabled={!canEdit || busy}
              onClick={() => {
                if (confirm(t('slabs.settings.removeConfirm'))) remove.mutate();
              }}
            >
              {t('slabs.settings.remove')}
            </Button>
          </Stack>
        )}
        {test.data && <TestResult result={test.data} />}
        {error && <Alert severity="error">{(error as Error).message}</Alert>}

        <Stack direction="row" spacing={1} alignItems="flex-start">
          <TextField
            size="small"
            type="number"
            label={t('slabs.settings.cacheDays')}
            helperText={t('slabs.settings.cacheDaysHelp', { min: MIN_DAYS, max: MAX_DAYS })}
            value={days}
            error={!daysOk}
            disabled={!canEdit}
            onChange={(e) => setDays(e.target.value)}
            slotProps={{ htmlInput: { min: MIN_DAYS, max: MAX_DAYS } }}
          />
          <Button
            onClick={() => saveDays.mutate()}
            disabled={!canEdit || !daysOk || Number(days) === data.cacheDays || saveDays.isPending}
            sx={{ height: 40 }}
          >
            {t('common.actions.save')}
          </Button>
        </Stack>
      </Stack>
    </Paper>
  );
}

function TestResult({ result }: { result: SlabTestResultDto }) {
  const { t } = useTranslation();
  // An answer, though not a usable one, isn't "couldn't be reached".
  const key = result.status === 'unavailable' && result.detail ? 'serverError' : result.status;
  const severity = result.status === 'ok' ? 'success' : result.status === 'rateLimited' ? 'warning' : 'error';
  return (
    <Alert severity={severity}>
      {t(`slabs.settings.results.${key}`, { defaultValue: result.message ?? result.status })}
      {result.detail && (
        <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5, overflowWrap: 'anywhere' }}>
          {t('slabs.settings.results.detail', { detail: result.detail })}
        </Typography>
      )}
    </Alert>
  );
}
