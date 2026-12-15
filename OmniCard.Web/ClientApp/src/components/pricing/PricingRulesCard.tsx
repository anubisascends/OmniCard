import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  FormControlLabel,
  FormGroup,
  IconButton,
  InputAdornment,
  List,
  ListItem,
  ListItemText,
  MenuItem,
  Paper,
  Stack,
  Switch,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import ArrowDownwardIcon from '@mui/icons-material/ArrowDownward';
import ArrowUpwardIcon from '@mui/icons-material/ArrowUpward';
import DeleteIcon from '@mui/icons-material/DeleteOutline';
import EditIcon from '@mui/icons-material/Edit';
import { api } from '../../api/client';
import type {
  PriceBase,
  PriceRounding,
  PricingRuleDto,
  PricingRuleInput,
  PricingSettingsDto,
  PricingTarget,
  RepriceRunDto,
} from '../../api/types';
import { useEdition } from '../../context/useEdition';
import { useSites } from '../../context/useSites';
import { useFormatters } from '../../i18n/format';
import { SearchBox } from '../SearchBox';
import { SelectField } from '../SelectField';
import { RepriceRunLines } from './RepriceRunLines';

const BASES: PriceBase[] = ['Market', 'Low', 'HigherOfMarketAndLow', 'LowerOfMarketAndLow'];
const ROUNDINGS: PriceRounding[] = ['None', 'Cents99', 'Cents49And99', 'Quarter', 'WholeDollar'];
const TARGETS: PricingTarget[] = ['Singles', 'Sealed'];
const CONDITIONS = ['NM', 'LP', 'MP', 'HP', 'DMG'];
/** The counter's table as shipped (OmniCard Personal has no counter settings to read). */
const DEFAULT_CONDITION_PERCENTS: Record<string, number> = { NM: 100, LP: 90, MP: 75, HP: 60, DMG: 40 };

const emptyRule = (game: string): PricingRuleInput => ({
  game,
  siteId: null,
  name: '',
  query: '',
  applies: 'Singles',
  base: 'Market',
  percent: 100,
  floor: null,
  ceiling: null,
  rounding: 'None',
  conditionPercents: null,
  foilPercent: null,
  enabled: true,
});

const toInput = (r: PricingRuleDto): PricingRuleInput => ({
  game: r.game,
  siteId: r.siteId ?? null,
  name: r.name,
  query: r.query,
  applies: r.applies,
  base: r.base,
  percent: r.percent,
  floor: r.floor ?? null,
  ceiling: r.ceiling ?? null,
  rounding: r.rounding,
  conditionPercents: r.conditionPercents ?? null,
  foilPercent: r.foilPercent ?? null,
  enabled: r.enabled,
});

/** `value`, settled for `delay` ms — keeps the live preview from querying on every keystroke. */
function useSettled<T>(value: T, delay = 400): T {
  const [settled, setSettled] = useState(value);
  useEffect(() => {
    const id = setTimeout(() => setSettled(value), delay);
    return () => clearTimeout(id);
  }, [value, delay]);
  return settled;
}

/** An optional money/percent number box: empty = null. */
function NumberBox({
  label,
  value,
  onChange,
  adornment,
  helperText,
}: {
  label: string;
  value: number | null | undefined;
  onChange: (v: number | null) => void;
  adornment: 'money' | 'percent';
  helperText?: string;
}) {
  return (
    <TextField
      size="small"
      type="number"
      label={label}
      value={value ?? ''}
      helperText={helperText}
      onChange={(e) => onChange(e.target.value === '' ? null : Number(e.target.value))}
      slotProps={{
        input:
          adornment === 'money'
            ? { startAdornment: <InputAdornment position="start">$</InputAdornment> }
            : { endAdornment: <InputAdornment position="end">%</InputAdornment> },
        htmlInput: { min: 0, step: adornment === 'money' ? 0.01 : 1 },
      }}
    />
  );
}

/** One line in plain words: "Market × 90 % · rounded up to .99 · at least $0.25". */
function useRuleSummary() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  return (r: PricingRuleInput) =>
    [
      t('sales.pricing.summary.base', { base: t(`sales.pricing.bases.${r.base}`), percent: fmt.percent(r.percent / 100, 2) }),
      r.foilPercent != null && r.applies === 'Singles' ? t('sales.pricing.summary.foil', { percent: fmt.percent(r.foilPercent / 100, 2) }) : null,
      r.conditionPercents ? t('sales.pricing.summary.ownConditions') : null,
      r.rounding !== 'None' ? t(`sales.pricing.roundings.${r.rounding}`) : null,
      r.floor != null ? t('sales.pricing.summary.floor', { price: fmt.money(r.floor) }) : null,
      r.ceiling != null ? t('sales.pricing.summary.ceiling', { price: fmt.money(r.ceiling) }) : null,
    ]
      .filter(Boolean)
      .join(' · ');
}

/** Add/edit a rule, with a live preview of what it would price. */
function PricingRuleDialog({
  open,
  game,
  existing,
  onClose,
  onSaved,
}: {
  open: boolean;
  game: string;
  existing: PricingRuleDto | null;
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { sites, multiSite } = useSites();
  const { isPersonal } = useEdition();
  const counter = useQuery({
    queryKey: ['counter-settings'],
    queryFn: api.counterSettings,
    enabled: open && !isPersonal,
    retry: false,
  });
  const [form, setForm] = useState<PricingRuleInput>(emptyRule(game));

  const [seededFor, setSeededFor] = useState<number | 'new' | null>(null);
  const key = existing?.id ?? 'new';
  if (open && seededFor !== key) {
    setSeededFor(key);
    setForm(existing ? toInput(existing) : emptyRule(game));
  }
  if (!open && seededFor !== null) setSeededFor(null);

  const settled = useSettled(form);
  const preview = useQuery({
    queryKey: ['pricing-rule-preview', settled],
    queryFn: () => api.pricingRulePreview({ ...settled, name: settled.name || '-' }),
    enabled: open,
  });
  const errors = preview.data?.errors ?? [];

  const save = useMutation({
    mutationFn: async () => {
      if (existing) await api.pricingRuleUpdate(existing.id, form);
      else await api.pricingRuleCreate(form);
    },
    onSuccess: () => {
      onSaved();
      onClose();
    },
  });

  const set = (patch: Partial<PricingRuleInput>) => setForm((f) => ({ ...f, ...patch }));
  const singles = form.applies === 'Singles';
  const ownConditions = form.conditionPercents != null;
  const counterTable = counter.data?.conditionPricePercents ?? DEFAULT_CONDITION_PERCENTS;
  const canSave = form.name.trim().length > 0 && form.percent > 0 && errors.length === 0;

  return (
    <Dialog open={open} onClose={onClose} maxWidth="md" fullWidth>
      <DialogTitle>{existing ? t('sales.pricing.rules.editTitle') : t('sales.pricing.rules.newTitle')}</DialogTitle>
      <DialogContent>
        <Stack spacing={1.5} sx={{ mt: 1 }}>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
            <TextField
              label={t('common.labels.name')}
              size="small"
              value={form.name}
              onChange={(e) => set({ name: e.target.value })}
              autoFocus
              sx={{ flex: 1 }}
            />
            <SelectField
              size="small"
              label={t('sales.pricing.rules.applies')}
              value={form.applies}
              onChange={(e) => set({ applies: e.target.value as PricingTarget })}
              sx={{ minWidth: 160 }}
            >
              {TARGETS.map((x) => (
                <MenuItem key={x} value={x}>
                  {t(`sales.pricing.targets.${x}`)}
                </MenuItem>
              ))}
            </SelectField>
            {multiSite && (
              <SelectField
                size="small"
                label={t('sales.pricing.rules.site')}
                value={form.siteId ?? ''}
                onChange={(e) => set({ siteId: e.target.value === '' ? null : Number(e.target.value) })}
                sx={{ minWidth: 180 }}
              >
                <MenuItem value="">{t('sales.pricing.rules.everySite')}</MenuItem>
                {sites.map((s) => (
                  <MenuItem key={s.id} value={s.id}>
                    {s.name}
                  </MenuItem>
                ))}
              </SelectField>
            )}
          </Stack>
          <Box>
            <Typography variant="caption" color="text.secondary">
              {t('sales.pricing.rules.queryLabel')}
            </Typography>
            <SearchBox value={form.query} onChange={(v) => set({ query: v })} game={form.game} context="pricingRule" />
            <Typography variant="caption" color="text.secondary" display="block" sx={{ mt: 0.5 }}>
              {t('sales.pricing.rules.queryHelp')}
            </Typography>
          </Box>
          {errors.map((e) => (
            <Alert key={e} severity="error" sx={{ py: 0 }}>
              {e}
            </Alert>
          ))}
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
            <SelectField
              size="small"
              label={t('sales.pricing.rules.base')}
              value={form.base}
              onChange={(e) => set({ base: e.target.value as PriceBase })}
              sx={{ minWidth: 220 }}
            >
              {BASES.map((b) => (
                <MenuItem key={b} value={b}>
                  {t(`sales.pricing.bases.${b}`)}
                </MenuItem>
              ))}
            </SelectField>
            <NumberBox
              label={t('sales.pricing.rules.percent')}
              value={form.percent}
              onChange={(v) => set({ percent: v ?? 0 })}
              adornment="percent"
            />
            <SelectField
              size="small"
              label={t('sales.pricing.rules.rounding')}
              value={form.rounding}
              onChange={(e) => set({ rounding: e.target.value as PriceRounding })}
              sx={{ minWidth: 200 }}
            >
              {ROUNDINGS.map((r) => (
                <MenuItem key={r} value={r}>
                  {t(`sales.pricing.roundings.${r}`)}
                </MenuItem>
              ))}
            </SelectField>
          </Stack>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
            <NumberBox label={t('sales.pricing.rules.floor')} value={form.floor} onChange={(v) => set({ floor: v })} adornment="money" />
            <NumberBox label={t('sales.pricing.rules.ceiling')} value={form.ceiling} onChange={(v) => set({ ceiling: v })} adornment="money" />
            {singles && (
              <NumberBox
                label={t('sales.pricing.rules.foilPercent')}
                value={form.foilPercent}
                onChange={(v) => set({ foilPercent: v })}
                adornment="percent"
                helperText={t('sales.pricing.rules.foilHelp')}
              />
            )}
          </Stack>
          {singles && (
            <Box>
              <FormControlLabel
                control={
                  <Switch
                    checked={ownConditions}
                    onChange={(e) =>
                      set({
                        conditionPercents: e.target.checked
                          ? Object.fromEntries(CONDITIONS.map((c) => [c, counterTable[c] ?? 100]))
                          : null,
                      })
                    }
                  />
                }
                label={t('sales.pricing.rules.ownConditions')}
              />
              {ownConditions ? (
                <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
                  {CONDITIONS.map((c) => (
                    <Box key={c} sx={{ width: 110 }}>
                      <NumberBox
                        label={c}
                        value={form.conditionPercents?.[c] ?? null}
                        onChange={(v) => set({ conditionPercents: { ...(form.conditionPercents ?? {}), [c]: v ?? 100 } })}
                        adornment="percent"
                      />
                    </Box>
                  ))}
                </Stack>
              ) : (
                <Typography variant="caption" color="text.secondary" display="block">
                  {t('sales.pricing.rules.counterConditions', {
                    table: CONDITIONS.map((c) => `${c} ${fmt.percent((counterTable[c] ?? 100) / 100, 2)}`).join(' · '),
                  })}
                </Typography>
              )}
            </Box>
          )}
          <FormControlLabel
            control={<Switch checked={form.enabled} onChange={(e) => set({ enabled: e.target.checked })} />}
            label={t('sales.pricing.rules.enabled')}
          />
          <Paper variant="outlined" sx={{ p: 1.5 }}>
            <Typography variant="subtitle2" gutterBottom>
              {t('sales.pricing.rules.previewTitle')}
            </Typography>
            {preview.isFetching && !preview.data ? (
              <CircularProgress size={20} />
            ) : preview.data && errors.length === 0 ? (
              <>
                <Typography variant="body2">
                  {t(singles ? 'sales.pricing.rules.previewCopies' : 'sales.pricing.rules.previewProducts', {
                    count: preview.data.matchCount,
                    formatted: fmt.number(preview.data.matchCount),
                  })}
                </Typography>
                <List dense disablePadding sx={{ maxHeight: 220, overflow: 'auto' }}>
                  {preview.data.sample.map((s, i) => (
                    <ListItem key={i} disableGutters>
                      <ListItemText
                        primary={`${s.name}${s.setCode ? ` · ${s.setCode.toUpperCase()}` : ''}${s.number ? ` #${s.number}` : ''}${
                          s.condition ? ` · ${s.condition}` : ''
                        }${s.foil ? ` · ${t('common.labels.foil')}` : ''}`}
                        secondary={t(s.low != null ? 'sales.pricing.rules.sampleLine' : 'sales.pricing.rules.sampleLineNoLow', {
                          market: s.market != null ? fmt.money(s.market) : '—',
                          low: s.low != null ? fmt.money(s.low) : '—',
                          price: s.price != null ? fmt.money(s.price) : t('sales.pricing.rules.noPrice'),
                        })}
                      />
                    </ListItem>
                  ))}
                </List>
              </>
            ) : null}
          </Paper>
          {save.isError && (
            <Typography variant="caption" color="error">
              {(save.error as Error).message}
            </Typography>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={!canSave || save.isPending} onClick={() => save.mutate()}>
          {t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** The automatic reprice after each scheduled price update: which sites, sealed shelf prices, largest change. */
function AutoRepriceSettings() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const { sites, multiSite, defaultSite } = useSites();
  const stored = useQuery({ queryKey: ['pricing-settings'], queryFn: api.pricingSettings });
  const [form, setForm] = useState<PricingSettingsDto | null>(null);
  if (stored.data && form === null) setForm(stored.data);
  const save = useMutation({
    mutationFn: (body: PricingSettingsDto) => api.pricingSettingsSave(body),
    onSuccess: (saved) => {
      setForm(saved);
      qc.setQueryData(['pricing-settings'], saved);
    },
  });
  if (!form) return stored.isLoading ? <CircularProgress size={20} /> : null;

  const toggleSite = (id: number, on: boolean) =>
    setForm({
      ...form,
      autoRepriceSiteIds: on ? [...form.autoRepriceSiteIds, id] : form.autoRepriceSiteIds.filter((x) => x !== id),
    });
  const dirty = JSON.stringify(form) !== JSON.stringify(stored.data);

  return (
    <Stack spacing={1}>
      <Typography variant="subtitle1">{t('sales.pricing.auto.title')}</Typography>
      <Typography variant="body2" color="text.secondary">
        {t('sales.pricing.auto.description')}
      </Typography>
      <FormGroup row>
        {multiSite ? (
          sites.map((s) => (
            <FormControlLabel
              key={s.id}
              control={
                <Checkbox checked={form.autoRepriceSiteIds.includes(s.id)} onChange={(e) => toggleSite(s.id, e.target.checked)} />
              }
              label={t('sales.pricing.auto.siteListings', { site: s.name })}
            />
          ))
        ) : (
          <FormControlLabel
            control={
              <Checkbox
                checked={defaultSite != null && form.autoRepriceSiteIds.includes(defaultSite.id)}
                onChange={(e) => defaultSite && toggleSite(defaultSite.id, e.target.checked)}
              />
            }
            label={t('sales.pricing.auto.listings')}
          />
        )}
        <FormControlLabel
          control={
            <Checkbox checked={form.autoRepriceSealed} onChange={(e) => setForm({ ...form, autoRepriceSealed: e.target.checked })} />
          }
          label={t('sales.pricing.auto.sealed')}
        />
      </FormGroup>
      <Stack direction="row" spacing={1} alignItems="center">
        <Box sx={{ width: 200 }}>
          <NumberBox
            label={t('sales.pricing.auto.maxChange')}
            value={form.maxChangePercent}
            onChange={(v) => setForm({ ...form, maxChangePercent: v ?? 0 })}
            adornment="percent"
          />
        </Box>
        <Button
          variant="contained"
          disabled={!dirty || save.isPending || form.maxChangePercent <= 0 || form.maxChangePercent > 100}
          onClick={() => save.mutate(form)}
        >
          {t('common.actions.save')}
        </Button>
      </Stack>
      <Typography variant="caption" color="text.secondary">
        {t('sales.pricing.auto.hint')}
      </Typography>
      {save.isError && <Alert severity="error">{(save.error as Error).message}</Alert>}
    </Stack>
  );
}

/** The last applied reprices; one opens to its lines. */
function RecentRuns() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const runs = useQuery({ queryKey: ['reprice-runs'], queryFn: api.repriceRuns });
  const [openId, setOpenId] = useState<number | null>(null);
  const run = useQuery({
    queryKey: ['reprice-run', openId],
    queryFn: () => api.repriceRun(openId!),
    enabled: openId !== null,
  });
  const rows: RepriceRunDto[] = runs.data ?? [];

  return (
    <Stack spacing={1}>
      <Typography variant="subtitle1">{t('sales.pricing.runs.title')}</Typography>
      {rows.length === 0 ? (
        <Typography variant="body2" color="text.secondary">
          {t('sales.pricing.runs.empty')}
        </Typography>
      ) : (
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell>{t('sales.pricing.runs.when')}</TableCell>
              <TableCell>{t('sales.pricing.runs.by')}</TableCell>
              <TableCell align="right">{t('sales.pricing.runs.changed')}</TableCell>
              <TableCell align="right">{t('sales.pricing.runs.byHand')}</TableCell>
              <TableCell align="right">{t('sales.pricing.runs.failed')}</TableCell>
              <TableCell />
            </TableRow>
          </TableHead>
          <TableBody>
            {rows.map((r) => (
              <TableRow key={r.id}>
                <TableCell>{fmt.dateTime(r.at)}</TableCell>
                <TableCell>{r.automatic ? t('sales.pricing.runs.automatic') : r.userName ?? '—'}</TableCell>
                <TableCell align="right">{fmt.number(r.changed)}</TableCell>
                <TableCell align="right">{fmt.number(r.manualUpdates)}</TableCell>
                <TableCell align="right">{fmt.number(r.failed)}</TableCell>
                <TableCell align="right">
                  <Button size="small" onClick={() => setOpenId(r.id)}>
                    {t('sales.pricing.runs.open')}
                  </Button>
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      )}
      <Dialog open={openId !== null} onClose={() => setOpenId(null)} maxWidth="md" fullWidth>
        <DialogTitle>{run.data ? t('sales.pricing.runs.runTitle', { when: fmt.dateTime(run.data.at) }) : t('sales.pricing.runs.title')}</DialogTitle>
        <DialogContent>{run.isLoading ? <CircularProgress size={24} /> : run.data ? <RepriceRunLines lines={run.data.lines} /> : null}</DialogContent>
        <DialogActions>
          <Button onClick={() => setOpenId(null)}>{t('common.actions.close')}</Button>
        </DialogActions>
      </Dialog>
    </Stack>
  );
}

/** Settings tab (sales.pricing.manage): per-game pricing rules tried in order, the automatic reprice, and the log
 * of applied reprices. */
export function PricingRulesCard() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const games = useQuery({ queryKey: ['games'], queryFn: api.games });
  const { multiSite } = useSites();
  const summary = useRuleSummary();
  const [game, setGame] = useState('Mtg');
  const [dialog, setDialog] = useState<{ open: boolean; existing: PricingRuleDto | null }>({ open: false, existing: null });

  const rules = useQuery({ queryKey: ['pricing-rules', game], queryFn: () => api.pricingRules(game) });
  const refresh = () => qc.invalidateQueries({ queryKey: ['pricing-rules'] });
  const remove = useMutation({ mutationFn: (id: number) => api.pricingRuleDelete(id), onSuccess: refresh });
  const toggle = useMutation({
    mutationFn: (r: PricingRuleDto) => api.pricingRuleUpdate(r.id, { ...toInput(r), enabled: !r.enabled }),
    onSuccess: refresh,
  });
  const reorder = useMutation({ mutationFn: (ids: number[]) => api.pricingRuleOrder(game, ids), onSuccess: refresh });

  const rows = rules.data ?? [];
  const move = (index: number, by: number) => {
    const ids = rows.map((r) => r.id);
    const [id] = ids.splice(index, 1);
    ids.splice(index + by, 0, id);
    reorder.mutate(ids);
  };
  const error = toggle.error ?? remove.error ?? reorder.error;

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 1100 }}>
      <Typography variant="h6" gutterBottom>
        {t('sales.pricing.rules.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {t('sales.pricing.rules.description')}
      </Typography>

      <Stack direction="row" spacing={1} alignItems="center" sx={{ mt: 1, mb: 1 }}>
        <SelectField size="small" label={t('common.labels.game')} value={game} onChange={(e) => setGame(e.target.value)} sx={{ minWidth: 200 }}>
          {games.data?.map((g) => (
            <MenuItem key={g.id} value={g.id}>
              {g.displayName}
            </MenuItem>
          ))}
        </SelectField>
        <Button variant="outlined" startIcon={<AddIcon />} onClick={() => setDialog({ open: true, existing: null })}>
          {t('sales.pricing.rules.add')}
        </Button>
      </Stack>

      {error && (
        <Alert severity="error" sx={{ mb: 1 }}>
          {(error as Error).message}
        </Alert>
      )}

      <Table size="small">
        <TableHead>
          <TableRow>
            <TableCell>{t('sales.pricing.rules.colOrder')}</TableCell>
            <TableCell>{t('common.labels.name')}</TableCell>
            <TableCell>{t('sales.pricing.rules.applies')}</TableCell>
            <TableCell>{t('sales.pricing.rules.colQuery')}</TableCell>
            <TableCell>{t('sales.pricing.rules.colPrice')}</TableCell>
            {multiSite && <TableCell>{t('sales.pricing.rules.site')}</TableCell>}
            <TableCell>{t('sales.pricing.rules.enabled')}</TableCell>
            <TableCell align="right" />
          </TableRow>
        </TableHead>
        <TableBody>
          {rows.map((r, i) => (
            <TableRow key={r.id}>
              <TableCell sx={{ whiteSpace: 'nowrap' }}>
                <IconButton size="small" disabled={i === 0 || reorder.isPending} onClick={() => move(i, -1)} aria-label={t('sales.pricing.rules.moveUp')}>
                  <ArrowUpwardIcon fontSize="small" />
                </IconButton>
                <IconButton
                  size="small"
                  disabled={i === rows.length - 1 || reorder.isPending}
                  onClick={() => move(i, 1)}
                  aria-label={t('sales.pricing.rules.moveDown')}
                >
                  <ArrowDownwardIcon fontSize="small" />
                </IconButton>
              </TableCell>
              <TableCell>{r.name}</TableCell>
              <TableCell>{t(`sales.pricing.targets.${r.applies}`)}</TableCell>
              <TableCell sx={{ fontFamily: r.query ? 'monospace' : undefined, wordBreak: 'break-word' }}>
                {r.query || t(r.applies === 'Sealed' ? 'sales.pricing.rules.everythingSealed' : 'sales.pricing.rules.everything')}
              </TableCell>
              <TableCell>{summary(toInput(r))}</TableCell>
              {multiSite && <TableCell>{r.siteName ?? t('sales.pricing.rules.everySite')}</TableCell>}
              <TableCell>
                <Switch
                  size="small"
                  checked={r.enabled}
                  disabled={toggle.isPending}
                  onChange={() => toggle.mutate(r)}
                  inputProps={{ 'aria-label': t('sales.pricing.rules.enabled') }}
                />
              </TableCell>
              <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>
                <Tooltip title={t('common.actions.edit')}>
                  <IconButton size="small" onClick={() => setDialog({ open: true, existing: r })} aria-label={t('common.actions.edit')}>
                    <EditIcon fontSize="small" />
                  </IconButton>
                </Tooltip>
                <Tooltip title={t('common.actions.delete')}>
                  <IconButton
                    size="small"
                    aria-label={t('common.actions.delete')}
                    onClick={() => {
                      if (confirm(t('sales.pricing.rules.confirmDelete', { name: r.name }))) remove.mutate(r.id);
                    }}
                  >
                    <DeleteIcon fontSize="small" />
                  </IconButton>
                </Tooltip>
              </TableCell>
            </TableRow>
          ))}
          {rows.length === 0 && !rules.isLoading && (
            <TableRow>
              <TableCell colSpan={8}>
                <Typography variant="body2" color="text.secondary">
                  {t('sales.pricing.rules.empty')}
                </Typography>
              </TableCell>
            </TableRow>
          )}
        </TableBody>
      </Table>
      <Typography variant="caption" color="text.secondary" display="block" sx={{ mt: 1 }}>
        {t('sales.pricing.rules.orderHint')}
      </Typography>

      <Divider sx={{ my: 2 }} />
      <AutoRepriceSettings />
      <Divider sx={{ my: 2 }} />
      <RecentRuns />

      <PricingRuleDialog
        open={dialog.open}
        game={game}
        existing={dialog.existing}
        onClose={() => setDialog({ open: false, existing: null })}
        onSaved={refresh}
      />
    </Paper>
  );
}
