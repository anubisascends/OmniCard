import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Autocomplete,
  Button,
  IconButton,
  InputAdornment,
  MenuItem,
  Paper,
  Stack,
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
import DeleteIcon from '@mui/icons-material/DeleteOutline';
import { api } from '../../api/client';
import type { BulkFinish, BulkPricingRuleDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { BULK_PRICING_QUERY_KEY } from '../../lib/bulkPricing';

const FINISHES: BulkFinish[] = ['NonFoil', 'Foil', 'FoilType'];
const ALL_GAMES = '';

const newRule = (): BulkPricingRuleDto => ({
  game: null,
  finish: 'NonFoil',
  foilType: null,
  threshold: 0.25,
  price: 5,
  perCards: 1000,
});

/** The foil types offered for a foil-type rule (free text, so any finish can be typed). */
function FoilTypeBox({ game, value, onChange }: { game: string | null; value: string; onChange: (v: string) => void }) {
  const { t } = useTranslation();
  const types = useQuery({
    queryKey: ['scan-foil-types', game],
    queryFn: () => api.scanFoilTypes(game!),
    enabled: !!game,
    retry: false,
  });
  return (
    <Autocomplete
      freeSolo
      size="small"
      options={types.data ?? []}
      inputValue={value}
      onInputChange={(_, v) => onChange(v)}
      renderInput={(params) => <TextField {...params} label={t('sales.pricing.bulk.foilType')} />}
      sx={{ minWidth: 170 }}
    />
  );
}

/**
 * Settings ▸ Pricing ▸ Bulk pricing: per game and finish, cards priced under a threshold (or unpriced) count as
 * bulk, worth `price` per `perCards` cards in every value total. Edited as a table, saved together.
 */
export function BulkPricingCard() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const games = useQuery({ queryKey: ['games'], queryFn: api.games });
  const saved = useQuery({ queryKey: BULK_PRICING_QUERY_KEY, queryFn: api.bulkPricing });
  const [draft, setDraft] = useState<BulkPricingRuleDto[] | null>(null);
  const rules = draft ?? saved.data?.rules ?? [];

  const save = useMutation({
    mutationFn: () => api.bulkPricingSave({ rules }),
    onSuccess: (data) => {
      qc.setQueryData(BULK_PRICING_QUERY_KEY, data);
      setDraft(null);
      // Every value total changes with the rules.
      qc.invalidateQueries();
    },
  });

  const update = (index: number, patch: Partial<BulkPricingRuleDto>) =>
    setDraft(rules.map((r, i) => (i === index ? { ...r, ...patch } : r)));
  const remove = (index: number) => setDraft(rules.filter((_, i) => i !== index));
  const add = () => setDraft([...rules, newRule()]);

  const keyOf = (r: BulkPricingRuleDto) =>
    `${r.game ?? ''}|${r.finish}|${r.finish === 'FoilType' ? (r.foilType ?? '').trim().toLowerCase() : ''}`;
  const keys = rules.map(keyOf);
  const duplicate = keys.some((k, i) => keys.indexOf(k) !== i);
  const missingFoilType = rules.some((r) => r.finish === 'FoilType' && !(r.foilType ?? '').trim());
  const invalid = rules.some((r) => !(r.perCards >= 1) || r.threshold < 0 || r.price < 0);
  const canSave = draft !== null && !duplicate && !missingFoilType && !invalid;

  const money = (value: number, onChange: (v: number) => void, label: string, width = 110) => (
    <TextField
      size="small"
      type="number"
      label={label}
      value={Number.isFinite(value) ? value : ''}
      onChange={(e) => onChange(e.target.value === '' ? 0 : Number(e.target.value))}
      slotProps={{
        input: { startAdornment: <InputAdornment position="start">$</InputAdornment> },
        htmlInput: { min: 0, step: 0.01 },
      }}
      sx={{ width }}
    />
  );

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 1100 }}>
      <Typography variant="h6" gutterBottom>
        {t('sales.pricing.bulk.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {t('sales.pricing.bulk.description')}
      </Typography>

      {saved.error && <Alert severity="error">{(saved.error as Error).message}</Alert>}
      {save.error && <Alert severity="error">{(save.error as Error).message}</Alert>}
      {duplicate && <Alert severity="warning">{t('sales.pricing.bulk.duplicate')}</Alert>}

      {rules.length === 0 ? (
        <Typography variant="body2" color="text.secondary" sx={{ my: 2 }}>
          {t('sales.pricing.bulk.none')}
        </Typography>
      ) : (
        <Table size="small" sx={{ mt: 1 }}>
          <TableHead>
            <TableRow>
              <TableCell>{t('common.labels.game')}</TableCell>
              <TableCell>{t('sales.pricing.bulk.finish')}</TableCell>
              <TableCell>{t('sales.pricing.bulk.under')}</TableCell>
              <TableCell>{t('sales.pricing.bulk.worth')}</TableCell>
              <TableCell align="right">{t('sales.pricing.bulk.each')}</TableCell>
              <TableCell />
            </TableRow>
          </TableHead>
          <TableBody>
            {rules.map((r, i) => (
              <TableRow key={i}>
                <TableCell>
                  <SelectField
                    size="small"
                    label={t('common.labels.game')}
                    value={r.game ?? ALL_GAMES}
                    onChange={(e) => update(i, { game: e.target.value === ALL_GAMES ? null : String(e.target.value) })}
                    sx={{ minWidth: 180 }}
                  >
                    <MenuItem value={ALL_GAMES}>{t('sales.pricing.bulk.allGames')}</MenuItem>
                    {games.data?.map((g) => (
                      <MenuItem key={g.id} value={g.id}>
                        {g.displayName}
                      </MenuItem>
                    ))}
                  </SelectField>
                </TableCell>
                <TableCell>
                  <Stack direction="row" spacing={1}>
                    <SelectField
                      size="small"
                      label={t('sales.pricing.bulk.finish')}
                      value={r.finish}
                      onChange={(e) => update(i, { finish: e.target.value as BulkFinish })}
                      sx={{ minWidth: 140 }}
                    >
                      {FINISHES.map((f) => (
                        <MenuItem key={f} value={f}>
                          {t(`sales.pricing.bulk.finishes.${f}`)}
                        </MenuItem>
                      ))}
                    </SelectField>
                    {r.finish === 'FoilType' && (
                      <FoilTypeBox game={r.game} value={r.foilType ?? ''} onChange={(v) => update(i, { foilType: v })} />
                    )}
                  </Stack>
                </TableCell>
                <TableCell>{money(r.threshold, (v) => update(i, { threshold: v }), t('sales.pricing.bulk.threshold'))}</TableCell>
                <TableCell>
                  <Stack direction="row" spacing={1} alignItems="center">
                    {money(r.price, (v) => update(i, { price: v }), t('sales.pricing.bulk.price'))}
                    <Typography variant="body2">{t('sales.pricing.bulk.per')}</Typography>
                    <TextField
                      size="small"
                      type="number"
                      label={t('sales.pricing.bulk.perCards')}
                      value={Number.isFinite(r.perCards) ? r.perCards : ''}
                      onChange={(e) => update(i, { perCards: e.target.value === '' ? 0 : Math.round(Number(e.target.value)) })}
                      slotProps={{ htmlInput: { min: 1, step: 1 } }}
                      sx={{ width: 110 }}
                    />
                  </Stack>
                </TableCell>
                <TableCell align="right">
                  {r.perCards >= 1 ? fmt.rate(r.price / r.perCards) : '—'}
                </TableCell>
                <TableCell padding="checkbox">
                  <Tooltip title={t('common.actions.delete')}>
                    <IconButton size="small" onClick={() => remove(i)} aria-label={t('common.actions.delete')}>
                      <DeleteIcon fontSize="small" />
                    </IconButton>
                  </Tooltip>
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      )}

      <Stack direction="row" spacing={1} sx={{ mt: 1.5 }}>
        <Button variant="outlined" startIcon={<AddIcon />} onClick={add}>
          {t('sales.pricing.bulk.add')}
        </Button>
        <Button variant="contained" disabled={!canSave || save.isPending} onClick={() => save.mutate()}>
          {t('common.actions.save')}
        </Button>
        {draft !== null && (
          <Button onClick={() => setDraft(null)} disabled={save.isPending}>
            {t('common.actions.cancel')}
          </Button>
        )}
      </Stack>
      <Typography variant="caption" color="text.secondary" display="block" sx={{ mt: 1.5 }}>
        {t('sales.pricing.bulk.help')}
      </Typography>
    </Paper>
  );
}
