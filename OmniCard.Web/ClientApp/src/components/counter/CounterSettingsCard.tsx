import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Checkbox,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  MenuItem,
  InputAdornment,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Typography,
} from '@mui/material';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { CounterSettingsDto, CounterSiteTaxDto, RegisterDeviceDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { useSites } from '../../context/useSites';
import { SelectField } from '../SelectField';

const CONDITIONS = ['NM', 'LP', 'MP', 'HP', 'DMG'];

/** Administration ▸ Counter (admin only): each site's sales tax and the shelf price of unlisted singles by condition. */
export function CounterSettingsCard() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const settings = useQuery({ queryKey: ['counter-settings'], queryFn: api.counterSettings });
  const [draft, setDraft] = useState<CounterSettingsDto | null>(null);
  useEffect(() => {
    if (settings.data) setDraft(settings.data);
  }, [settings.data]);

  const save = useMutation({
    mutationFn: (body: CounterSettingsDto) => api.counterSettingsUpdate(body),
    onSuccess: (saved) => {
      qc.setQueryData(['counter-settings'], saved);
      setDraft(saved);
      void qc.invalidateQueries({ queryKey: ['counter-cart'] });
    },
  });

  if (settings.isError) return <Alert severity="error">{(settings.error as Error).message}</Alert>;
  if (!draft) return <CircularProgress />;

  const dirty = JSON.stringify(draft) !== JSON.stringify(settings.data);
  const setSite = (siteId: number, patch: Partial<CounterSiteTaxDto>) => {
    save.reset();
    setDraft({ ...draft, sites: draft.sites.map((s) => (s.siteId === siteId ? { ...s, ...patch } : s)) });
  };
  const num = (value: string) => (value.trim() === '' ? 0 : Number(value) || 0);
  const percent = { input: { endAdornment: <InputAdornment position="end">%</InputAdornment> } };

  return (
    <Stack spacing={2} sx={{ maxWidth: 900 }}>
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Typography variant="h6" gutterBottom>
          {t('counter.settings.taxTitle')}
        </Typography>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
          {t('counter.settings.taxIntro')}
        </Typography>
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell>{t('counter.settings.site')}</TableCell>
              <TableCell>{t('counter.settings.rate')}</TableCell>
              <TableCell>{t('counter.settings.label')}</TableCell>
              <TableCell align="center">{t('counter.settings.included')}</TableCell>
              <TableCell align="center">{t('counter.settings.taxSingles')}</TableCell>
              <TableCell align="center">{t('counter.settings.taxSealed')}</TableCell>
              <TableCell align="center">{t('counter.settings.requireShift')}</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {draft.sites.map((s) => (
              <TableRow key={s.siteId}>
                <TableCell>{s.siteName}</TableCell>
                <TableCell>
                  <TextField
                    size="small"
                    type="number"
                    value={s.ratePercent}
                    onChange={(e) => setSite(s.siteId, { ratePercent: num(e.target.value) })}
                    slotProps={{ ...percent, htmlInput: { min: 0, max: 50, step: 0.001 } }}
                    sx={{ width: 120 }}
                  />
                </TableCell>
                <TableCell>
                  <TextField
                    size="small"
                    value={s.label}
                    onChange={(e) => setSite(s.siteId, { label: e.target.value })}
                    slotProps={{ htmlInput: { maxLength: 40 } }}
                    sx={{ width: 150 }}
                  />
                </TableCell>
                <TableCell align="center">
                  <Checkbox checked={s.pricesIncludeTax} onChange={(e) => setSite(s.siteId, { pricesIncludeTax: e.target.checked })} />
                </TableCell>
                <TableCell align="center">
                  <Checkbox checked={s.taxSingles} onChange={(e) => setSite(s.siteId, { taxSingles: e.target.checked })} />
                </TableCell>
                <TableCell align="center">
                  <Checkbox checked={s.taxSealed} onChange={(e) => setSite(s.siteId, { taxSealed: e.target.checked })} />
                </TableCell>
                <TableCell align="center">
                  <Checkbox checked={s.requireShift} onChange={(e) => setSite(s.siteId, { requireShift: e.target.checked })} />
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
        <Typography variant="caption" color="text.secondary" component="div" sx={{ mt: 1 }}>
          {t('counter.settings.includedHint')}
        </Typography>
        <Typography variant="caption" color="text.secondary" component="div">
          {t('counter.settings.requireShiftHint')}
        </Typography>
      </Paper>

      <Paper variant="outlined" sx={{ p: 2 }}>
        <Typography variant="h6" gutterBottom>
          {t('counter.settings.conditionTitle')}
        </Typography>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
          {t('counter.settings.conditionIntro')}
        </Typography>
        <Stack direction="row" spacing={1.5} flexWrap="wrap" useFlexGap>
          {CONDITIONS.map((c) => (
            <TextField
              key={c}
              size="small"
              type="number"
              label={c}
              value={draft.conditionPricePercents[c] ?? 100}
              onChange={(e) => {
                save.reset();
                setDraft({ ...draft, conditionPricePercents: { ...draft.conditionPricePercents, [c]: num(e.target.value) } });
              }}
              slotProps={{ ...percent, htmlInput: { min: 0, max: 200, step: 1 } }}
              sx={{ width: 110 }}
            />
          ))}
        </Stack>
      </Paper>

      <Paper variant="outlined" sx={{ p: 2 }}>
        <Typography variant="h6" gutterBottom>
          {t('counter.settings.staffTitle')}
        </Typography>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
          {t('counter.settings.staffIntro')}
        </Typography>
        <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap>
          <TextField
            size="small"
            type="number"
            label={t('counter.settings.idleLock')}
            helperText={t('counter.settings.idleLockHint')}
            value={draft.idleLockMinutes}
            onChange={(e) => {
              save.reset();
              setDraft({ ...draft, idleLockMinutes: Math.max(0, Math.round(num(e.target.value))) });
            }}
            slotProps={{
              input: { endAdornment: <InputAdornment position="end">{t('counter.settings.minutes')}</InputAdornment> },
              htmlInput: { min: 0, max: 240, step: 1 },
            }}
            sx={{ width: 260 }}
          />
          <TextField
            size="small"
            type="number"
            label={t('counter.settings.discountLimit')}
            helperText={t('counter.settings.discountLimitHint')}
            value={draft.discountLimitPercent ?? ''}
            onChange={(e) => {
              save.reset();
              setDraft({ ...draft, discountLimitPercent: e.target.value.trim() === '' ? null : num(e.target.value) });
            }}
            slotProps={{ ...percent, htmlInput: { min: 0, max: 100, step: 1 } }}
            sx={{ width: 260 }}
          />
        </Stack>
      </Paper>

      <RegistersSection />

      <Stack direction="row" spacing={1} alignItems="center">
        <Button variant="contained" disabled={!dirty || save.isPending} onClick={() => save.mutate(draft)}>
          {save.isPending ? t('common.states.saving') : t('common.actions.save')}
        </Button>
        {dirty && (
          <Button disabled={save.isPending} onClick={() => setDraft(settings.data ?? null)}>
            {t('common.actions.cancel')}
          </Button>
        )}
        {save.isSuccess && !dirty && <Typography color="success.main">{t('counter.settings.saved')}</Typography>}
      </Stack>
      {save.isError && <Alert severity="error">{(save.error as Error).message}</Alert>}
    </Stack>
  );
}

/**
 * The browsers set up as registers (Counter ▸ Set up as register). A register shows the PIN lock screen; renaming or
 * moving it to another site takes effect at its next request, and removing it signs out whoever is using it.
 */
function RegistersSection() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { sites } = useSites();
  const registers = useQuery({ queryKey: ['registers'], queryFn: api.registers });
  const [names, setNames] = useState<Record<number, string>>({});
  const [revoke, setRevoke] = useState<RegisterDeviceDto | null>(null);
  const refresh = () => void qc.invalidateQueries({ queryKey: ['registers'] });
  const update = useMutation({
    mutationFn: ({ id, ...body }: { id: number; name?: string; siteId?: number }) => api.registerUpdate(id, body),
    onSuccess: refresh,
  });
  const remove = useMutation({
    mutationFn: (id: number) => api.registerRevoke(id),
    onSuccess: () => {
      setRevoke(null);
      refresh();
    },
  });

  const rows = registers.data ?? [];
  return (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Typography variant="h6" gutterBottom>
        {t('counter.settings.registersTitle')}
      </Typography>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
        {t('counter.settings.registersIntro')}
      </Typography>
      {registers.isError && <Alert severity="error">{(registers.error as Error).message}</Alert>}
      {(update.error || remove.error) && <Alert severity="error">{((update.error ?? remove.error) as Error).message}</Alert>}
      {rows.length === 0 ? (
        <Typography color="text.secondary">{t('counter.settings.noRegisters')}</Typography>
      ) : (
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell>{t('counter.settings.registerName')}</TableCell>
              <TableCell>{t('counter.settings.site')}</TableCell>
              <TableCell>{t('counter.settings.registerAdded')}</TableCell>
              <TableCell>{t('counter.settings.registerLastSeen')}</TableCell>
              <TableCell />
            </TableRow>
          </TableHead>
          <TableBody>
            {rows.map((r) => {
              const revoked = !!r.revokedAt;
              const name = names[r.id] ?? r.name;
              return (
                <TableRow key={r.id} sx={revoked ? { opacity: 0.6 } : undefined}>
                  <TableCell>
                    {revoked ? (
                      r.name
                    ) : (
                      <TextField
                        size="small"
                        value={name}
                        onChange={(e) => setNames({ ...names, [r.id]: e.target.value })}
                        onBlur={() => {
                          const next = name.trim();
                          if (next && next !== r.name) update.mutate({ id: r.id, name: next });
                          else setNames(({ [r.id]: _, ...rest }) => rest);
                        }}
                        slotProps={{ htmlInput: { maxLength: 60 } }}
                        sx={{ width: 180 }}
                      />
                    )}
                    {r.thisBrowser && <Chip size="small" sx={{ ml: 1 }} label={t('counter.settings.thisBrowser')} />}
                  </TableCell>
                  <TableCell>
                    {revoked ? (
                      r.siteName
                    ) : (
                      <SelectField
                        size="small"
                        value={r.siteId}
                        onChange={(e) => update.mutate({ id: r.id, siteId: Number(e.target.value) })}
                        sx={{ minWidth: 160 }}
                      >
                        {sites.map((s) => (
                          <MenuItem key={s.id} value={s.id}>
                            {s.name}
                          </MenuItem>
                        ))}
                      </SelectField>
                    )}
                  </TableCell>
                  <TableCell>
                    {fmt.date(r.createdAt)}
                    {r.createdBy && (
                      <Typography variant="caption" color="text.secondary" component="div">
                        {r.createdBy}
                      </Typography>
                    )}
                  </TableCell>
                  <TableCell>
                    {revoked
                      ? t('counter.settings.registerRemoved', { date: fmt.date(r.revokedAt!) })
                      : r.lastSeenAt
                        ? fmt.dateTime(r.lastSeenAt)
                        : '—'}
                  </TableCell>
                  <TableCell align="right">
                    {!revoked && (
                      <Button size="small" color="error" onClick={() => setRevoke(r)}>
                        {t('common.actions.remove')}
                      </Button>
                    )}
                  </TableCell>
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      )}
      <Dialog open={!!revoke} onClose={() => setRevoke(null)}>
        <DialogTitle>{t('counter.settings.removeRegisterTitle', { name: revoke?.name ?? '' })}</DialogTitle>
        <DialogContent>
          <DialogContentText>{t('counter.settings.removeRegisterHint')}</DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setRevoke(null)}>{t('common.actions.cancel')}</Button>
          <Button color="error" disabled={remove.isPending} onClick={() => revoke && remove.mutate(revoke.id)}>
            {t('common.actions.remove')}
          </Button>
        </DialogActions>
      </Dialog>
    </Paper>
  );
}
