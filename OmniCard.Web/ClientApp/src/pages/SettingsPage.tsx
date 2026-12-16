import { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  IconButton,
  InputAdornment,
  LinearProgress,
  MenuItem,
  Paper,
  Slider,
  Stack,
  Switch,
  Tab,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Tabs,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import DeleteIcon from '@mui/icons-material/Delete';
import ContentCopyIcon from '@mui/icons-material/ContentCopy';
import EditIcon from '@mui/icons-material/Edit';
import KeyIcon from '@mui/icons-material/Key';
import PinOffIcon from '@mui/icons-material/PhonelinkLock';
import Link from '@mui/material/Link';
import StarIcon from '@mui/icons-material/Star';
import { api, ApiError } from '../api/client';
import type { ComponentDto, EbaySellingSettingsDto, RoleDto, UserDto } from '../api/types';
import { LocationPickerDialog } from '../components/dialogs/LocationPickerDialog';
import { useSite } from '../context/SiteContext';
import { DeckTypesCard } from '../components/settings/DeckTypesCard';
import { TagRulesCard } from '../components/settings/TagRulesCard';
import { PricingRulesCard } from '../components/pricing/PricingRulesCard';
import { BulkPricingCard } from '../components/pricing/BulkPricingCard';
import { LabelTemplatesCard } from '../components/settings/LabelTemplatesCard';
import { RolesCard } from '../components/settings/RolesCard';
import { SitesCard } from '../components/settings/SitesCard';
import { ResetCollectionCard } from '../components/settings/ResetCollectionCard';
import { ScanFoldersCard } from '../components/settings/ScanFoldersCard';
import { ScannerProfilesCard } from '../components/settings/ScannerProfilesCard';
import { CatalogScheduleCard } from '../components/settings/CatalogScheduleCard';
import { SetCodesCard } from '../components/settings/SetCodesCard';
import { EbayConnectDialog } from '../components/settings/EbayConnectDialog';
import { PermissionChecklist } from '../components/settings/PermissionChecklist';
import { usePermissions } from '../context/usePermissions';
import { useEdition } from '../context/useEdition';
import { BackupCard } from '../components/settings/BackupCard';
import { TransferCard } from '../components/settings/TransferCard';
import { currencySymbol } from '../lib/scanBadges';
import { generateSetupKey, isValidSetupKey, SETUP_KEY_MAX, SETUP_KEY_MIN } from '../lib/setupKeys';
import { ENGLISH, languageName } from '../lib/cardLanguages';
import { useFormatters } from '../i18n/format';
import {
  usePreviewScale,
  setPreviewScale,
  PREVIEW_SCALE_MIN,
  PREVIEW_SCALE_MAX,
  PREVIEW_BASE_WIDTH,
  PREVIEW_BASE_MAX_HEIGHT,
} from '../lib/previewScale';
import { KioskSettingsCard } from '../components/kiosk/KioskSettingsCard';
import { IntakeSettingsCard } from '../components/intake/IntakeSettingsCard';
import { CounterSettingsCard } from '../components/counter/CounterSettingsCard';
import { AuditLogCard } from '../components/settings/AuditLogCard';
import { DepartmentsCard } from '../components/settings/DepartmentsCard';
import { useIsPhone } from '../lib/responsive';

import { SelectField } from '../components/SelectField';
const OPERATIONS: { key: 'prices' | 'bulk' | 'hashes' | 'images' | 'sealed' }[] = [
  { key: 'prices' },
  { key: 'bulk' },
  { key: 'hashes' },
  { key: 'images' },
  { key: 'sealed' },
];

/**
 * Per-game "languages to download" checklist. English is always on (it anchors matching and prices).
 * Toggling saves straight away; the next "Download catalog" fetches the ticked languages and prunes
 * un-ticked ones. Games whose source is English-only get an explanatory note instead.
 */
function CatalogLanguages({ game, disabled }: { game: string; disabled: boolean }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const canEdit = can('catalog.refresh');
  const languages = useQuery({ queryKey: ['catalog-languages'], queryFn: api.catalogLanguages });
  const entry = languages.data?.find((l) => l.game === game);

  const save = useMutation({
    mutationFn: (selected: string[]) => api.catalogSetLanguages(game, selected),
    onSuccess: (updated) =>
      qc.setQueryData(['catalog-languages'], (prev: typeof languages.data) =>
        prev?.map((l) => (l.game === updated.game ? updated : l)),
      ),
  });

  if (!entry) return null;
  const selected = new Set(entry.selected);
  const toggle = (code: string, on: boolean) => {
    const next = new Set(selected);
    if (on) next.add(code);
    else next.delete(code);
    save.mutate(entry.downloadable.filter((c) => next.has(c)));
  };

  return (
    <Box>
      <Typography variant="subtitle2">{t('settings.catalog.languages.heading')}</Typography>
      {entry.downloadable.length <= 1 ? (
        <Typography variant="body2" color="text.secondary">
          {t('settings.catalog.languages.englishOnly')}
        </Typography>
      ) : (
        <>
          <Typography variant="body2" color="text.secondary" sx={{ mb: 0.5 }}>
            {t('settings.catalog.languages.help')}
          </Typography>
          <Stack direction="row" flexWrap="wrap" useFlexGap columnGap={1}>
            {entry.downloadable.map((code) => (
              <FormControlLabel
                key={code}
                label={languageName(t, code)}
                control={
                  <Checkbox
                    size="small"
                    checked={selected.has(code)}
                    disabled={code === ENGLISH || disabled || !canEdit || save.isPending}
                    onChange={(e) => toggle(code, e.target.checked)}
                  />
                }
              />
            ))}
          </Stack>
          {game === 'Mtg' && entry.selected.length > 1 && (
            <Typography variant="caption" color="text.secondary" display="block">
              {t('settings.catalog.languages.mtgSizeWarning')}
            </Typography>
          )}
          <Typography variant="caption" color="text.secondary" display="block">
            {t('settings.catalog.languages.pricesNote')}
          </Typography>
          {save.isSuccess && (
            <Typography variant="caption" color="success.main" display="block">
              {t('settings.catalog.languages.saved')}
            </Typography>
          )}
          {save.error && <Alert severity="error">{(save.error as Error).message}</Alert>}
        </>
      )}
    </Box>
  );
}

function CatalogCard() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const games = useQuery({ queryKey: ['games'], queryFn: api.games });
  const [game, setGame] = useState('Mtg');

  const status = useQuery({
    queryKey: ['catalog-status'],
    queryFn: api.catalogStatus,
    // Poll quickly while a job is running so progress updates live; slowly otherwise, so a job the
    // update schedule starts in the background still shows up.
    refetchInterval: (q) => (q.state.data?.running ? 1500 : 15000),
  });

  const refresh = useMutation({
    mutationFn: ({ op }: { op: 'prices' | 'bulk' | 'hashes' | 'images' | 'sealed' }) => api.catalogRefresh(game, op),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['catalog-status'] }),
  });

  const running = status.data?.running;
  const recent = status.data?.recent ?? [];

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 640 }}>
      <Typography variant="h6" gutterBottom>
        {t('settings.catalog.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {t('settings.catalog.description')}
      </Typography>

      <Stack spacing={2} sx={{ mt: 1 }}>
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap alignItems="center">
          <SelectField
            size="small"
            label={t('common.labels.game')}
            value={game}
            onChange={(e) => setGame(e.target.value)}
            sx={{ minWidth: 180 }}
            disabled={!!running}
          >
            {games.data?.map((g) => (
              <MenuItem key={g.id} value={g.id}>
                {g.displayName}
              </MenuItem>
            ))}
          </SelectField>
          {OPERATIONS.map((o) => (
            <Button
              key={o.key}
              variant="outlined"
              disabled={!!running || refresh.isPending}
              onClick={() => refresh.mutate({ op: o.key })}
            >
              {t(`settings.catalog.operations.${o.key}`)}
            </Button>
          ))}
        </Stack>

        <CatalogLanguages game={game} disabled={!!running} />

        {refresh.error && <Alert severity="error">{(refresh.error as Error).message}</Alert>}

        {running && (
          <Alert severity="info" icon={false}>
            <Typography variant="body2" fontWeight={600}>
              {t(running.scheduled ? 'settings.catalog.runningScheduled' : 'settings.catalog.running', {
                game: running.game,
                operation: running.operation,
              })}
            </Typography>
            <Typography variant="caption" color="text.secondary">
              {running.message}
            </Typography>
            <LinearProgress sx={{ mt: 1 }} />
          </Alert>
        )}

        {recent.length > 0 && (
          <Stack spacing={0.5}>
            <Typography variant="subtitle2">{t('settings.catalog.recentHeading')}</Typography>
            {recent.map((j, i) => (
              <Typography key={i} variant="caption" color="text.secondary">
                {t(j.scheduled ? 'settings.catalog.recentItemScheduled' : 'settings.catalog.recentItem', {
                  icon: j.state === 'succeeded' ? '✓' : '✗',
                  game: j.game,
                  operation: j.operation,
                  message: j.message,
                })}
              </Typography>
            ))}
          </Stack>
        )}
      </Stack>
    </Paper>
  );
}

function EbayCard() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const [params, setParams] = useSearchParams();
  const status = useQuery({ queryKey: ['ebay-status'], queryFn: api.ebayStatus });

  const disconnect = useMutation({
    mutationFn: () => api.ebayDisconnect(),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['ebay-status'] }),
  });
  const setup = useMutation({ mutationFn: () => api.ebaySetup() });

  // One-time feedback from the OAuth callback redirect (?ebay=connected|failed|misconfigured).
  const ebayParam = params.get('ebay');
  const clearParam = () => {
    params.delete('ebay');
    setParams(params, { replace: true });
  };

  // Connecting is an external redirect, so the cached ebay-status (fetched before connecting) is now
  // stale. Refetch it when we land back on ?ebay=connected so the status chip reflects the new state.
  useEffect(() => {
    if (ebayParam === 'connected') qc.invalidateQueries({ queryKey: ['ebay-status'] });
  }, [ebayParam, qc]);

  // Connecting happens in EbayConnectDialog (eBay opens in a new tab; the user pastes the address it
  // lands on, or the callback finishes it). Reuse the ?ebay= marker for the success message.
  const [connectOpen, setConnectOpen] = useState(false);
  const onConnectClose = useCallback(
    (connected: boolean) => {
      setConnectOpen(false);
      if (!connected) return;
      qc.invalidateQueries({ queryKey: ['ebay-status'] });
      params.set('ebay', 'connected');
      setParams(params, { replace: true });
    },
    [params, setParams, qc],
  );

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 640 }}>
      <Typography variant="h6" gutterBottom>
        {t('settings.ebay.title')}
      </Typography>

      {ebayParam === 'connected' && (
        <Alert severity="success" onClose={clearParam} sx={{ mb: 2 }}>
          {t('settings.ebay.connected')}
        </Alert>
      )}
      {ebayParam === 'failed' && (
        <Alert severity="error" onClose={clearParam} sx={{ mb: 2 }}>
          {t('settings.ebay.failed')}
        </Alert>
      )}
      {ebayParam === 'misconfigured' && (
        <Alert severity="warning" onClose={clearParam} sx={{ mb: 2 }}>
          {t('settings.ebay.misconfigured')}
        </Alert>
      )}

      {status.isLoading || !status.data ? (
        <CircularProgress size={24} />
      ) : (
        <Stack spacing={2}>
          <Stack direction="row" spacing={1} alignItems="center">
            <Typography variant="body2">{t('settings.ebay.statusLabel')}</Typography>
            {status.data.connected ? (
              <Chip color="success" size="small" label={t('settings.ebay.connectedChip')} />
            ) : status.data.configured ? (
              <Chip color="default" size="small" label={t('settings.ebay.notConnectedChip')} />
            ) : (
              <Chip color="warning" size="small" label={t('settings.ebay.notConfiguredChip')} />
            )}
          </Stack>

          {!status.data.configured && (
            <Alert severity="info">
              {t('settings.ebay.missingCredentialsBefore', {
                missing: status.data.missingConfig.join(', '),
              })}
              <code>eBay</code>
              {t('settings.ebay.missingCredentialsAfter')}
            </Alert>
          )}

          <Stack direction="row" spacing={1}>
            {status.data.connected ? (
              <>
                <Button
                  variant="outlined"
                  disabled={setup.isPending}
                  onClick={() => setup.mutate()}
                >
                  {setup.isPending ? t('settings.ebay.runningSetup') : t('settings.ebay.runSellerSetup')}
                </Button>
                <Button
                  color="error"
                  variant="outlined"
                  disabled={disconnect.isPending}
                  onClick={() => disconnect.mutate()}
                >
                  {t('settings.ebay.disconnect')}
                </Button>
              </>
            ) : (
              <>
                {/* Through the broker, eBay sends this tab straight back here; otherwise the dialog
                    walks through pasting the address eBay lands on. */}
                <Button
                  variant="contained"
                  disabled={!status.data.configured}
                  onClick={() => {
                    if (status.data.usesBroker) window.location.href = api.ebayConnectUrl;
                    else setConnectOpen(true);
                  }}
                >
                  {t('settings.ebay.connect')}
                </Button>
                {status.data.usesBroker && status.data.configured && (
                  <Button onClick={() => setConnectOpen(true)}>{t('settings.ebay.pasteInstead')}</Button>
                )}
              </>
            )}
          </Stack>
          <EbayConnectDialog
            open={connectOpen}
            onClose={onConnectClose}
            showCallbackTip={!status.data.usesBroker}
          />

          {setup.data && (
            <Alert severity={setup.data.success ? 'success' : 'error'}>
              {setup.data.success ? t('settings.ebay.setupComplete') : t('settings.ebay.setupFailed')}
              {setup.data.message ? ` ${setup.data.message}` : ''}
            </Alert>
          )}
          {setup.error && <Alert severity="error">{(setup.error as Error).message}</Alert>}
        </Stack>
      )}
    </Paper>
  );
}

/** Editable eBay seller settings: the inventory-location address and the shipping/return policy inputs
 * that "Run seller setup" consumes. The address is required before setup can create an eBay inventory
 * location. Editing requires the ebay.manage permission; read-only setup results (policy ids / when
 * setup last completed) are shown for reference. */
function EbaySellingCard() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const fmt = useFormatters();
  const { can } = usePermissions();
  const canManage = can('ebay.manage');
  const selling = useQuery({ queryKey: ['ebay-selling'], queryFn: api.ebaySelling });

  const [form, setForm] = useState<EbaySellingSettingsDto>({
    locationName: '', addressLine1: '', addressLine2: '', city: '', state: '', postalCode: '',
    country: 'US', phone: '', freeShipping: true, shippingCost: 0, handlingTimeDays: 1,
    shippingServiceCode: 'USPSPriority', returnsAccepted: true, returnWindowDays: 30,
    returnShippingPaidBy: 'Buyer', locationProvisioned: false, fulfillmentPolicyId: null,
    paymentPolicyId: null, returnPolicyId: null, setupCompletedAt: null,
  });

  // Seed the form once the server data loads (and after a save re-fetches canonical values).
  useEffect(() => {
    if (selling.data) setForm(selling.data);
  }, [selling.data]);

  const save = useMutation({
    mutationFn: () => api.ebaySellingSave(form),
    onSuccess: (data) => {
      qc.setQueryData(['ebay-selling'], data);
      qc.invalidateQueries({ queryKey: ['ebay-selling'] });
    },
  });

  const set = <K extends keyof EbaySellingSettingsDto>(key: K, value: EbaySellingSettingsDto[K]) =>
    setForm((prev) => ({ ...prev, [key]: value }));

  const text = (label: string, key: keyof EbaySellingSettingsDto, width = 260, required = false) => (
    <TextField
      size="small"
      label={label}
      required={required}
      value={(form[key] as string | null) ?? ''}
      disabled={!canManage}
      onChange={(e) => set(key, e.target.value as EbaySellingSettingsDto[typeof key])}
      sx={{ width }}
    />
  );

  const addressComplete =
    !!form.addressLine1?.trim() && !!form.city?.trim() && !!form.postalCode?.trim() && !!form.country?.trim();

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 720 }}>
      <Typography variant="h6" gutterBottom>
        {t('settings.ebay.selling.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {t('settings.ebay.selling.description')}
      </Typography>

      {selling.isLoading || !selling.data ? (
        <CircularProgress size={24} sx={{ mt: 1 }} />
      ) : (
        <Stack spacing={3} sx={{ mt: 1 }}>
          {/* Inventory location address */}
          <Box>
            <Typography variant="subtitle2" gutterBottom>
              {t('settings.ebay.selling.addressSection')}
            </Typography>
            {!addressComplete && (
              <Alert severity="warning" sx={{ mb: 1.5 }}>
                {t('settings.ebay.selling.addressRequired')}
              </Alert>
            )}
            <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap>
              {text(t('settings.ebay.selling.locationName'), 'locationName', 260)}
              {text(t('settings.ebay.selling.addressLine1'), 'addressLine1', 340, true)}
              {text(t('settings.ebay.selling.addressLine2'), 'addressLine2', 340)}
              {text(t('settings.ebay.selling.city'), 'city', 220, true)}
              {text(t('settings.ebay.selling.state'), 'state', 120)}
              {text(t('settings.ebay.selling.postalCode'), 'postalCode', 160, true)}
              {text(t('settings.ebay.selling.country'), 'country', 140, true)}
              {text(t('settings.ebay.selling.phone'), 'phone', 200)}
            </Stack>
          </Box>

          {/* Shipping policy */}
          <Box>
            <Typography variant="subtitle2" gutterBottom>
              {t('settings.ebay.selling.shippingSection')}
            </Typography>
            <Stack direction="row" spacing={2} alignItems="center" flexWrap="wrap" useFlexGap>
              <FormControlLabel
                control={
                  <Switch
                    checked={form.freeShipping}
                    disabled={!canManage}
                    onChange={(e) => set('freeShipping', e.target.checked)}
                  />
                }
                label={t('settings.ebay.selling.freeShipping')}
              />
              <TextField
                size="small"
                type="number"
                label={t('settings.ebay.selling.shippingCost')}
                value={String(form.shippingCost)}
                disabled={!canManage || form.freeShipping}
                onChange={(e) => set('shippingCost', Number(e.target.value) || 0)}
                inputProps={{ min: 0, step: 0.5 }}
                sx={{ width: 160 }}
              />
              <TextField
                size="small"
                type="number"
                label={t('settings.ebay.selling.handlingTimeDays')}
                value={String(form.handlingTimeDays)}
                disabled={!canManage}
                onChange={(e) => set('handlingTimeDays', Number(e.target.value) || 0)}
                inputProps={{ min: 0, max: 30, step: 1 }}
                sx={{ width: 180 }}
              />
              <SelectField
                size="small"
                label={t('settings.ebay.selling.shippingService')}
                value={form.shippingServiceCode}
                disabled={!canManage}
                onChange={(e) => set('shippingServiceCode', e.target.value)}
                sx={{ width: 220 }}
              >
                <MenuItem value="USPSPriority">USPS Priority</MenuItem>
                <MenuItem value="USPSGroundAdvantage">USPS Ground Advantage</MenuItem>
                <MenuItem value="USPSFirstClass">USPS First Class</MenuItem>
                <MenuItem value="USPSMediaMail">USPS Media Mail</MenuItem>
              </SelectField>
            </Stack>
          </Box>

          {/* Return policy */}
          <Box>
            <Typography variant="subtitle2" gutterBottom>
              {t('settings.ebay.selling.returnsSection')}
            </Typography>
            <Stack direction="row" spacing={2} alignItems="center" flexWrap="wrap" useFlexGap>
              <FormControlLabel
                control={
                  <Switch
                    checked={form.returnsAccepted}
                    disabled={!canManage}
                    onChange={(e) => set('returnsAccepted', e.target.checked)}
                  />
                }
                label={t('settings.ebay.selling.returnsAccepted')}
              />
              <TextField
                size="small"
                type="number"
                label={t('settings.ebay.selling.returnWindowDays')}
                value={String(form.returnWindowDays)}
                disabled={!canManage || !form.returnsAccepted}
                onChange={(e) => set('returnWindowDays', Number(e.target.value) || 0)}
                inputProps={{ min: 1, max: 90, step: 1 }}
                sx={{ width: 180 }}
              />
              <SelectField
                size="small"
                label={t('settings.ebay.selling.returnShippingPaidBy')}
                value={form.returnShippingPaidBy}
                disabled={!canManage || !form.returnsAccepted}
                onChange={(e) => set('returnShippingPaidBy', e.target.value as 'Buyer' | 'Seller')}
                sx={{ width: 220 }}
              >
                <MenuItem value="Buyer">{t('settings.ebay.selling.payerBuyer')}</MenuItem>
                <MenuItem value="Seller">{t('settings.ebay.selling.payerSeller')}</MenuItem>
              </SelectField>
            </Stack>
          </Box>

          {/* Setup status (read-only) */}
          <Box>
            <Typography variant="subtitle2" gutterBottom>
              {t('settings.ebay.selling.statusSection')}
            </Typography>
            <Stack spacing={0.5}>
              <Typography variant="body2" color="text.secondary">
                {t('settings.ebay.selling.locationProvisioned')}:{' '}
                {form.locationProvisioned ? t('common.actions.yes') : t('common.actions.no')}
              </Typography>
              <Typography variant="body2" color="text.secondary">
                {t('settings.ebay.selling.policiesCreated')}:{' '}
                {[form.fulfillmentPolicyId, form.paymentPolicyId, form.returnPolicyId].filter(Boolean).length}/3
              </Typography>
              {form.setupCompletedAt && (
                <Typography variant="body2" color="text.secondary">
                  {t('settings.ebay.selling.setupCompletedAt')}: {fmt.dateTime(form.setupCompletedAt)}
                </Typography>
              )}
            </Stack>
          </Box>

          {canManage && (
            <Box>
              <Button variant="contained" disabled={save.isPending} onClick={() => save.mutate()}>
                {save.isPending ? t('common.states.saving') : t('settings.ebay.selling.save')}
              </Button>
            </Box>
          )}
          {save.isSuccess && <Alert severity="success">{t('settings.ebay.selling.saved')}</Alert>}
          {save.error && <Alert severity="error">{(save.error as Error).message}</Alert>}
        </Stack>
      )}
    </Paper>
  );
}

function SalesCard() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  // Each site has its own for-sale location (picked cards never move to another building). This card
  // edits the one of the top-bar site; with several sites and All Sites picked it asks for a site.
  const { siteId, sites, multiSite } = useSite();
  const defaultSite = sites.find((s) => s.isDefault);
  const forSaleSite = siteId ?? (multiSite ? undefined : defaultSite?.id);
  const forSaleSiteName = sites.find((s) => s.id === forSaleSite)?.name;
  const settings = useQuery({ queryKey: ['settings', forSaleSite ?? null], queryFn: () => api.settings(forSaleSite) });
  const locations = useQuery({ queryKey: ['locations', undefined], queryFn: () => api.locations() });
  const [pickOpen, setPickOpen] = useState(false);

  const save = useMutation({
    mutationFn: (body: {
      forSaleLocationId: number | null;
      movePickedToForSaleLocation: boolean;
      orderSearchAllGames?: boolean;
    }) => api.settingsUpdate({ ...body, siteId: forSaleSite }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['settings'] }),
  });

  const currentId = settings.data?.forSaleLocationId ?? null;
  const currentName = locations.data?.find((l) => l.id === currentId)?.name;
  const moveEnabled = settings.data?.movePickedToForSaleLocation ?? true;
  const allGames = settings.data?.orderSearchAllGames ?? false;

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 640 }}>
      <Typography variant="h6" gutterBottom>
        {t('settings.sales.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {t('settings.sales.description')}
      </Typography>

      {settings.isLoading ? (
        <CircularProgress size={24} sx={{ mt: 1 }} />
      ) : (
        <Stack spacing={1} sx={{ mt: 1 }}>
          {forSaleSite === undefined ? (
            <Typography variant="body2" color="text.secondary">
              {t('settings.sales.pickSite')}
            </Typography>
          ) : (
          <Stack direction="row" spacing={1} alignItems="center">
            <Box sx={{ flexGrow: 1 }}>
              <Typography variant="caption" color="text.secondary">
                {multiSite && forSaleSiteName
                  ? t('settings.sales.forSaleLocationSite', { site: forSaleSiteName })
                  : t('settings.sales.forSaleLocation')}
              </Typography>
              <Typography variant="body2">
                {currentName ?? (currentId != null ? `#${currentId}` : t('settings.sales.none'))}
              </Typography>
            </Box>
            <Button size="small" disabled={!moveEnabled} onClick={() => setPickOpen(true)}>
              {t('common.actions.change')}
            </Button>
            {currentId != null && (
              <Button
                size="small"
                color="error"
                disabled={save.isPending || !moveEnabled}
                onClick={() => save.mutate({ forSaleLocationId: null, movePickedToForSaleLocation: moveEnabled })}
              >
                {t('common.actions.clear')}
              </Button>
            )}
          </Stack>
          )}
          <FormControlLabel
            control={
              <Switch
                checked={moveEnabled}
                disabled={save.isPending}
                onChange={(e) =>
                  save.mutate({ forSaleLocationId: currentId, movePickedToForSaleLocation: e.target.checked })
                }
              />
            }
            label={t('settings.sales.moveSwitch')}
          />
          <Typography variant="caption" color="text.secondary">
            {moveEnabled ? t('settings.sales.moveOn') : t('settings.sales.moveOff')}
          </Typography>
          <FormControlLabel
            control={
              <Switch
                checked={allGames}
                disabled={save.isPending}
                onChange={(e) =>
                  save.mutate({
                    forSaleLocationId: currentId,
                    movePickedToForSaleLocation: moveEnabled,
                    orderSearchAllGames: e.target.checked,
                  })
                }
              />
            }
            label={t('settings.sales.allGamesSwitch')}
          />
          <Typography variant="caption" color="text.secondary">
            {allGames ? t('settings.sales.allGamesOn') : t('settings.sales.allGamesOff')}
          </Typography>
          {save.error && <Alert severity="error">{(save.error as Error).message}</Alert>}
        </Stack>
      )}

      <LocationPickerDialog
        open={pickOpen}
        title={t('settings.sales.forSaleLocation')}
        siteIds={forSaleSite !== undefined ? [forSaleSite] : undefined}
        onPick={(id) => {
          setPickOpen(false);
          save.mutate({ forSaleLocationId: id, movePickedToForSaleLocation: moveEnabled });
        }}
        onClose={() => setPickOpen(false)}
      />
    </Paper>
  );
}

function AppearanceCard() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const scale = usePreviewScale();

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 640 }}>
      <Typography variant="h6" gutterBottom>
        {t('settings.appearance.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {t('settings.appearance.description', { max: PREVIEW_SCALE_MAX })}
      </Typography>

      <Stack direction="row" spacing={3} alignItems="center" sx={{ mt: 1 }}>
        <Box sx={{ flex: 1 }}>
          <Slider
            value={scale}
            min={PREVIEW_SCALE_MIN}
            max={PREVIEW_SCALE_MAX}
            step={10}
            marks={[
              { value: 100, label: fmt.percent(1, 0) },
              { value: 200, label: fmt.percent(2, 0) },
              { value: 300, label: fmt.percent(3, 0) },
            ]}
            valueLabelDisplay="auto"
            valueLabelFormat={(v) => fmt.percent(v / 100, 0)}
            onChange={(_, v) => setPreviewScale(v as number)}
          />
          <Typography variant="caption" color="text.secondary">
            {t('settings.appearance.popup', {
              width: fmt.number(Math.round((PREVIEW_BASE_WIDTH * scale) / 100)),
              height: fmt.number(Math.round((PREVIEW_BASE_MAX_HEIGHT * scale) / 100)),
            })}
          </Typography>
        </Box>
        {/* Compact proportional swatch — capped to a display size so the panel never blows out. */}
        <Box
          sx={{
            width: (80 * scale) / 100,
            height: (112 * scale) / 100,
            flexShrink: 0,
            borderRadius: 1,
            border: '1px dashed',
            borderColor: 'divider',
            bgcolor: 'action.hover',
            display: 'flex',
            alignItems: 'center',
            justifyContent: 'center',
            transition: 'width 0.1s, height 0.1s',
          }}
        >
          <Typography variant="caption" color="text.secondary">
            {fmt.percent(scale / 100, 0)}
          </Typography>
        </Box>
      </Stack>
    </Paper>
  );
}

/** Setup-key input with a "Generate" button. The admin gives this key to the user, who enters it at
 * sign-in to choose their own password (new account or required reset). Shown in clear text so it can
 * be read out or copied. */
function SetupKeyField({
  value,
  onChange,
  autoFocus,
}: {
  value: string;
  onChange: (v: string) => void;
  autoFocus?: boolean;
}) {
  const { t } = useTranslation();
  const invalid = value.length > 0 && !isValidSetupKey(value);
  return (
    <TextField
      label={t('settings.users.setupKey')}
      size="small"
      value={value}
      autoFocus={autoFocus}
      autoComplete="off"
      inputProps={{ spellCheck: false, style: { fontFamily: 'monospace', letterSpacing: 1 } }}
      onChange={(e) => onChange(e.target.value)}
      error={invalid}
      helperText={
        invalid
          ? t('settings.users.setupKeyInvalid', { min: SETUP_KEY_MIN, max: SETUP_KEY_MAX })
          : t('settings.users.setupKeyHelper')
      }
      InputProps={{
        endAdornment: (
          <InputAdornment position="end">
            <Tooltip title={t('settings.users.copySetupKey')}>
              <span>
                <IconButton
                  size="small"
                  edge="end"
                  disabled={!value}
                  onClick={() => void navigator.clipboard?.writeText(value.trim())}
                >
                  <ContentCopyIcon fontSize="small" />
                </IconButton>
              </span>
            </Tooltip>
            <Button size="small" sx={{ ml: 1 }} onClick={() => onChange(generateSetupKey())}>
              {t('settings.users.generateSetupKey')}
            </Button>
          </InputAdornment>
        ),
      }}
    />
  );
}

/** Admin creates an account: username, optional email, a setup key (no password; the user picks one at
 * first sign-in), role, and the admin flag. */
function CreateUserDialog({
  open,
  onClose,
  onSubmit,
  pending,
  error,
  roles,
}: {
  open: boolean;
  onClose: () => void;
  onSubmit: (v: {
    username: string;
    email: string | null;
    setupKey: string;
    isAdmin: boolean;
    roleId: number | null;
  }) => void;
  pending: boolean;
  error?: string | null;
  roles?: RoleDto[];
}) {
  const { t } = useTranslation();
  const [username, setUsername] = useState('');
  const [email, setEmail] = useState('');
  const [setupKey, setSetupKey] = useState(() => generateSetupKey());
  const [isAdmin, setIsAdmin] = useState(false);
  const [roleId, setRoleId] = useState<number | ''>('');

  // Reset fields whenever the dialog is (re)opened, with a fresh suggested key.
  const reset = () => {
    setUsername('');
    setEmail('');
    setSetupKey(generateSetupKey());
    setIsAdmin(false);
    setRoleId('');
  };

  const submit = () =>
    onSubmit({
      username: username.trim(),
      email: email.trim() || null,
      setupKey: setupKey.trim(),
      isAdmin,
      roleId: roleId === '' ? null : roleId,
    });

  const canSubmit = !!username.trim() && isValidSetupKey(setupKey) && !pending;

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs" TransitionProps={{ onExited: reset }}>
      <DialogTitle>{t('settings.users.addUser')}</DialogTitle>
      <DialogContent>
        <Stack
          component="form"
          spacing={2}
          sx={{ mt: 1 }}
          onSubmit={(e) => {
            e.preventDefault();
            if (canSubmit) submit();
          }}
        >
          <TextField
            label={t('settings.users.username')}
            size="small"
            value={username}
            autoFocus
            onChange={(e) => setUsername(e.target.value)}
          />
          <TextField
            type="email"
            label={t('settings.users.emailOptional')}
            size="small"
            value={email}
            autoComplete="off"
            onChange={(e) => setEmail(e.target.value)}
            helperText={t('settings.users.emailHelper')}
          />
          <SetupKeyField value={setupKey} onChange={setSetupKey} />
          {roles && !isAdmin && (
            <SelectField
              label={t('settings.users.role')}
              size="small"
              value={roleId}
              onChange={(e) => setRoleId(e.target.value === '' ? '' : Number(e.target.value))}
              helperText={t('settings.users.roleHelper')}
            >
              <MenuItem value="">{t('settings.users.noRole')}</MenuItem>
              {roles.map((r) => (
                <MenuItem key={r.id} value={r.id}>
                  {r.name}
                </MenuItem>
              ))}
            </SelectField>
          )}
          <FormControlLabel
            control={<Checkbox checked={isAdmin} onChange={(e) => setIsAdmin(e.target.checked)} />}
            label={t('settings.users.administratorFullAccess')}
          />
          {error && <Alert severity="error">{error}</Alert>}
          {/* Hidden submit so Enter works. */}
          <button type="submit" style={{ display: 'none' }} />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={!canSubmit} onClick={submit}>
          {pending ? t('common.states.saving') : t('common.actions.create')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** Admin requires a password reset: the user's password stops working and they must enter the setup key
 * shown here (which the admin passes on) at their next sign-in to choose a new one. */
function RequireResetDialog({
  user,
  onClose,
  onSubmit,
  pending,
  error,
}: {
  user: UserDto | null;
  onClose: () => void;
  onSubmit: (setupKey: string) => void;
  pending: boolean;
  error?: string | null;
}) {
  const { t } = useTranslation();
  const [setupKey, setSetupKey] = useState(() => generateSetupKey());
  const canSubmit = isValidSetupKey(setupKey) && !pending;
  const submit = () => onSubmit(setupKey.trim());

  return (
    <Dialog
      open={!!user}
      onClose={onClose}
      fullWidth
      maxWidth="xs"
      TransitionProps={{ onExited: () => setSetupKey(generateSetupKey()) }}
    >
      <DialogTitle>
        {user ? t('settings.users.requireResetTitleFor', { username: user.username }) : t('settings.users.requireResetTitle')}
      </DialogTitle>
      <DialogContent>
        <Stack
          component="form"
          spacing={2}
          sx={{ mt: 1 }}
          onSubmit={(e) => {
            e.preventDefault();
            if (canSubmit) submit();
          }}
        >
          <Typography variant="body2" color="text.secondary">
            {t('settings.users.requireResetDescription')}
          </Typography>
          <SetupKeyField value={setupKey} onChange={setSetupKey} autoFocus />
          {error && <Alert severity="error">{error}</Alert>}
          <button type="submit" style={{ display: 'none' }} />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" color="warning" disabled={!canSubmit} onClick={submit}>
          {pending ? t('common.states.saving') : t('settings.users.requireResetButton')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** Admin edit of a user's access: assigned role, per-user grant/deny overrides, and the admin flag.
 * Admins bypass roles/overrides, so those controls disable when "Administrator" is ticked. */
function UserEditDialog({
  user,
  roles,
  onClose,
  onSaved,
}: {
  user: UserDto;
  roles: RoleDto[];
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const catalog = useQuery({ queryKey: ['permission-catalog'], queryFn: api.permissionCatalog });
  const [roleId, setRoleId] = useState<number | ''>(user.roleId ?? '');
  const [grant, setGrant] = useState<string[]>(user.grant ?? []);
  const [deny, setDeny] = useState<string[]>(user.deny ?? []);
  const [isAdmin, setIsAdmin] = useState(user.isAdmin);
  const [email, setEmail] = useState(user.email ?? '');

  const save = useMutation({
    mutationFn: () =>
      api.userUpdate(user.id, {
        email: email.trim() || null,
        roleId: roleId === '' ? null : roleId,
        grant,
        deny,
        isAdmin,
      }),
    onSuccess: () => {
      // Effective permissions changed — refresh the current session's own status too.
      qc.invalidateQueries({ queryKey: ['auth-status'] });
      onSaved();
    },
  });

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="md">
      <DialogTitle>{t('settings.users.editAccessTitle', { username: user.username })}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <TextField
            type="email"
            label={t('settings.users.emailOptional')}
            size="small"
            value={email}
            autoComplete="off"
            onChange={(e) => setEmail(e.target.value)}
            helperText={t('settings.users.emailHelper')}
            sx={{ maxWidth: 420 }}
          />
          <FormControlLabel
            control={<Checkbox checked={isAdmin} onChange={(e) => setIsAdmin(e.target.checked)} />}
            label={t('settings.users.administratorFullAccess')}
            disabled={user.isSystem}
          />
          {!isAdmin && (
            <>
              <SelectField
                label={t('settings.users.role')}
                size="small"
                value={roleId}
                onChange={(e) => setRoleId(e.target.value === '' ? '' : Number(e.target.value))}
                sx={{ maxWidth: 320 }}
              >
                <MenuItem value="">{t('settings.users.noRole')}</MenuItem>
                {roles.map((r) => (
                  <MenuItem key={r.id} value={r.id}>
                    {r.name}
                  </MenuItem>
                ))}
              </SelectField>
              <Box>
                <Typography variant="subtitle2" gutterBottom>
                  {t('settings.users.grantHeading')}
                </Typography>
                <Typography variant="caption" color="text.secondary">
                  {t('settings.users.grantHelper')}
                </Typography>
                <Box sx={{ mt: 1 }}>
                  <PermissionChecklist catalog={catalog.data} selected={grant} onChange={setGrant} />
                </Box>
              </Box>
              <Box>
                <Typography variant="subtitle2" gutterBottom>
                  {t('settings.users.denyHeading')}
                </Typography>
                <Typography variant="caption" color="text.secondary">
                  {t('settings.users.denyHelper')}
                </Typography>
                <Box sx={{ mt: 1 }}>
                  <PermissionChecklist catalog={catalog.data} selected={deny} onChange={setDeny} />
                </Box>
              </Box>
            </>
          )}
          {save.error instanceof ApiError && <Alert severity="error">{save.error.message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={save.isPending} onClick={() => save.mutate()}>
          {save.isPending ? t('common.states.saving') : t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** Admin-only management of all accounts (create / edit / delete / require a password reset). */
function ManageUsersCard() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const usersQuery = useQuery({ queryKey: ['users'], queryFn: api.users });
  const rolesQuery = useQuery({ queryKey: ['roles'], queryFn: api.roles });
  const [createOpen, setCreateOpen] = useState(false);
  const [resetFor, setResetFor] = useState<UserDto | null>(null);
  const [editFor, setEditFor] = useState<UserDto | null>(null);

  const roleName = (id: number | null | undefined) =>
    id == null ? null : rolesQuery.data?.find((r) => r.id === id)?.name ?? `#${id}`;
  const invalidate = () => qc.invalidateQueries({ queryKey: ['users'] });

  const create = useMutation({
    mutationFn: (v: {
      username: string;
      email: string | null;
      setupKey: string;
      isAdmin: boolean;
      roleId: number | null;
    }) => api.userCreate(v),
    onSuccess: () => {
      setCreateOpen(false);
      invalidate();
    },
  });
  const del = useMutation({
    mutationFn: (id: number) => api.userDelete(id),
    onSuccess: invalidate,
  });
  const clearPin = useMutation({
    mutationFn: (id: number) => api.userClearPin(id),
    onSuccess: invalidate,
  });
  const reset = useMutation({
    mutationFn: (v: { id: number; setupKey: string }) => api.userRequirePasswordReset(v.id, v.setupKey),
    onSuccess: () => {
      setResetFor(null);
      invalidate();
    },
  });

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 640 }}>
      <Stack direction="row" alignItems="center" justifyContent="space-between">
        <Typography variant="h6">{t('settings.tabs.users')}</Typography>
        <Button variant="contained" size="small" onClick={() => setCreateOpen(true)}>
          {t('settings.users.addUser')}
        </Button>
      </Stack>
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {t('settings.users.manageDescription')}
      </Typography>

      {del.error instanceof ApiError && (
        <Alert severity="error" sx={{ mt: 1 }}>
          {del.error.message}
        </Alert>
      )}

      {usersQuery.isLoading ? (
        <CircularProgress size={24} sx={{ mt: 1 }} />
      ) : (
        <Table size="small" sx={{ mt: 1 }}>
          <TableHead>
            <TableRow>
              <TableCell>{t('settings.users.colUsername')}</TableCell>
              <TableCell>{t('settings.users.colRole')}</TableCell>
              <TableCell align="right">{t('settings.users.colActions')}</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {usersQuery.data?.map((u) => (
              <TableRow key={u.id}>
                <TableCell>
                  {u.username}
                  {u.isSystem && (
                    <Chip label={t('settings.users.systemChip')} size="small" sx={{ ml: 1 }} variant="outlined" />
                  )}
                  {u.setupPending && (
                    <Tooltip title={t('settings.users.setupPendingTooltip')}>
                      <Chip
                        label={t('settings.users.setupPendingChip')}
                        size="small"
                        color="warning"
                        sx={{ ml: 1 }}
                        variant="outlined"
                      />
                    </Tooltip>
                  )}
                  {u.hasPin && (
                    <Tooltip title={t('settings.users.pinTooltip')}>
                      <Chip label={t('settings.users.pinChip')} size="small" sx={{ ml: 1 }} variant="outlined" />
                    </Tooltip>
                  )}
                  {u.email && (
                    <Typography variant="caption" color="text.secondary" component="div">
                      {u.email}
                    </Typography>
                  )}
                </TableCell>
                <TableCell>
                  {u.isAdmin
                    ? t('settings.users.roleAdmin')
                    : roleName(u.roleId) ?? t('settings.users.noRole')}
                  {!u.isAdmin && ((u.grant?.length ?? 0) > 0 || (u.deny?.length ?? 0) > 0) && (
                    <Chip label={t('settings.users.overridesChip')} size="small" sx={{ ml: 1 }} variant="outlined" />
                  )}
                </TableCell>
                <TableCell align="right">
                  <Tooltip title={t('settings.users.editAccessTooltip')}>
                    <span>
                      <IconButton size="small" onClick={() => setEditFor(u)}>
                        <EditIcon fontSize="small" />
                      </IconButton>
                    </span>
                  </Tooltip>
                  <Tooltip title={t('settings.users.requireResetTooltip')}>
                    <IconButton size="small" onClick={() => setResetFor(u)}>
                      <KeyIcon fontSize="small" />
                    </IconButton>
                  </Tooltip>
                  {u.hasPin && (
                    <Tooltip title={t('settings.users.clearPinTooltip')}>
                      <span>
                        <IconButton
                          size="small"
                          disabled={clearPin.isPending}
                          onClick={() => {
                            if (confirm(t('settings.users.confirmClearPin', { username: u.username }))) clearPin.mutate(u.id);
                          }}
                        >
                          <PinOffIcon fontSize="small" />
                        </IconButton>
                      </span>
                    </Tooltip>
                  )}
                  <Tooltip title={u.isSystem ? t('settings.users.systemDeleteTooltip') : t('settings.users.deleteTooltip')}>
                    <span>
                      <IconButton
                        size="small"
                        color="error"
                        disabled={u.isSystem || del.isPending}
                        onClick={() => {
                          if (confirm(t('settings.users.confirmDelete', { username: u.username }))) del.mutate(u.id);
                        }}
                      >
                        <DeleteIcon fontSize="small" />
                      </IconButton>
                    </span>
                  </Tooltip>
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      )}

      <CreateUserDialog
        open={createOpen}
        roles={rolesQuery.data}
        pending={create.isPending}
        error={create.error instanceof ApiError ? create.error.message : null}
        onClose={() => setCreateOpen(false)}
        onSubmit={(v) => create.mutate(v)}
      />
      {editFor && (
        <UserEditDialog
          user={editFor}
          roles={rolesQuery.data ?? []}
          onClose={() => setEditFor(null)}
          onSaved={() => {
            setEditFor(null);
            invalidate();
          }}
        />
      )}
      <RequireResetDialog
        user={resetFor}
        pending={reset.isPending}
        error={reset.error instanceof ApiError ? reset.error.message : null}
        onClose={() => setResetFor(null)}
        onSubmit={(setupKey) => resetFor && reset.mutate({ id: resetFor.id, setupKey })}
      />
    </Paper>
  );
}

/** Read-only inventory of the software/components OmniCard ships or runs on, with versions + links. */
function ComponentsCard() {
  const { t } = useTranslation();
  const components = useQuery({ queryKey: ['components'], queryFn: api.components });

  // Preserve server order but split into visual groups by category.
  const groups: { category: string; items: ComponentDto[] }[] = [];
  for (const c of components.data ?? []) {
    let g = groups.find((x) => x.category === c.category);
    if (!g) {
      g = { category: c.category, items: [] };
      groups.push(g);
    }
    g.items.push(c);
  }

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 880 }}>
      <Typography variant="h6" gutterBottom>
        {t('settings.components.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {t('settings.components.description')}
      </Typography>

      {components.isLoading ? (
        <CircularProgress size={24} sx={{ mt: 1 }} />
      ) : components.error ? (
        <Alert severity="error" sx={{ mt: 1 }}>
          {(components.error as Error).message}
        </Alert>
      ) : (
        <Stack spacing={2} sx={{ mt: 1 }}>
          {groups.map((g) => (
            <Box key={g.category}>
              <Typography variant="subtitle2" color="text.secondary" sx={{ mb: 0.5 }}>
                {g.category}
              </Typography>
              <Table size="small">
                <TableHead>
                  <TableRow>
                    <TableCell>{t('settings.components.colComponent')}</TableCell>
                    <TableCell>{t('settings.components.colVersion')}</TableCell>
                    <TableCell>{t('settings.components.colLicense')}</TableCell>
                    <TableCell align="right">{t('settings.components.colLinks')}</TableCell>
                  </TableRow>
                </TableHead>
                <TableBody>
                  {g.items.map((c) => (
                    <TableRow key={`${c.category}:${c.name}`}>
                      <TableCell>{c.name}</TableCell>
                      <TableCell>{c.version}</TableCell>
                      <TableCell>{c.license}</TableCell>
                      <TableCell align="right">
                        <Stack direction="row" spacing={1.5} justifyContent="flex-end">
                          {c.homepageUrl && (
                            <Link href={c.homepageUrl} target="_blank" rel="noopener noreferrer">
                              {t('settings.components.website')}
                            </Link>
                          )}
                          {c.licenseUrl && (
                            <Link href={c.licenseUrl} target="_blank" rel="noopener noreferrer">
                              {t('settings.components.license')}
                            </Link>
                          )}
                        </Stack>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </Box>
          ))}
        </Stack>
      )}
    </Paper>
  );
}

/** Admin config for the scan page's value-tier badges: the currency code and the four ascending price
 * ceilings that split cards into five tiers (one to five currency signs). Editing is admin-only. */
function ScanBadgesCard() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const authQuery = useQuery({ queryKey: ['auth-status'], queryFn: api.authStatus });
  const settings = useQuery({ queryKey: ['scan-badge-settings'], queryFn: api.scanBadgeSettings });
  const isAdmin = !!authQuery.data?.isAdmin;

  const [currency, setCurrency] = useState('USD');
  const [thresholds, setThresholds] = useState<string[]>(['1', '5', '20', '50']);

  // Seed the form from the server once it loads (and after a save re-fetches the canonical values).
  useEffect(() => {
    if (settings.data) {
      setCurrency(settings.data.currencyCode);
      setThresholds(settings.data.thresholds.map((t) => String(t)));
    }
  }, [settings.data]);

  const save = useMutation({
    mutationFn: () =>
      api.scanBadgeSettingsUpdate({
        currencyCode: currency.trim().toUpperCase() || 'USD',
        thresholds: thresholds.map((t) => Number(t) || 0),
      }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['scan-badge-settings'] }),
  });

  const nums = thresholds.map((t) => Number(t));
  const validNumbers = nums.every((n) => Number.isFinite(n) && n > 0);
  const ascending = nums.every((n, i) => i === 0 || n > nums[i - 1]);
  const symbol = currencySymbol(currency || 'USD');
  const money = (n: number) => fmt.money(n, currency || 'USD');

  // The five tiers, described for the live preview (tier 5 is open-ended above the last threshold).
  const tierRows = [1, 2, 3, 4, 5].map((tier) => {
    let range: string;
    if (!validNumbers) range = t('settings.scanBadges.rangeUnknown');
    else if (tier === 1) range = t('settings.scanBadges.rangeAtMost', { max: money(nums[0]) });
    else if (tier === 5) range = t('settings.scanBadges.rangeAbove', { min: money(nums[3]) });
    else
      range = t('settings.scanBadges.rangeBetween', {
        min: money(nums[tier - 2]),
        max: money(nums[tier - 1]),
      });
    return { tier, range };
  });

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 640 }}>
      <Typography variant="h6" gutterBottom>
        {t('settings.scanBadges.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {t('settings.scanBadges.descriptionBefore')}
        <StarIcon sx={{ fontSize: 16, color: '#f5b301', verticalAlign: 'text-bottom' }} />
        {t('settings.scanBadges.descriptionAfter')}
      </Typography>

      {settings.isLoading ? (
        <CircularProgress size={24} sx={{ mt: 1 }} />
      ) : (
        <Stack spacing={2} sx={{ mt: 1 }}>
          <TextField
            size="small"
            label={t('settings.scanBadges.currencyCode')}
            value={currency}
            disabled={!isAdmin}
            onChange={(e) => setCurrency(e.target.value.toUpperCase().slice(0, 3))}
            helperText={t('settings.scanBadges.currencyHelper', { symbol })}
            sx={{ maxWidth: 260 }}
          />

          <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap>
            {thresholds.map((threshold, i) => (
              <TextField
                key={i}
                size="small"
                type="number"
                label={t('settings.scanBadges.tierMax', { tier: i + 1, signs: symbol.repeat(i + 1) })}
                value={threshold}
                disabled={!isAdmin}
                onChange={(e) =>
                  setThresholds((prev) => prev.map((v, j) => (j === i ? e.target.value : v)))
                }
                inputProps={{ min: 0, step: '0.01' }}
                sx={{ width: 150 }}
              />
            ))}
          </Stack>

          {!ascending && validNumbers && (
            <Alert severity="warning">{t('settings.scanBadges.ascendingWarning')}</Alert>
          )}

          {/* Live preview of the five tiers. */}
          <Box>
            <Typography variant="subtitle2" gutterBottom>
              {t('settings.scanBadges.preview')}
            </Typography>
            <Stack spacing={0.5}>
              {tierRows.map(({ tier, range }) => (
                <Stack key={tier} direction="row" spacing={1.5} alignItems="center">
                  <Box
                    component="span"
                    sx={{ fontWeight: 700, letterSpacing: '-0.05em', minWidth: 72, color: 'success.main' }}
                  >
                    {symbol.repeat(tier)}
                  </Box>
                  <Typography variant="body2" color="text.secondary">
                    {range}
                  </Typography>
                </Stack>
              ))}
            </Stack>
          </Box>

          {save.error && <Alert severity="error">{(save.error as Error).message}</Alert>}
          {save.isSuccess && <Alert severity="success">{t('settings.scanBadges.saved')}</Alert>}

          {isAdmin ? (
            <Box>
              <Button
                variant="contained"
                disabled={!validNumbers || save.isPending}
                onClick={() => save.mutate()}
              >
                {save.isPending ? t('common.states.saving') : t('common.actions.save')}
              </Button>
            </Box>
          ) : (
            <Alert severity="info">{t('settings.scanBadges.adminOnly')}</Alert>
          )}
        </Stack>
      )}
    </Paper>
  );
}

/** Admin config for printed sales receipts: the store/company identity + logo shown at the top, and the
 * thermal-printer layout (roll width, margins, font size, whether prices show, footer text). The receipt
 * PDF (printed from an order's detail drawer) is generated at exactly the configured width. Editing is
 * admin-only; the width drives a live to-scale preview strip. */
function ReceiptSettingsCard() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const authQuery = useQuery({ queryKey: ['auth-status'], queryFn: api.authStatus });
  const config = useQuery({ queryKey: ['receipt-config'], queryFn: api.receiptConfig });
  const isAdmin = !!authQuery.data?.isAdmin;

  const [company, setCompany] = useState({
    name: '', addressLine1: '', addressLine2: '', city: '', state: '', postalCode: '', country: '',
    email: '', phone: '',
  });
  const [widthMm, setWidthMm] = useState('80');
  const [marginMm, setMarginMm] = useState('4');
  const [fontPointSize, setFontPointSize] = useState('9');
  const [showPrices, setShowPrices] = useState(true);
  const [footerText, setFooterText] = useState('');

  // Seed the form from the server once it loads (and after a save re-fetches the canonical values).
  useEffect(() => {
    if (!config.data) return;
    const c = config.data.company;
    setCompany({
      name: c.name ?? '', addressLine1: c.addressLine1 ?? '', addressLine2: c.addressLine2 ?? '',
      city: c.city ?? '', state: c.state ?? '', postalCode: c.postalCode ?? '', country: c.country ?? '',
      email: c.email ?? '', phone: c.phone ?? '',
    });
    const r = config.data.receipt;
    setWidthMm(String(r.widthMm));
    setMarginMm(String(r.marginMm));
    setFontPointSize(String(r.fontPointSize));
    setShowPrices(r.showPrices);
    setFooterText(r.footerText ?? '');
  }, [config.data]);

  const save = useMutation({
    mutationFn: () =>
      api.receiptConfigUpdate({
        company,
        receipt: {
          widthMm: Number(widthMm) || 80,
          marginMm: Number(marginMm) || 0,
          fontPointSize: Number(fontPointSize) || 9,
          showPrices,
          footerText,
        },
      }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['receipt-config'] }),
  });

  const uploadLogo = useMutation({
    mutationFn: (file: File) => api.receiptLogoUpload(file),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['receipt-config'] }),
  });
  const removeLogo = useMutation({
    mutationFn: () => api.receiptLogoDelete(),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['receipt-config'] }),
  });

  const logoUrl = config.data?.company.logoUrl ?? null;
  const widthNum = Number(widthMm) || 80;
  const field = (label: string, key: keyof typeof company, width = 260) => (
    <TextField
      size="small"
      label={label}
      value={company[key]}
      disabled={!isAdmin}
      onChange={(e) => setCompany((prev) => ({ ...prev, [key]: e.target.value }))}
      sx={{ width }}
    />
  );

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 720 }}>
      <Typography variant="h6" gutterBottom>
        {t('settings.receipt.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {t('settings.receipt.description')}
      </Typography>

      {config.isLoading ? (
        <CircularProgress size={24} sx={{ mt: 1 }} />
      ) : (
        <Stack spacing={3} sx={{ mt: 1 }}>
          {/* Company identity */}
          <Box>
            <Typography variant="subtitle2" gutterBottom>
              {t('settings.receipt.companySection')}
            </Typography>
            <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap>
              {field(t('settings.receipt.companyName'), 'name', 320)}
              {field(t('settings.receipt.email'), 'email')}
              {field(t('settings.receipt.phone'), 'phone', 180)}
              {field(t('settings.receipt.addressLine1'), 'addressLine1', 320)}
              {field(t('settings.receipt.addressLine2'), 'addressLine2', 320)}
              {field(t('settings.receipt.city'), 'city', 200)}
              {field(t('settings.receipt.state'), 'state', 120)}
              {field(t('settings.receipt.postalCode'), 'postalCode', 140)}
              {field(t('settings.receipt.country'), 'country', 160)}
            </Stack>
          </Box>

          {/* Logo */}
          <Box>
            <Typography variant="subtitle2" gutterBottom>
              {t('settings.receipt.logoSection')}
            </Typography>
            <Stack direction="row" spacing={2} alignItems="center" flexWrap="wrap" useFlexGap>
              <Box
                sx={{
                  width: 160, height: 80, border: 1, borderColor: 'divider', borderRadius: 1,
                  display: 'flex', alignItems: 'center', justifyContent: 'center', bgcolor: 'background.default',
                  overflow: 'hidden',
                }}
              >
                {logoUrl ? (
                  <Box component="img" src={logoUrl} alt="" sx={{ maxWidth: '100%', maxHeight: '100%' }} />
                ) : (
                  <Typography variant="caption" color="text.secondary">
                    {t('settings.receipt.noLogo')}
                  </Typography>
                )}
              </Box>
              {isAdmin && (
                <Stack spacing={1}>
                  <Button variant="outlined" component="label" disabled={uploadLogo.isPending}>
                    {uploadLogo.isPending ? t('common.states.saving') : t('settings.receipt.uploadLogo')}
                    <input
                      type="file"
                      hidden
                      accept="image/png,image/jpeg,image/gif,image/webp,image/bmp"
                      onChange={(e) => {
                        const f = e.target.files?.[0];
                        if (f) uploadLogo.mutate(f);
                        e.target.value = '';
                      }}
                    />
                  </Button>
                  {logoUrl && (
                    <Button
                      color="error"
                      size="small"
                      startIcon={<DeleteIcon />}
                      disabled={removeLogo.isPending}
                      onClick={() => removeLogo.mutate()}
                    >
                      {t('settings.receipt.removeLogo')}
                    </Button>
                  )}
                </Stack>
              )}
            </Stack>
            {uploadLogo.error && <Alert severity="error" sx={{ mt: 1 }}>{(uploadLogo.error as Error).message}</Alert>}
          </Box>

          {/* Printer layout */}
          <Box>
            <Typography variant="subtitle2" gutterBottom>
              {t('settings.receipt.layoutSection')}
            </Typography>
            <Stack direction="row" spacing={2} alignItems="flex-start" flexWrap="wrap" useFlexGap>
              <Box>
                <TextField
                  size="small"
                  type="number"
                  label={t('settings.receipt.widthMm')}
                  value={widthMm}
                  disabled={!isAdmin}
                  onChange={(e) => setWidthMm(e.target.value)}
                  inputProps={{ min: 20, max: 210, step: 1 }}
                  sx={{ width: 150 }}
                />
                <Stack direction="row" spacing={1} sx={{ mt: 1 }}>
                  {['58', '80'].map((w) => (
                    <Chip
                      key={w}
                      label={t('settings.receipt.widthPreset', { mm: w })}
                      size="small"
                      variant={widthMm === w ? 'filled' : 'outlined'}
                      color={widthMm === w ? 'primary' : 'default'}
                      onClick={isAdmin ? () => setWidthMm(w) : undefined}
                    />
                  ))}
                </Stack>
              </Box>
              <TextField
                size="small"
                type="number"
                label={t('settings.receipt.marginMm')}
                value={marginMm}
                disabled={!isAdmin}
                onChange={(e) => setMarginMm(e.target.value)}
                inputProps={{ min: 0, max: 25, step: 0.5 }}
                sx={{ width: 130 }}
              />
              <TextField
                size="small"
                type="number"
                label={t('settings.receipt.fontPointSize')}
                value={fontPointSize}
                disabled={!isAdmin}
                onChange={(e) => setFontPointSize(e.target.value)}
                inputProps={{ min: 5, max: 24, step: 0.5 }}
                sx={{ width: 130 }}
              />
              <FormControlLabel
                control={
                  <Switch
                    checked={showPrices}
                    disabled={!isAdmin}
                    onChange={(e) => setShowPrices(e.target.checked)}
                  />
                }
                label={t('settings.receipt.showPrices')}
              />
            </Stack>
            <TextField
              size="small"
              label={t('settings.receipt.footerText')}
              value={footerText}
              disabled={!isAdmin}
              onChange={(e) => setFooterText(e.target.value)}
              fullWidth
              multiline
              minRows={2}
              sx={{ mt: 2, maxWidth: 480 }}
              placeholder={t('settings.receipt.footerPlaceholder')}
            />

            {/* To-scale width preview so the admin can gauge the roll width. */}
            <Box sx={{ mt: 2 }}>
              <Typography variant="caption" color="text.secondary">
                {t('settings.receipt.previewWidth', { mm: widthNum })}
              </Typography>
              <Box
                sx={{
                  mt: 0.5,
                  width: `${widthNum}mm`,
                  maxWidth: '100%',
                  border: '1px dashed',
                  borderColor: 'divider',
                  borderRadius: 1,
                  p: 1,
                  bgcolor: 'background.default',
                }}
              >
                {logoUrl && (
                  <Box component="img" src={logoUrl} alt="" sx={{ display: 'block', mx: 'auto', maxHeight: 48, maxWidth: '80%', mb: 0.5 }} />
                )}
                <Typography variant="caption" sx={{ display: 'block', textAlign: 'center', fontWeight: 600 }}>
                  {company.name || t('settings.receipt.companyNamePlaceholder')}
                </Typography>
                <Typography variant="caption" sx={{ display: 'block', textAlign: 'center', color: 'text.secondary' }}>
                  {t('settings.receipt.previewSampleLine')}
                </Typography>
              </Box>
            </Box>
          </Box>

          {save.error && <Alert severity="error">{(save.error as Error).message}</Alert>}
          {save.isSuccess && <Alert severity="success">{t('settings.receipt.saved')}</Alert>}

          {isAdmin ? (
            <Box>
              <Button variant="contained" disabled={save.isPending} onClick={() => save.mutate()}>
                {save.isPending ? t('common.states.saving') : t('common.actions.save')}
              </Button>
            </Box>
          ) : (
            <Alert severity="info">{t('settings.receipt.adminOnly')}</Alert>
          )}
        </Stack>
      )}
    </Paper>
  );
}

// `show` decides tab visibility from the signed-in user's access. The Administration hub itself is
// always reachable so everyone can read Components; your own email/password live on the Account page.
// OmniCard Personal has one user and one site, and no kiosk or intake: those tabs are Server-only.
type TabGate = { isAdmin: boolean; isPersonal: boolean; can: (perm: string) => boolean };
const TABS: {
  key: string;
  labelKey: string;
  render: () => JSX.Element;
  show: (g: TabGate) => boolean;
}[] = [
  { key: 'sales', labelKey: 'settings.tabs.sales', render: () => <SalesCard />, show: (g) => g.can('settings.view') },
  { key: 'receipt', labelKey: 'settings.tabs.receipt', render: () => <ReceiptSettingsCard />, show: (g) => g.can('settings.view') },
  {
    key: 'scan',
    labelKey: 'settings.tabs.scan',
    render: () => (
      <Stack spacing={2}>
        <ScanBadgesCard />
        <ScannerProfilesCard />
        <ScanFoldersCard />
      </Stack>
    ),
    show: (g) => g.can('settings.view'),
  },
  { key: 'tag-rules', labelKey: 'settings.tabs.tagRules', render: () => <TagRulesCard />, show: (g) => g.isAdmin },
  { key: 'pricing', labelKey: 'settings.tabs.pricing', render: () => (
      <Stack spacing={2}>
        <PricingRulesCard />
        <BulkPricingCard />
      </Stack>
    ), show: (g) => g.can('sales.pricing.manage') },
  {
    key: 'labels',
    labelKey: 'settings.tabs.labels',
    render: () => <LabelTemplatesCard />,
    show: (g) => g.can('labels.edit') || g.can('labels.print'),
  },
  { key: 'departments', labelKey: 'settings.tabs.departments', render: () => <DepartmentsCard />, show: (g) => g.isAdmin },
  { key: 'deck-types', labelKey: 'settings.tabs.deckTypes', render: () => <DeckTypesCard />, show: (g) => g.can('decktypes.view') },
  { key: 'appearance', labelKey: 'settings.tabs.appearance', render: () => <AppearanceCard />, show: () => true },
  {
    key: 'catalog',
    labelKey: 'settings.tabs.catalog',
    render: () => (
      <Stack spacing={2}>
        <CatalogCard />
        <CatalogScheduleCard />
        <SetCodesCard />
      </Stack>
    ),
    show: (g) => g.can('catalog.view'),
  },
  {
    key: 'ebay',
    labelKey: 'settings.tabs.ebay',
    render: () => (
      <Stack spacing={2}>
        <EbayCard />
        <EbaySellingCard />
      </Stack>
    ),
    show: (g) => g.can('ebay.view'),
  },
  { key: 'roles', labelKey: 'settings.tabs.roles', render: () => <RolesCard />, show: (g) => g.isAdmin && !g.isPersonal },
  { key: 'sites', labelKey: 'settings.tabs.sites', render: () => <SitesCard />, show: (g) => g.isAdmin && !g.isPersonal },
  { key: 'kiosk', labelKey: 'settings.tabs.kiosk', render: () => <KioskSettingsCard />, show: (g) => g.isAdmin && !g.isPersonal },
  { key: 'intake', labelKey: 'settings.tabs.intake', render: () => <IntakeSettingsCard />, show: (g) => g.isAdmin && !g.isPersonal },
  { key: 'counter', labelKey: 'settings.tabs.counter', render: () => <CounterSettingsCard />, show: (g) => g.isAdmin && !g.isPersonal },
  { key: 'users', labelKey: 'settings.tabs.users', render: () => <ManageUsersCard />, show: (g) => g.isAdmin && !g.isPersonal },
  { key: 'audit', labelKey: 'settings.tabs.audit', render: () => <AuditLogCard />, show: (g) => g.can('audit.read') && !g.isPersonal },
  { key: 'backup', labelKey: 'settings.tabs.backup', render: () => <BackupCard />, show: (g) => g.isPersonal },
  { key: 'transfer', labelKey: 'settings.tabs.moveToServer', render: () => <TransferCard />, show: (g) => g.isPersonal },
  {
    key: 'import-personal',
    labelKey: 'settings.tabs.importPersonal',
    render: () => <TransferCard />,
    show: (g) => g.isAdmin && !g.isPersonal,
  },
  { key: 'reset', labelKey: 'settings.tabs.reset', render: () => <ResetCollectionCard />, show: (g) => g.isAdmin },
  { key: 'components', labelKey: 'settings.tabs.components', render: () => <ComponentsCard />, show: () => true },
];

export function SettingsPage() {
  const { t } = useTranslation();
  const { isAdmin, can } = usePermissions();
  const { isPersonal } = useEdition();
  const [params, setParams] = useSearchParams();
  const requested = params.get('tab');
  const tabs = TABS.filter((tab) => tab.show({ isAdmin, isPersonal, can }));
  const active = Math.max(
    0,
    tabs.findIndex((tab) => tab.key === requested),
  );
  const isPhone = useIsPhone();
  const select = (index: number) => {
    const nextParams = new URLSearchParams(params);
    nextParams.set('tab', tabs[index].key);
    setParams(nextParams, { replace: true });
  };

  return (
    <Stack spacing={{ xs: 2, sm: 3 }}>
      <Typography variant="h4">{t('settings.title')}</Typography>
      {/* A dozen tabs don't fit a phone: pick the section from a list there instead. */}
      {isPhone ? (
        <SelectField fullWidth label={t('settings.section')} value={active} onChange={(e) => select(Number(e.target.value))}>
          {tabs.map((tab, i) => (
            <MenuItem key={tab.key} value={i}>
              {t(tab.labelKey)}
            </MenuItem>
          ))}
        </SelectField>
      ) : (
        <Box sx={{ borderBottom: 1, borderColor: 'divider' }}>
          <Tabs value={active} onChange={(_, v) => select(v)} variant="scrollable" scrollButtons="auto">
            {tabs.map((tab) => (
              <Tab key={tab.key} label={t(tab.labelKey)} />
            ))}
          </Tabs>
        </Box>
      )}
      <Box>{tabs[active]?.render()}</Box>
    </Stack>
  );
}
