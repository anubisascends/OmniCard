import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  FormControlLabel,
  Paper,
  Stack,
  Switch,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Typography,
} from '@mui/material';
import { api, ApiError } from '../../api/client';
import type { EbaySyncSettingsDto, EbaySyncStatusDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { usePermissions } from '../../context/usePermissions';
import { useEdition } from '../../context/useEdition';
import { clampPollMinutes, clampDriftPercent, isHttpsUrl } from './ebayModel';

const DEFAULTS: EbaySyncSettingsDto = {
  enabled: true,
  pollMinutes: 5,
  pushTracking: true,
  driftAlerts: true,
  driftAlertPercent: 25,
  notificationEndpointUrl: '',
};

/**
 * Administration ▸ eBay ▸ Order sync: how often OmniCard reads eBay (orders, payouts, watchers),
 * whether it sends tracking back and warns about price drift, and eBay's push notifications (Server
 * with a public HTTPS address only; polling always runs, the notifications only make it sooner).
 */
export function EbaySyncCard() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const { isPersonal } = useEdition();
  const canManage = can('ebay.manage');
  const status = useQuery({ queryKey: ['ebay-sync-status'], queryFn: api.ebaySyncStatus });
  const [form, setForm] = useState<EbaySyncSettingsDto>(DEFAULTS);
  const [showLog, setShowLog] = useState(false);
  const log = useQuery({
    queryKey: ['ebay-sync-log'],
    queryFn: () => api.ebaySyncLog(100),
    enabled: showLog,
  });

  useEffect(() => {
    if (status.data) setForm({ ...DEFAULTS, ...status.data.settings });
  }, [status.data]);

  const refresh = () => {
    qc.invalidateQueries({ queryKey: ['ebay-sync-status'] });
    qc.invalidateQueries({ queryKey: ['ebay-sync-log'] });
  };

  const save = useMutation({
    mutationFn: () =>
      api.ebaySyncSave({
        ...form,
        pollMinutes: clampPollMinutes(form.pollMinutes),
        driftAlertPercent: clampDriftPercent(form.driftAlertPercent),
        notificationEndpointUrl: form.notificationEndpointUrl?.trim() || null,
      }),
    onSuccess: (data) => {
      qc.setQueryData<EbaySyncStatusDto>(['ebay-sync-status'], data);
      refresh();
    },
  });
  const run = useMutation({ mutationFn: () => api.ebaySyncRun([]), onSettled: refresh });
  const subscribe = useMutation({ mutationFn: () => api.ebaySyncNotificationsOn(), onSettled: refresh });
  const test = useMutation({ mutationFn: () => api.ebaySyncNotificationsTest(), onSettled: refresh });

  const set = <K extends keyof EbaySyncSettingsDto>(key: K, value: EbaySyncSettingsDto[K]) =>
    setForm((f) => ({ ...f, [key]: value }));

  const s = status.data;
  const errorText = (e: unknown) => (e instanceof ApiError ? e.message : String(e));
  const when = (at?: string | null) => (at ? fmt.dateTime(at) : t('settings.ebaySync.never'));
  const endpoint = form.notificationEndpointUrl?.trim() ?? '';
  const endpointBad = endpoint.length > 0 && !isHttpsUrl(endpoint);

  return (
    <Paper sx={{ p: 2 }} data-testid="ebay-sync-card">
      <Typography variant="h6" gutterBottom>
        {t('settings.ebaySync.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
        {t('settings.ebaySync.description')}
      </Typography>

      {status.isError && <Alert severity="error">{errorText(status.error)}</Alert>}
      {s && !s.connected && (
        <Alert severity="info" sx={{ mb: 2 }}>
          {t('settings.ebaySync.notConnected')}
        </Alert>
      )}
      {s && s.connected && s.missingScopes.length > 0 && (
        <Alert severity="warning" sx={{ mb: 2 }}>
          {t('settings.ebaySync.missingScopes', { scopes: s.missingScopes.join(', ') })}
        </Alert>
      )}

      {s && (
        <Stack spacing={2}>
          <Stack direction="row" spacing={3} flexWrap="wrap" useFlexGap>
            <Status label={t('settings.ebaySync.lastOrders')} value={when(s.lastOrderSyncAt)} />
            <Status label={t('settings.ebaySync.lastFinances')} value={when(s.lastFinanceSyncAt)} />
            <Status label={t('settings.ebaySync.lastEngagement')} value={when(s.lastEngagementSyncAt)} />
            {!isPersonal && <Status label={t('settings.ebaySync.lastWebhook')} value={when(s.lastWebhookAt)} />}
            <Status label={t('settings.ebaySync.toShip')} value={fmt.number(s.ordersToShip)} />
          </Stack>
          {Object.entries(s.errors).length > 0 && (
            <Alert severity="warning">
              {Object.entries(s.errors).map(([part, message]) => (
                <div key={part}>
                  <strong>{t(`settings.ebaySync.parts.${part}`, { defaultValue: part })}</strong>: {message}
                </div>
              ))}
            </Alert>
          )}

          <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap alignItems="center">
            <FormControlLabel
              control={
                <Switch checked={form.enabled} disabled={!canManage} onChange={(e) => set('enabled', e.target.checked)} />
              }
              label={t('settings.ebaySync.enabled')}
            />
            <TextField
              size="small"
              type="number"
              label={t('settings.ebaySync.pollMinutes')}
              value={form.pollMinutes}
              disabled={!canManage}
              onChange={(e) => set('pollMinutes', Number(e.target.value))}
              helperText={t('settings.ebaySync.pollMinutesHelp')}
              sx={{ width: 220 }}
              slotProps={{ htmlInput: { min: 1, max: 240 } }}
            />
          </Stack>
          <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap alignItems="center">
            <FormControlLabel
              control={
                <Switch
                  checked={form.pushTracking}
                  disabled={!canManage}
                  onChange={(e) => set('pushTracking', e.target.checked)}
                />
              }
              label={t('settings.ebaySync.pushTracking')}
            />
            <FormControlLabel
              control={
                <Switch
                  checked={form.driftAlerts}
                  disabled={!canManage}
                  onChange={(e) => set('driftAlerts', e.target.checked)}
                />
              }
              label={t('settings.ebaySync.driftAlerts')}
            />
            <TextField
              size="small"
              type="number"
              label={t('settings.ebaySync.driftPercent')}
              value={form.driftAlertPercent}
              disabled={!canManage || !form.driftAlerts}
              onChange={(e) => set('driftAlertPercent', Number(e.target.value))}
              sx={{ width: 200 }}
              slotProps={{ htmlInput: { min: 1, max: 500 } }}
            />
          </Stack>

          {!isPersonal && (
            <Box>
              <Typography variant="subtitle2" gutterBottom>
                {t('settings.ebaySync.notificationsTitle')}
              </Typography>
              <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>
                {t('settings.ebaySync.notificationsHelp')}
              </Typography>
              <TextField
                size="small"
                fullWidth
                label={t('settings.ebaySync.endpoint')}
                placeholder={s.suggestedEndpointUrl}
                value={form.notificationEndpointUrl ?? ''}
                disabled={!canManage}
                error={endpointBad}
                helperText={endpointBad ? t('settings.ebaySync.endpointHttps') : t('settings.ebaySync.endpointHelp')}
                onChange={(e) => set('notificationEndpointUrl', e.target.value)}
              />
              <Stack direction="row" spacing={1} sx={{ mt: 1 }} flexWrap="wrap" useFlexGap alignItems="center">
                <Chip
                  size="small"
                  color={s.notificationsReady ? 'success' : 'default'}
                  label={s.notificationsReady ? t('settings.ebaySync.notificationsOn') : t('settings.ebaySync.notificationsOff')}
                />
                {s.subscriptions.map((sub) => (
                  <Chip
                    key={sub.topicId}
                    size="small"
                    variant="outlined"
                    color={sub.error ? 'warning' : sub.subscriptionId ? 'success' : 'default'}
                    label={sub.topicId}
                    title={sub.error ?? undefined}
                  />
                ))}
                {canManage && (
                  <>
                    <Button
                      size="small"
                      disabled={!s.connected || !s.settings.notificationEndpointUrl || subscribe.isPending}
                      onClick={() => subscribe.mutate()}
                    >
                      {t('settings.ebaySync.turnOnNotifications')}
                    </Button>
                    <Button
                      size="small"
                      disabled={!s.notificationsReady || test.isPending}
                      onClick={() => test.mutate()}
                    >
                      {t('settings.ebaySync.testNotification')}
                    </Button>
                  </>
                )}
              </Stack>
              {subscribe.data && !subscribe.data.ok && (
                <Alert severity="warning" sx={{ mt: 1 }}>
                  {subscribe.data.error}
                </Alert>
              )}
              {subscribe.data?.ok && (
                <Alert severity="success" sx={{ mt: 1 }}>
                  {t('settings.ebaySync.notificationsSubscribed')}
                </Alert>
              )}
              {subscribe.isError && <Alert severity="error" sx={{ mt: 1 }}>{errorText(subscribe.error)}</Alert>}
              {test.isSuccess && (
                <Alert severity="info" sx={{ mt: 1 }}>
                  {t('settings.ebaySync.testSent')}
                </Alert>
              )}
              {test.isError && <Alert severity="error" sx={{ mt: 1 }}>{errorText(test.error)}</Alert>}
            </Box>
          )}

          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
            {canManage && (
              <Button variant="contained" disabled={save.isPending || endpointBad} onClick={() => save.mutate()}>
                {save.isPending ? t('common.states.saving') : t('settings.ebaySync.save')}
              </Button>
            )}
            {canManage && (
              <Button disabled={!s.connected || run.isPending} onClick={() => run.mutate()}>
                {run.isPending ? t('settings.ebaySync.syncing') : t('settings.ebaySync.syncNow')}
              </Button>
            )}
            <Button onClick={() => setShowLog((v) => !v)}>
              {showLog ? t('settings.ebaySync.hideLog') : t('settings.ebaySync.showLog')}
            </Button>
          </Stack>
          {save.isSuccess && <Alert severity="success">{t('settings.ebaySync.saved')}</Alert>}
          {save.isError && <Alert severity="error">{errorText(save.error)}</Alert>}
          {run.isError && <Alert severity="error">{errorText(run.error)}</Alert>}
          {run.data && (
            <Alert severity={Object.keys(run.data.errors).length ? 'warning' : 'success'}>
              {t('settings.ebaySync.ran', {
                created: fmt.number(run.data.ordersCreated ?? 0),
                updated: fmt.number(run.data.ordersUpdated ?? 0),
                payouts: fmt.number(run.data.newPayouts ?? 0),
                listings: fmt.number(run.data.listingsUpdated ?? 0),
              })}
              {Object.entries(run.data.errors).map(([part, message]) => (
                <div key={part}>
                  <strong>{t(`settings.ebaySync.parts.${part}`, { defaultValue: part })}</strong>: {message}
                </div>
              ))}
            </Alert>
          )}

          {showLog && (
            <Box sx={{ maxHeight: 360, overflow: 'auto' }}>
              {log.data && log.data.length === 0 && (
                <Typography variant="body2" color="text.secondary">
                  {t('settings.ebaySync.logEmpty')}
                </Typography>
              )}
              {log.data && log.data.length > 0 && (
                <Table size="small" stickyHeader>
                  <TableHead>
                    <TableRow>
                      <TableCell>{t('settings.ebaySync.logAt')}</TableCell>
                      <TableCell>{t('settings.ebaySync.logKind')}</TableCell>
                      <TableCell>{t('settings.ebaySync.logResult')}</TableCell>
                      <TableCell>{t('settings.ebaySync.logMessage')}</TableCell>
                    </TableRow>
                  </TableHead>
                  <TableBody>
                    {log.data.map((e) => (
                      <TableRow key={e.id}>
                        <TableCell sx={{ whiteSpace: 'nowrap' }}>{fmt.dateTime(e.at)}</TableCell>
                        <TableCell>
                          {t(`settings.ebaySync.parts.${e.kind}`, { defaultValue: e.kind })}
                          {e.topic ? ` · ${e.topic}` : ''}
                        </TableCell>
                        <TableCell>
                          <Chip
                            size="small"
                            color={e.ok ? 'success' : 'warning'}
                            label={e.ok ? t('settings.ebaySync.ok') : t('settings.ebaySync.failed')}
                          />
                        </TableCell>
                        <TableCell>{e.message}</TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              )}
            </Box>
          )}
        </Stack>
      )}
    </Paper>
  );
}

function Status({ label, value }: { label: string; value: string }) {
  return (
    <Box>
      <Typography variant="caption" color="text.secondary" component="div">
        {label}
      </Typography>
      <Typography variant="body2">{value}</Typography>
    </Box>
  );
}
