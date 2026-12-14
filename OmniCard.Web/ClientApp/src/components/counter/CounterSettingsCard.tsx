import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Checkbox,
  CircularProgress,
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
import type { CounterSettingsDto, CounterSiteTaxDto } from '../../api/types';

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
