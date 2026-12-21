import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery } from '@tanstack/react-query';
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  MenuItem,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import { api } from '../../api/client';
import type { CustomerDto, ShrinkageReason, WriteOffDto, WriteOffReason, WriteOffTargetDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { usePermissions } from '../../context/usePermissions';
import { SelectField } from '../SelectField';

export const WRITE_OFF_REASONS: WriteOffReason[] = [
  'Gift',
  'Giveaway',
  'Stolen',
  'Lost',
  'Damaged',
  'PersonalUse',
  'OpenedNotKept',
  'Other',
];

/** Theft, loss and damage: what Reports ▸ Shrinkage and the P&L's Shrinkage line count. */
export const SHRINKAGE_REASONS: ShrinkageReason[] = ['Stolen', 'Lost', 'Damaged'];

export const isShrinkageReason = (r: string): r is ShrinkageReason => (SHRINKAGE_REASONS as string[]).includes(r);

/** The walk-in recipient's name, as stored (the server keeps names as typed). */
const WALK_IN = 'Walk-in';

/** A `datetime-local` value for a moment, in the browser's time zone. */
function localInputValue(d: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

/**
 * Remove from inventory: copies of one or more lots leave without a sale — a gift (to a customer or a walk-in, and
 * why), a giveaway or prize, theft, a loss, damage, personal use, a pack opened and not kept. What they cost is kept
 * for the reports; theft, loss and damage are shrinkage and come off the realized P&L in the period they happened.
 * Only free copies can go (not on an order or hold, not listed). In `shrinkage` mode only Stolen / Lost / Damaged are
 * offered (Record shrinkage).
 */
export function WriteOffDialog({
  lotId,
  lotIds,
  onClose,
  onDone,
  defaultReason,
  mode = 'all',
}: {
  lotId?: number | null;
  /** Several lots at once (one reason for all of them). */
  lotIds?: number[] | null;
  onClose: () => void;
  onDone?: (result: WriteOffDto[]) => void;
  defaultReason?: WriteOffReason;
  mode?: 'all' | 'shrinkage';
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { canAny } = usePermissions();
  const ids = lotIds && lotIds.length > 0 ? lotIds : lotId != null ? [lotId] : null;
  const open = ids != null;
  const multi = (ids?.length ?? 0) > 1;
  const reasons: WriteOffReason[] = mode === 'shrinkage' ? SHRINKAGE_REASONS : WRITE_OFF_REASONS;
  const firstReason: WriteOffReason = defaultReason ?? (mode === 'shrinkage' ? 'Stolen' : 'Gift');

  const target = useQuery({
    queryKey: ['write-off-targets', ids],
    queryFn: async (): Promise<WriteOffTargetDto[]> =>
      ids!.length === 1 ? [await api.writeOffTarget(ids![0])] : api.writeOffTargets(ids!),
    enabled: open,
  });
  const canPickCustomer = canAny('sales.customers.view');
  const customers = useQuery({
    queryKey: ['customers'],
    queryFn: api.customers,
    enabled: open && canPickCustomer && mode === 'all',
  });

  const [quantities, setQuantities] = useState<Record<number, number>>({});
  const [reason, setReason] = useState<WriteOffReason>(firstReason);
  const [recipient, setRecipient] = useState<CustomerDto | string | null>(null);
  const [recipientText, setRecipientText] = useState('');
  const [note, setNote] = useState('');
  const [occurred, setOccurred] = useState(() => localInputValue(new Date()));

  // Start fresh each time the dialog opens.
  const [wasOpen, setWasOpen] = useState(false);
  if (open !== wasOpen) setWasOpen(open);
  if (open && !wasOpen) {
    setQuantities({});
    setReason(firstReason);
    setRecipient(null);
    setRecipientText('');
    setNote('');
    setOccurred(localInputValue(new Date()));
  }

  const targets = target.data ?? [];
  /** One copy per lot to begin with (one lot's dialog), every free copy of a selection; never more than are free. */
  const qty = (x: WriteOffTargetDto) => Math.min(x.free, quantities[x.lotId] ?? (multi ? x.free : 1));
  const lines = targets.map((x) => ({ target: x, quantity: qty(x) })).filter((l) => l.quantity > 0);
  const copies = lines.reduce((n, l) => n + l.quantity, 0);
  const cost = lines.reduce((n, l) => n + (l.target.unitCost ?? 0) * l.quantity, 0);
  const market = lines.reduce((n, l) => n + (l.target.unitMarket ?? 0) * l.quantity, 0);
  const anyMissingCost = lines.some((l) => !l.target.unitCost);
  const anyMarket = lines.some((l) => l.target.unitMarket != null);

  const occurredDate = occurred ? new Date(occurred) : null;
  const occurredValid = !!occurredDate && !Number.isNaN(occurredDate.getTime()) && occurredDate.getTime() <= Date.now() + 10 * 60_000;

  const save = useMutation({
    mutationFn: async (): Promise<WriteOffDto[]> => {
      const customer = typeof recipient === 'object' && recipient ? recipient : null;
      const name = customer ? null : (typeof recipient === 'string' ? recipient : recipientText).trim() || null;
      const common = {
        reason,
        customerId: customer?.id ?? null,
        recipientName: name,
        note: note.trim() || null,
        occurredAt: occurredDate ? occurredDate.toISOString() : null,
      };
      if (lines.length === 1) return [await api.writeOff({ lotId: lines[0].target.lotId, quantity: lines[0].quantity, ...common })];
      return api.writeOffBatch({ lines: lines.map((l) => ({ lotId: l.target.lotId, quantity: l.quantity })), ...common });
    },
    onSuccess: (result) => {
      onDone?.(result);
      onClose();
    },
  });

  const hasRecipient =
    (typeof recipient === 'object' && recipient != null) ||
    (typeof recipient === 'string' ? recipient : recipientText).trim() !== '';
  const needsRecipient = reason === 'Gift';
  const needsNote = reason === 'Gift' || reason === 'Other';
  const showRecipient = reason === 'Gift' || reason === 'Giveaway';
  const valid =
    copies > 0 && occurredValid && (!needsRecipient || hasRecipient) && (!needsNote || note.trim() !== '');
  const setQty = (x: WriteOffTargetDto, v: string) =>
    setQuantities((q) => ({ ...q, [x.lotId]: Math.max(0, Math.min(x.free, Math.floor(Number(v) || 0))) }));
  const where = (x: WriteOffTargetDto) => [x.setCode?.toUpperCase(), x.locationName].filter(Boolean).join(' · ');

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t(mode === 'shrinkage' ? 'inventory.writeOff.shrinkageTitle' : 'inventory.writeOff.title')}</DialogTitle>
      <DialogContent>
        {target.isLoading || !target.data ? (
          target.error ? (
            <Alert severity="error">{(target.error as Error).message}</Alert>
          ) : (
            <CircularProgress />
          )
        ) : targets.length === 0 ? (
          <Alert severity="warning">{t('inventory.writeOff.nothing')}</Alert>
        ) : (
          <Stack spacing={2} sx={{ mt: 1 }}>
            {multi ? (
              <Stack spacing={1}>
                <Typography variant="body2" color="text.secondary">
                  {t('inventory.writeOff.selection', { count: targets.length })}
                </Typography>
                <Box sx={{ maxHeight: 260, overflowY: 'auto', pr: 1 }}>
                  {targets.map((x) => (
                    <Stack key={x.lotId} direction="row" spacing={1} alignItems="center" sx={{ py: 0.5 }}>
                      <Box sx={{ flex: 1, minWidth: 0 }}>
                        <Typography variant="body2" noWrap title={x.name}>
                          {x.name}
                        </Typography>
                        <Typography variant="caption" color="text.secondary" noWrap component="div">
                          {[where(x), t('inventory.writeOff.freeOf', { free: x.free, count: x.quantity })]
                            .filter(Boolean)
                            .join(' · ')}
                        </Typography>
                      </Box>
                      <TextField
                        size="small"
                        type="number"
                        label={t('common.labels.quantity')}
                        value={qty(x)}
                        onChange={(e) => setQty(x, e.target.value)}
                        disabled={x.free === 0}
                        slotProps={{ htmlInput: { min: 0, max: x.free } }}
                        sx={{ width: 96, flexShrink: 0 }}
                      />
                    </Stack>
                  ))}
                </Box>
                {targets.some((x) => x.free === 0) && (
                  <Alert severity="warning">{t('inventory.writeOff.someNotFree')}</Alert>
                )}
              </Stack>
            ) : (
              <Box>
                <Typography variant="subtitle1">{targets[0].name}</Typography>
                <Typography variant="body2" color="text.secondary">
                  {where(targets[0])}
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  {t('inventory.writeOff.freeOf', { free: targets[0].free, count: targets[0].quantity })}
                </Typography>
              </Box>
            )}
            {!multi && targets[0].free === 0 && <Alert severity="warning">{t('inventory.writeOff.noneFree')}</Alert>}
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
              {!multi && (
                <TextField
                  label={t('common.labels.quantity')}
                  type="number"
                  value={qty(targets[0])}
                  onChange={(e) => setQty(targets[0], e.target.value)}
                  slotProps={{ htmlInput: { min: 1, max: targets[0].free } }}
                  sx={{ width: { sm: 120 } }}
                  disabled={targets[0].free === 0}
                />
              )}
              <SelectField
                label={t('inventory.writeOff.reason')}
                value={reason}
                onChange={(e) => setReason(e.target.value as WriteOffReason)}
                sx={{ flexGrow: 1 }}
              >
                {reasons.map((r) => (
                  <MenuItem key={r} value={r}>
                    {t(`inventory.writeOff.reasons.${r}`)}
                  </MenuItem>
                ))}
              </SelectField>
            </Stack>
            <TextField
              type="datetime-local"
              label={t('inventory.writeOff.occurredAt')}
              value={occurred}
              onChange={(e) => setOccurred(e.target.value)}
              error={!occurredValid}
              helperText={occurredValid ? t('inventory.writeOff.occurredHint') : t('inventory.writeOff.occurredInvalid')}
              slotProps={{ inputLabel: { shrink: true }, htmlInput: { max: localInputValue(new Date()) } }}
            />
            {showRecipient && (
              <Stack direction="row" spacing={1} alignItems="flex-start">
                <Autocomplete<CustomerDto | string, false, false, true>
                  sx={{ flexGrow: 1 }}
                  freeSolo
                  options={customers.data ?? []}
                  loading={customers.isLoading}
                  value={recipient}
                  inputValue={recipientText}
                  onInputChange={(_, v) => setRecipientText(v)}
                  onChange={(_, v) => setRecipient(v)}
                  getOptionLabel={(c) => (typeof c === 'string' ? c : c.name)}
                  isOptionEqualToValue={(a, b) =>
                    typeof a === 'string' || typeof b === 'string' ? a === b : a.id === b.id
                  }
                  filterOptions={(opts, state) => {
                    const q = state.inputValue.trim().toLowerCase();
                    if (!q) return opts;
                    return opts.filter(
                      (c) =>
                        typeof c !== 'string' && [c.name, c.email, c.phone].some((v) => v?.toLowerCase().includes(q)),
                    );
                  }}
                  renderInput={(params) => (
                    <TextField
                      {...params}
                      required={needsRecipient}
                      label={t('inventory.writeOff.recipient')}
                      helperText={
                        canPickCustomer ? t('inventory.writeOff.recipientHint') : t('inventory.writeOff.recipientNameHint')
                      }
                    />
                  )}
                />
                <Button
                  sx={{ mt: 1, flexShrink: 0 }}
                  onClick={() => {
                    setRecipient(WALK_IN);
                    setRecipientText(WALK_IN);
                  }}
                >
                  {t('inventory.writeOff.walkIn')}
                </Button>
              </Stack>
            )}
            <TextField
              label={needsNote ? t('inventory.writeOff.why') : t('inventory.writeOff.noteOptional')}
              placeholder={isShrinkageReason(reason) ? t('inventory.writeOff.shrinkageNoteHint') : undefined}
              required={needsNote}
              multiline
              minRows={2}
              value={note}
              onChange={(e) => setNote(e.target.value)}
              slotProps={{ htmlInput: { maxLength: 500 } }}
            />
            <Alert severity="info" icon={false}>
              {copies === 0
                ? t('inventory.writeOff.pickCopies')
                : anyMissingCost && cost === 0
                  ? t('inventory.writeOff.noCost')
                  : t('inventory.writeOff.costTotal', { cost: fmt.money(cost), count: copies })}
              {copies > 0 && anyMissingCost && cost > 0 && (
                <Typography variant="body2" color="text.secondary">
                  {t('inventory.writeOff.someNoCost')}
                </Typography>
              )}
              {copies > 0 && anyMarket && (
                <Typography variant="body2" color="text.secondary">
                  {t('inventory.writeOff.marketLine', { market: fmt.money(market) })}
                </Typography>
              )}
              {isShrinkageReason(reason) && copies > 0 && (
                <Typography variant="body2" color="text.secondary">
                  {t('inventory.writeOff.shrinkageLine')}
                </Typography>
              )}
            </Alert>
            {save.error && <Alert severity="error">{(save.error as Error).message}</Alert>}
          </Stack>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          variant="contained"
          color="warning"
          disabled={!valid || save.isPending || !target.data}
          onClick={() => save.mutate()}
        >
          {save.isPending ? t('common.states.saving') : t('inventory.writeOff.confirm', { count: copies })}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
