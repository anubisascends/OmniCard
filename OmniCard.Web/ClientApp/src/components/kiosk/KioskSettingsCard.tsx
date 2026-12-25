import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  Divider,
  FormControlLabel,
  Link,
  List,
  ListItem,
  ListItemText,
  MenuItem,
  Paper,
  Stack,
  Switch,
  TextField,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { KioskDeviceDto, KioskSettingsDto } from '../../api/types';
import { EmailSettingsCard } from './EmailSettingsCard';
import { useFormatters } from '../../i18n/format';
import { LocationPickerDialog } from '../dialogs/LocationPickerDialog';
import { SelectField } from '../SelectField';
import { useSite } from '../../context/SiteContext';

/** Settings ▸ Kiosk (admin only): whether kiosks are open, which locations customers browse, the idle
 *  timeout, prices, the welcome text — and the enrolled kiosk devices, which can be revoked. With several
 *  sites each device stands in one site (its customers browse that site's kiosk locations) and may be
 *  allowed to search the other sites too. */
export function KioskSettingsCard() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const settings = useQuery({ queryKey: ['kiosk-settings'], queryFn: api.kioskSettings });
  const locations = useQuery({ queryKey: ['locations', undefined], queryFn: () => api.locations() });
  const devices = useQuery({ queryKey: ['kiosk-devices'], queryFn: api.kioskDevices });
  const { sites, multiSite } = useSite();
  const [draft, setDraft] = useState<KioskSettingsDto | null>(null);
  const [pickOpen, setPickOpen] = useState(false);
  const [revoking, setRevoking] = useState<KioskDeviceDto | null>(null);

  useEffect(() => {
    if (settings.data) setDraft(settings.data);
  }, [settings.data]);

  const save = useMutation({
    mutationFn: (body: KioskSettingsDto) => api.kioskSettingsUpdate(body),
    onSuccess: (saved) => {
      qc.setQueryData(['kiosk-settings'], saved);
      setDraft(saved);
    },
  });
  const revoke = useMutation({
    mutationFn: api.kioskDeviceRevoke,
    onSuccess: () => {
      setRevoking(null);
      void qc.invalidateQueries({ queryKey: ['kiosk-devices'] });
    },
  });
  const remove = useMutation({
    mutationFn: api.kioskDeviceDelete,
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['kiosk-devices'] }),
  });
  const updateDevice = useMutation({
    mutationFn: (v: { id: number; siteId: number; searchOtherSites: boolean }) =>
      api.kioskDeviceUpdate(v.id, { siteId: v.siteId, searchOtherSites: v.searchOtherSites }),
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['kiosk-devices'] }),
  });

  if (settings.isLoading || !draft) return <CircularProgress />;
  if (settings.isError) return <Alert severity="error">{(settings.error as Error).message}</Alert>;

  const kioskUrl = `${window.location.origin}/kiosk`;
  const dirty = JSON.stringify(draft) !== JSON.stringify(settings.data);
  const locationName = (id: number) => {
    const location = locations.data?.find((l) => l.id === id);
    if (!location) return t('kiosk.settings.unknownLocation', { id });
    return multiSite && location.siteName ? `${location.name} · ${location.siteName}` : location.name;
  };
  const update = (patch: Partial<KioskSettingsDto>) => {
    save.reset();
    setDraft({ ...draft, ...patch });
  };

  return (
    <Stack spacing={2} sx={{ maxWidth: 720 }}>
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Typography variant="h6" gutterBottom>
          {t('kiosk.settings.title')}
        </Typography>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
          {t('kiosk.settings.intro', { url: kioskUrl })}
        </Typography>

        <Stack spacing={2}>
          <Box>
            <FormControlLabel
              control={<Switch checked={draft.enabled} onChange={(e) => update({ enabled: e.target.checked })} />}
              label={t('kiosk.settings.enabled')}
            />
            <Typography variant="caption" color="text.secondary" component="div">
              {t('kiosk.settings.enabledHelp')}
            </Typography>
          </Box>

          <Box>
            <Typography variant="subtitle2">{t('kiosk.settings.locations')}</Typography>
            <Typography variant="caption" color="text.secondary" component="div" sx={{ mb: 1 }}>
              {t('kiosk.settings.locationsHelp')}
            </Typography>
            <Stack direction="row" sx={{ flexWrap: 'wrap', gap: 1 }}>
              {draft.locationIds.length === 0 && (
                <Typography variant="body2" color="warning.main">
                  {t('kiosk.settings.noLocations')}
                </Typography>
              )}
              {draft.locationIds.map((id) => (
                <Chip
                  key={id}
                  label={locationName(id)}
                  onDelete={() => update({ locationIds: draft.locationIds.filter((x) => x !== id) })}
                />
              ))}
            </Stack>
            <Button size="small" startIcon={<AddIcon />} sx={{ mt: 1 }} onClick={() => setPickOpen(true)}>
              {t('kiosk.settings.addLocation')}
            </Button>
          </Box>

          <TextField
            type="number"
            label={t('kiosk.settings.idleTimeout')}
            helperText={t('kiosk.settings.idleTimeoutHelp')}
            value={draft.idleTimeoutMinutes}
            onChange={(e) => update({ idleTimeoutMinutes: Number(e.target.value) || 0 })}
            inputProps={{ min: 2, max: 240 }}
            sx={{ maxWidth: 320 }}
          />

          <FormControlLabel
            control={<Switch checked={draft.showPrices} onChange={(e) => update({ showPrices: e.target.checked })} />}
            label={t('kiosk.settings.showPrices')}
          />

          <Box>
            <FormControlLabel
              control={<Switch checked={draft.showBuyList} onChange={(e) => update({ showBuyList: e.target.checked })} />}
              label={t('kiosk.settings.showBuyList')}
            />
            <Typography variant="caption" color="text.secondary" component="div">
              {t('kiosk.settings.showBuyListHelp')}
            </Typography>
          </Box>

          <Box>
            <FormControlLabel
              control={<Switch checked={draft.showSlabs} onChange={(e) => update({ showSlabs: e.target.checked })} />}
              label={t('kiosk.settings.showSlabs')}
            />
            <Typography variant="caption" color="text.secondary" component="div">
              {t('kiosk.settings.showSlabsHelp')}
            </Typography>
          </Box>

          <Divider />
          <Box>
            <Typography variant="subtitle1">{t('kiosk.settings.accounts.title')}</Typography>
            <FormControlLabel
              control={<Switch checked={draft.customerAccounts} onChange={(e) => update({ customerAccounts: e.target.checked })} />}
              label={t('kiosk.settings.accounts.enabled')}
            />
            <Typography variant="caption" color="text.secondary" component="div">
              {t('kiosk.settings.accounts.enabledHelp')}
            </Typography>
          </Box>
          {draft.customerAccounts && (
            <>
              <Box>
                <FormControlLabel
                  control={<Switch checked={draft.allowSignUp} onChange={(e) => update({ allowSignUp: e.target.checked })} />}
                  label={t('kiosk.settings.accounts.allowSignUp')}
                />
                <Typography variant="caption" color="text.secondary" component="div">
                  {t('kiosk.settings.accounts.allowSignUpHelp')}
                </Typography>
              </Box>
              <FormControlLabel
                control={<Switch checked={draft.allowAddressEdit} onChange={(e) => update({ allowAddressEdit: e.target.checked })} />}
                label={t('kiosk.settings.accounts.allowAddressEdit')}
              />
              <TextField
                type="number"
                label={t('kiosk.settings.accounts.timeout')}
                helperText={t('kiosk.settings.accounts.timeoutHelp')}
                value={draft.customerTimeoutSeconds}
                onChange={(e) => update({ customerTimeoutSeconds: Number(e.target.value) || 0 })}
                inputProps={{ min: 30, max: 900 }}
                sx={{ maxWidth: 320 }}
              />
              <TextField
                type="number"
                label={t('kiosk.settings.accounts.maxItems')}
                helperText={t('kiosk.settings.accounts.maxItemsHelp')}
                value={draft.maxActiveBuyListItems}
                onChange={(e) => update({ maxActiveBuyListItems: Number(e.target.value) || 0 })}
                inputProps={{ min: 1, max: 500 }}
                sx={{ maxWidth: 320 }}
              />
            </>
          )}
          <Divider />

          <TextField
            label={t('kiosk.settings.welcomeMessage')}
            helperText={t('kiosk.settings.welcomeMessageHelp')}
            value={draft.welcomeMessage ?? ''}
            onChange={(e) => update({ welcomeMessage: e.target.value })}
            multiline
            minRows={2}
            inputProps={{ maxLength: 300 }}
          />

          <Divider />
          <Box>
            <Typography variant="subtitle1">{t('kiosk.settings.public.title')}</Typography>
            <FormControlLabel
              control={<Switch checked={draft.publicBrowsing} onChange={(e) => update({ publicBrowsing: e.target.checked })} />}
              label={t('kiosk.settings.public.enabled')}
            />
            <Typography variant="caption" color="text.secondary" component="div">
              {t('kiosk.settings.public.enabledHelp')}
            </Typography>
            {settings.data?.publicBrowsing && (
              <Typography variant="body2" sx={{ mt: 1 }}>
                {t('kiosk.settings.public.link')}:{' '}
                <Link href="/browse" target="_blank" rel="noopener">
                  {`${window.location.origin}/browse`}
                </Link>
              </Typography>
            )}
          </Box>
          {draft.publicBrowsing && (
            <>
              <TextField
                label={t('kiosk.settings.public.pageTitle')}
                helperText={t('kiosk.settings.public.pageTitleHelp')}
                value={draft.publicTitle ?? ''}
                onChange={(e) => update({ publicTitle: e.target.value })}
                inputProps={{ maxLength: 80 }}
              />
              <TextField
                label={t('kiosk.settings.public.message')}
                helperText={t('kiosk.settings.public.messageHelp')}
                value={draft.publicMessage ?? ''}
                onChange={(e) => update({ publicMessage: e.target.value })}
                multiline
                minRows={2}
                inputProps={{ maxLength: 300 }}
              />
            </>
          )}

          {save.isError && <Alert severity="error">{(save.error as Error).message}</Alert>}
          {save.isSuccess && !dirty && <Alert severity="success">{t('kiosk.settings.saved')}</Alert>}
          <Stack direction="row" spacing={1}>
            <Button variant="contained" disabled={!dirty || save.isPending} onClick={() => save.mutate(draft)}>
              {t('common.actions.save')}
            </Button>
            <Button disabled={!dirty} onClick={() => settings.data && setDraft(settings.data)}>
              {t('common.actions.reset')}
            </Button>
          </Stack>
        </Stack>
      </Paper>

      <EmailSettingsCard />

      <Paper variant="outlined" sx={{ p: 2 }}>
        <Typography variant="h6" gutterBottom>
          {t('kiosk.settings.devices')}
        </Typography>
        {multiSite && (
          <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>
            {t('kiosk.settings.devicesSitesHelp')}
          </Typography>
        )}
        {updateDevice.isError && <Alert severity="error">{(updateDevice.error as Error).message}</Alert>}
        {(devices.data ?? []).length === 0 ? (
          <Typography variant="body2" color="text.secondary">
            {t('kiosk.settings.noDevices')}
          </Typography>
        ) : (
          <List disablePadding>
            {devices.data!.map((d, i) => (
              <Box key={d.id}>
                {i > 0 && <Divider component="li" />}
                <ListItem
                  disableGutters
                  secondaryAction={
                    d.revoked ? (
                      <Button size="small" color="error" onClick={() => remove.mutate(d.id)}>
                        {t('kiosk.settings.deleteDevice')}
                      </Button>
                    ) : (
                      <Button size="small" color="error" onClick={() => setRevoking(d)}>
                        {t('kiosk.settings.revoke')}
                      </Button>
                    )
                  }
                >
                  <ListItemText
                    primary={
                      <Stack direction="row" spacing={1} alignItems="center">
                        <span>{d.name}</span>
                        {d.revoked && <Chip size="small" label={t('kiosk.settings.revoked')} />}
                      </Stack>
                    }
                    secondary={[
                      t('kiosk.settings.deviceCreated', { date: fmt.dateTime(d.createdAt), by: d.createdBy ?? '—' }),
                      d.lastSeenAt ? t('kiosk.settings.deviceLastSeen', { date: fmt.dateTime(d.lastSeenAt) }) : null,
                    ]
                      .filter(Boolean)
                      .join(' · ')}
                  />
                </ListItem>
                {multiSite && !d.revoked && (
                  <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} alignItems={{ sm: 'center' }} sx={{ pb: 1.5 }}>
                    <SelectField
                      size="small"
                      label={t('kiosk.settings.deviceSite')}
                      value={d.siteId}
                      disabled={updateDevice.isPending}
                      onChange={(e) =>
                        updateDevice.mutate({ id: d.id, siteId: Number(e.target.value), searchOtherSites: d.searchOtherSites })
                      }
                      sx={{ minWidth: 200 }}
                    >
                      {sites.map((s) => (
                        <MenuItem key={s.id} value={s.id}>{s.name}</MenuItem>
                      ))}
                    </SelectField>
                    <FormControlLabel
                      control={
                        <Switch
                          checked={d.searchOtherSites}
                          disabled={updateDevice.isPending}
                          onChange={(e) =>
                            updateDevice.mutate({ id: d.id, siteId: d.siteId, searchOtherSites: e.target.checked })
                          }
                        />
                      }
                      label={t('kiosk.settings.searchOtherSites')}
                    />
                  </Stack>
                )}
              </Box>
            ))}
          </List>
        )}
      </Paper>

      <LocationPickerDialog
        open={pickOpen}
        allowCreate={false}
        includeReadOnly
        onClose={() => setPickOpen(false)}
        onPick={(id) => {
          setPickOpen(false);
          if (!draft.locationIds.includes(id)) update({ locationIds: [...draft.locationIds, id] });
        }}
      />

      <Dialog open={revoking !== null} onClose={() => setRevoking(null)}>
        <DialogContent>
          <Typography>{t('kiosk.settings.revokeConfirm', { name: revoking?.name ?? '' })}</Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setRevoking(null)}>{t('common.actions.cancel')}</Button>
          <Button color="error" variant="contained" onClick={() => revoking && revoke.mutate(revoking.id)} disabled={revoke.isPending}>
            {t('kiosk.settings.revoke')}
          </Button>
        </DialogActions>
      </Dialog>
    </Stack>
  );
}
