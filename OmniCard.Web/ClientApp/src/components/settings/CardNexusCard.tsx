import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  FormControlLabel,
  IconButton,
  InputAdornment,
  Link,
  Paper,
  Stack,
  Switch,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import ContentCopyIcon from '@mui/icons-material/ContentCopy';
import VisibilityIcon from '@mui/icons-material/Visibility';
import VisibilityOffIcon from '@mui/icons-material/VisibilityOff';
import { api } from '../../api/client';
import type { CardNexusSettingsDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useSite } from '../../context/SiteContext';
import { useFormatters } from '../../i18n/format';
import { copyToClipboard } from '../../lib/exportFormats';

const MAX_POLLING = 240;
const DOCS_URL = 'https://docs.cardnexus.com/guides/api-keys';
const queryKey = (siteId: number | undefined) => ['cardnexus-settings', siteId ?? null];

/**
 * Administration ▸ CardNexus (OmniCard Server only): the store's CardNexus API key and webhook secret (encrypted on the
 * server, which only sends back their last characters), and what the connection test found. With a site picked in the top
 * bar it edits that site's own account; All Sites is the one every other site uses.
 */
export function CardNexusCard() {
  const { siteId, sites, multiSite } = useSite();
  const settings = useQuery({ queryKey: queryKey(siteId), queryFn: () => api.cardNexusSettings(siteId) });
  if (settings.isError) return <Alert severity="error">{(settings.error as Error).message}</Alert>;
  if (!settings.data) return null;
  return (
    <CardNexusForm
      // Another site is another form: nothing typed for one may be saved for the other.
      key={siteId ?? 'store'}
      data={settings.data}
      siteId={siteId}
      siteName={multiSite ? sites.find((s) => s.id === siteId)?.name : undefined}
      multiSite={multiSite}
    />
  );
}

interface FormProps {
  data: CardNexusSettingsDto;
  siteId: number | undefined;
  siteName: string | undefined;
  multiSite: boolean;
}

function CardNexusForm({ data, siteId, siteName, multiSite }: FormProps) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const canEdit = can('settings.edit');
  const [apiKey, setApiKey] = useState('');
  const [webhookSecret, setWebhookSecret] = useState('');
  const [enabled, setEnabled] = useState(data.isEnabled);
  const [polling, setPolling] = useState(String(data.pollingIntervalMinutes));

  const [nightly, setNightly] = useState(data.nightlyReconcile);

  const apply = (s: CardNexusSettingsDto) => {
    qc.setQueryData(queryKey(siteId), s);
    // Whether other pages offer CardNexus.
    void qc.invalidateQueries({ queryKey: ['cardnexus-accounts'] });
  };
  const save = useMutation({
    mutationFn: async (test: boolean) => {
      const saved = await api.cardNexusSave({ apiKey, webhookSecret, isEnabled: enabled, pollingIntervalMinutes: Number(polling), nightlyReconcile: nightly }, siteId);
      // Saved even if the test below fails: the typed secrets are done with.
      apply(saved);
      setApiKey('');
      setWebhookSecret('');
      if (test) apply((await api.cardNexusTest(siteId)).settings);
    },
  });
  const remove = useMutation({
    mutationFn: () => api.cardNexusRemove(siteId),
    onMutate: () => save.reset(),
    onSuccess: (s) => {
      apply(s);
      setApiKey('');
      setWebhookSecret('');
      setEnabled(s.isEnabled);
      setNightly(s.nightlyReconcile);
      setPolling(String(s.pollingIntervalMinutes));
    },
  });

  const busy = save.isPending || remove.isPending;
  const pollingOk = /^\d+$/.test(polling.trim()) && Number(polling) <= MAX_POLLING;
  const dirty = !!apiKey.trim() || !!webhookSecret.trim() || enabled !== data.isEnabled || nightly !== data.nightlyReconcile || Number(polling) !== data.pollingIntervalMinutes;
  const error = save.error ?? remove.error;

  return (
    <Stack spacing={2} sx={{ maxWidth: 720 }} data-testid="cardnexus-card">
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack spacing={2}>
          <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
            <Typography variant="h6">{t('settings.cardNexus.title')}</Typography>
            <Chip
              size="small"
              data-testid="cardnexus-connection"
              color={data.connection === 'connected' ? 'success' : data.connection === 'error' ? 'error' : 'default'}
              label={t(`settings.cardNexus.connection.${data.connection}`)}
            />
            {data.hasApiKey && !data.isEnabled && <Chip size="small" variant="outlined" label={t('settings.cardNexus.turnedOff')} />}
          </Stack>
          <Typography variant="body2" color="text.secondary">
            {t('settings.cardNexus.intro')}
          </Typography>
          {multiSite && (
            <Alert severity="info">
              {!siteName
                ? t('settings.cardNexus.scopeStore')
                : data.usesStoreSettings
                  ? t('settings.cardNexus.scopeInherits', { site: siteName })
                  : t('settings.cardNexus.scopeSite', { site: siteName })}
            </Alert>
          )}

          <Typography variant="body2">
            {t('settings.cardNexus.keyHelp')} <Box component="code">{SCOPES.join(' ')}</Box>{' '}
            <Link href={DOCS_URL} target="_blank" rel="noopener noreferrer">
              {t('settings.cardNexus.keyDocs')}
            </Link>
          </Typography>
          <SecretField
            label={t('settings.cardNexus.apiKey')}
            saved={data.maskedApiKey}
            value={apiKey}
            onChange={setApiKey}
            disabled={!canEdit}
          />
          <SecretField
            label={t('settings.cardNexus.webhookSecret')}
            saved={data.maskedWebhookSecret}
            value={webhookSecret}
            onChange={setWebhookSecret}
            disabled={!canEdit}
          />
          <FormControlLabel
            control={<Switch checked={enabled} disabled={!canEdit} onChange={(e) => setEnabled(e.target.checked)} />}
            label={t('settings.cardNexus.enable')}
          />
          <TextField
            size="small"
            type="number"
            label={t('settings.cardNexus.polling')}
            helperText={t('settings.cardNexus.pollingHelp', { max: MAX_POLLING })}
            value={polling}
            error={!pollingOk}
            disabled={!canEdit}
            onChange={(e) => setPolling(e.target.value)}
            slotProps={{ htmlInput: { min: 0, max: MAX_POLLING } }}
            sx={{ maxWidth: 320 }}
          />
          <Box>
            <FormControlLabel
              control={<Switch checked={nightly} disabled={!canEdit} onChange={(e) => setNightly(e.target.checked)} />}
              label={t('settings.cardNexus.nightly')}
            />
            <Typography variant="body2" color="text.secondary">
              {t('settings.cardNexus.nightlyHelp')}
            </Typography>
          </Box>

          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
            <Button
              variant="contained"
              onClick={() => save.mutate(true)}
              disabled={!canEdit || busy || !pollingOk || !(data.hasApiKey || apiKey.trim())}
            >
              {save.isPending && save.variables ? t('settings.cardNexus.testing') : t('settings.cardNexus.saveAndTest')}
            </Button>
            <Button onClick={() => save.mutate(false)} disabled={!canEdit || busy || !pollingOk || !dirty}>
              {t('common.actions.save')}
            </Button>
            {(data.hasApiKey || data.hasWebhookSecret) && (
              <Button
                color="error"
                disabled={!canEdit || busy}
                onClick={() => {
                  if (confirm(t('settings.cardNexus.removeConfirm'))) remove.mutate();
                }}
              >
                {t('settings.cardNexus.remove')}
              </Button>
            )}
          </Stack>
          {error && <Alert severity="error">{(error as Error).message}</Alert>}
          {save.isSuccess && !dirty && !save.variables && <Alert severity="success">{t('settings.cardNexus.saved')}</Alert>}
          {data.lastTestStatus && data.lastTestStatus !== 'ok' && (
            <Alert severity={data.lastTestStatus === 'rateLimited' ? 'warning' : 'error'}>
              {t(`settings.cardNexus.results.${data.lastTestStatus}`)}
              {data.lastTestError && (
                <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5, overflowWrap: 'anywhere' }}>
                  {t('settings.cardNexus.answer', { detail: data.lastTestError })}
                </Typography>
              )}
            </Alert>
          )}
        </Stack>
      </Paper>

      {data.sellerAccountId && <Account data={data} />}
      <Webhooks url={data.webhookUrl} />
    </Stack>
  );
}

/** What a key needs for everything the integration does (CardNexusScopes.Needed on the server). */
const SCOPES = [
  'account:read', 'inventory:read', 'inventory:write', 'listings:read', 'listings:write',
  'sales:read', 'sales:write', 'financial:read', 'offers:read', 'offers:write',
];

function SecretField(props: { label: string; saved?: string | null; value: string; onChange: (v: string) => void; disabled: boolean }) {
  const { t } = useTranslation();
  const [shown, setShown] = useState(false);
  return (
    <TextField
      size="small"
      fullWidth
      type={shown ? 'text' : 'password'}
      label={props.label}
      value={props.value}
      disabled={props.disabled}
      onChange={(e) => props.onChange(e.target.value)}
      helperText={props.saved ? t('settings.cardNexus.savedSecret', { secret: props.saved }) : t('settings.cardNexus.noSecret')}
      slotProps={{
        // Keeps password managers from offering the sign-in password here.
        htmlInput: { autoComplete: 'new-password', spellCheck: false },
        input: {
          endAdornment: props.value ? (
            <InputAdornment position="end">
              <IconButton
                size="small"
                edge="end"
                aria-label={t(shown ? 'settings.cardNexus.hideSecret' : 'settings.cardNexus.showSecret', { field: props.label })}
                onClick={() => setShown((s) => !s)}
              >
                {shown ? <VisibilityOffIcon fontSize="small" /> : <VisibilityIcon fontSize="small" />}
              </IconButton>
            </InputAdornment>
          ) : undefined,
        },
      }}
    />
  );
}

function Account({ data }: { data: CardNexusSettingsDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const canSell = !!data.sellerCurrency;
  const rows: [string, string][] = [
    [t('settings.cardNexus.seller'), data.sellerUsername || '—'],
    [t('settings.cardNexus.accountId'), data.sellerAccountId ?? '—'],
    [t('settings.cardNexus.currency'), data.sellerCurrency ?? '—'],
    [
      t('settings.cardNexus.shipping'),
      canSell ? t(data.shippingManagedByCardNexus ? 'settings.cardNexus.shippingYes' : 'settings.cardNexus.shippingNo') : '—',
    ],
    [t('settings.cardNexus.lastTested'), data.lastTestedAt ? fmt.dateTime(data.lastTestedAt) : '—'],
    [t('settings.cardNexus.lastSync'), data.lastOrderSyncAt ? fmt.dateTime(data.lastOrderSyncAt) : '—'],
    [t('settings.cardNexus.lastWebhook'), data.lastWebhookAt ? fmt.dateTime(data.lastWebhookAt) : '—'],
  ];
  return (
    <Paper variant="outlined" sx={{ p: 2 }} data-testid="cardnexus-account">
      <Stack spacing={1.5}>
        <Typography variant="subtitle1">{t('settings.cardNexus.account')}</Typography>
        <Box component="dl" sx={{ display: 'grid', gridTemplateColumns: 'max-content 1fr', columnGap: 2, rowGap: 0.5, m: 0 }}>
          {rows.map(([label, value]) => (
            <Box key={label} sx={{ display: 'contents' }}>
              <Typography component="dt" variant="body2" color="text.secondary">
                {label}
              </Typography>
              <Typography component="dd" variant="body2" sx={{ m: 0, overflowWrap: 'anywhere' }}>
                {value}
              </Typography>
            </Box>
          ))}
        </Box>
        {data.lastOrderSyncError && <Alert severity="error">{t('settings.cardNexus.syncFailed', { error: data.lastOrderSyncError })}</Alert>}
        {!canSell && <Alert severity="warning">{t('settings.cardNexus.notASeller')}</Alert>}
        <Typography variant="body2" color="text.secondary">
          {t('settings.cardNexus.scopes')}
        </Typography>
        <Stack direction="row" spacing={0.5} flexWrap="wrap" useFlexGap>
          {data.grantedScopes.map((s) => (
            <Chip key={s} size="small" variant="outlined" label={s === '*' ? t('settings.cardNexus.allScopes') : s} />
          ))}
        </Stack>
        {data.missingScopes.length > 0 && (
          <Alert severity="warning">{t('settings.cardNexus.missingScopes', { scopes: data.missingScopes.join(', ') })}</Alert>
        )}
      </Stack>
    </Paper>
  );
}

function Webhooks({ url }: { url: string }) {
  const { t } = useTranslation();
  const [copied, setCopied] = useState(false);
  return (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Stack spacing={1.5}>
        <Typography variant="subtitle1">{t('settings.cardNexus.webhooks')}</Typography>
        <Typography variant="body2" color="text.secondary">
          {t('settings.cardNexus.webhooksHelp')}
        </Typography>
        <TextField
          size="small"
          fullWidth
          label={t('settings.cardNexus.webhookUrl')}
          value={url}
          helperText={copied ? t('settings.cardNexus.copied') : undefined}
          slotProps={{
            input: {
              readOnly: true,
              endAdornment: (
                <InputAdornment position="end">
                  <Tooltip title={t('settings.cardNexus.copyUrl')}>
                    <IconButton
                      size="small"
                      edge="end"
                      aria-label={t('settings.cardNexus.copyUrl')}
                      onClick={() => void copyToClipboard(url).then(setCopied)}
                    >
                      <ContentCopyIcon fontSize="small" />
                    </IconButton>
                  </Tooltip>
                </InputAdornment>
              ),
            },
          }}
        />
      </Stack>
    </Paper>
  );
}
