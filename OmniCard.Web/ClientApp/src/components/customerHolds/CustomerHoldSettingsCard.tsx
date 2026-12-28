import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import {
  Alert,
  Box,
  Button,
  CircularProgress,
  Divider,
  FormControlLabel,
  InputAdornment,
  MenuItem,
  Paper,
  Stack,
  Switch,
  TextField,
  Typography,
} from '@mui/material';
import { api } from '../../api/client';
import type { CustomerHoldSettingsDto, HoldTimerStart } from '../../api/types';
import { useSite } from '../../context/SiteContext';
import { LocationPickerField } from '../LocationPickerField';
import { SINGLES } from '../../lib/locationDepartments';
import { SelectField } from '../SelectField';

/** The window presets offered (hours); 0 = holds don't expire. Anything else is "Custom". */
const PRESETS = [24, 48, 72, 168, 0];

/**
 * Administration ▸ Customer holds (admins): how long a held copy waits for its customer, when that time starts
 * (when the hold is confirmed, or once the customer is contacted), whether expired holds are let go on their own
 * (and passed to the next customer waiting), when a hold counts as ending soon, and each site's hold location.
 */
export function CustomerHoldSettingsCard() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const { multiSite } = useSite();
  const settings = useQuery({ queryKey: ['customer-hold-settings'], queryFn: api.customerHoldSettings });
  const [draft, setDraft] = useState<CustomerHoldSettingsDto | null>(null);
  const [custom, setCustom] = useState(false);
  useEffect(() => {
    if (settings.data && !draft) {
      setDraft(settings.data);
      setCustom(!PRESETS.includes(settings.data.defaultHoldHours ?? 0));
    }
  }, [settings.data, draft]);

  const save = useMutation({
    mutationFn: (body: CustomerHoldSettingsDto) => api.customerHoldSettingsSave(body),
    onSuccess: (saved) => {
      qc.setQueryData(['customer-hold-settings'], saved);
      setDraft(saved);
    },
  });

  if (settings.isError) return <Alert severity="error">{(settings.error as Error).message}</Alert>;
  if (!draft) return <CircularProgress />;
  const update = (patch: Partial<CustomerHoldSettingsDto>) => setDraft({ ...draft, ...patch });
  const hours = draft.defaultHoldHours ?? 0;
  const dirty = JSON.stringify(draft) !== JSON.stringify(settings.data);

  return (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Stack spacing={2} sx={{ maxWidth: 640 }}>
        <Typography variant="h6">{t('settings.customerHolds.title')}</Typography>
        <Typography variant="body2" color="text.secondary">
          {t('settings.customerHolds.intro')}
        </Typography>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
          <SelectField
            label={t('settings.customerHolds.window')}
            value={custom ? 'custom' : String(hours)}
            onChange={(e) => {
              const v = String(e.target.value);
              if (v === 'custom') setCustom(true);
              else {
                setCustom(false);
                update({ defaultHoldHours: Number(v) || null });
              }
            }}
            sx={{ minWidth: 220 }}
          >
            {PRESETS.map((h) => (
              <MenuItem key={h} value={String(h)}>
                {h === 0 ? t('settings.customerHolds.noExpiry') : t('settings.customerHolds.hours', { count: h })}
              </MenuItem>
            ))}
            <MenuItem value="custom">{t('settings.customerHolds.custom')}</MenuItem>
          </SelectField>
          {custom && (
            <TextField
              type="number"
              label={t('settings.customerHolds.customHours')}
              value={hours || ''}
              onChange={(e) => update({ defaultHoldHours: Math.max(0, Math.floor(Number(e.target.value) || 0)) || null })}
              slotProps={{ input: { endAdornment: <InputAdornment position="end">{t('settings.customerHolds.hoursUnit')}</InputAdornment> } }}
            />
          )}
        </Stack>
        <SelectField
          label={t('settings.customerHolds.timerStarts')}
          value={draft.timerStartsOn}
          disabled={!hours}
          onChange={(e) => update({ timerStartsOn: e.target.value as HoldTimerStart })}
          helperText={t(`settings.customerHolds.timerStartsHint.${draft.timerStartsOn}`)}
        >
          <MenuItem value="OnHold">{t('settings.customerHolds.timerOnHold')}</MenuItem>
          <MenuItem value="OnContacted">{t('settings.customerHolds.timerOnContacted')}</MenuItem>
        </SelectField>
        <FormControlLabel
          control={
            <Switch
              checked={draft.autoReleaseExpired}
              disabled={!hours}
              onChange={(e) => update({ autoReleaseExpired: e.target.checked })}
            />
          }
          label={
            <Box>
              <Typography>{t('settings.customerHolds.autoRelease')}</Typography>
              <Typography variant="caption" color="text.secondary">
                {t('settings.customerHolds.autoReleaseHint')}
              </Typography>
            </Box>
          }
        />
        <TextField
          type="number"
          label={t('settings.customerHolds.soon')}
          value={draft.expiringSoonHours}
          onChange={(e) => update({ expiringSoonHours: Math.max(0, Math.floor(Number(e.target.value) || 0)) })}
          helperText={t('settings.customerHolds.soonHint')}
          slotProps={{ input: { endAdornment: <InputAdornment position="end">{t('settings.customerHolds.hoursUnit')}</InputAdornment> } }}
          sx={{ maxWidth: 260 }}
        />
        <Divider />
        <Typography variant="subtitle1">{t('settings.customerHolds.locations')}</Typography>
        <Typography variant="body2" color="text.secondary">
          {t('settings.customerHolds.locationsHint')}
        </Typography>
        {draft.holdLocations
          .filter((_, i) => multiSite || i === 0)
          .map((l) => (
            <LocationPickerField
              key={l.siteId}
              label={multiSite ? t('settings.customerHolds.locationAtSite', { site: l.siteName }) : t('settings.customerHolds.location')}
              value={l.locationId ?? null}
              onChange={(id) =>
                update({
                  holdLocations: draft.holdLocations.map((x) => (x.siteId === l.siteId ? { ...x, locationId: id } : x)),
                })
              }
              clearable
              emptyText={t('settings.customerHolds.locationNone')}
              siteIds={[l.siteId]}
              departments={SINGLES}
            />
          ))}
        {save.isError && <Alert severity="error">{(save.error as Error).message}</Alert>}
        {save.isSuccess && !dirty && <Alert severity="success">{t('settings.customerHolds.saved')}</Alert>}
        <Box>
          <Button variant="contained" disabled={!dirty || save.isPending} onClick={() => save.mutate(draft)}>
            {t('common.actions.save')}
          </Button>
        </Box>
      </Stack>
    </Paper>
  );
}
