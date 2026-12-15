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
import type { CustomerDto, WriteOffDto, WriteOffReason } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { usePermissions } from '../../context/usePermissions';
import { SelectField } from '../SelectField';

export const WRITE_OFF_REASONS: WriteOffReason[] = [
  'Gift',
  'Giveaway',
  'Damaged',
  'Lost',
  'PersonalUse',
  'OpenedNotKept',
  'Other',
];

/** The walk-in recipient's name, as stored (the server keeps names as typed). */
const WALK_IN = 'Walk-in';

/**
 * Remove from inventory: copies of one lot leave without a sale — a gift (to a customer or a walk-in, and why), a
 * giveaway or prize, damage, a loss, personal use, a pack opened and not kept. What they cost is kept for the
 * Write-offs & gifts report. Only free copies can go (not on an order or hold, not listed).
 */
export function WriteOffDialog({
  lotId,
  onClose,
  onDone,
  defaultReason = 'Gift',
}: {
  lotId: number | null;
  onClose: () => void;
  onDone?: (result: WriteOffDto) => void;
  defaultReason?: WriteOffReason;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { canAny } = usePermissions();
  const open = lotId != null;
  const target = useQuery({
    queryKey: ['write-off-target', lotId],
    queryFn: () => api.writeOffTarget(lotId!),
    enabled: open,
  });
  const canPickCustomer = canAny('sales.customers.view');
  const customers = useQuery({
    queryKey: ['customers'],
    queryFn: api.customers,
    enabled: open && canPickCustomer,
  });

  const [quantity, setQuantity] = useState(1);
  const [reason, setReason] = useState<WriteOffReason>(defaultReason);
  const [recipient, setRecipient] = useState<CustomerDto | string | null>(null);
  const [recipientText, setRecipientText] = useState('');
  const [note, setNote] = useState('');

  // Start fresh each time the dialog opens.
  const [wasOpen, setWasOpen] = useState(false);
  if (open !== wasOpen) setWasOpen(open);
  if (open && !wasOpen) {
    setQuantity(1);
    setReason(defaultReason);
    setRecipient(null);
    setRecipientText('');
    setNote('');
  }

  const save = useMutation({
    mutationFn: () => {
      const customer = typeof recipient === 'object' && recipient ? recipient : null;
      const name = customer ? null : (typeof recipient === 'string' ? recipient : recipientText).trim() || null;
      return api.writeOff({
        lotId: lotId!,
        quantity,
        reason,
        customerId: customer?.id ?? null,
        recipientName: name,
        note: note.trim() || null,
      });
    },
    onSuccess: (result) => {
      onDone?.(result);
      onClose();
    },
  });

  const data = target.data;
  const free = data?.free ?? 0;
  const hasRecipient =
    (typeof recipient === 'object' && recipient != null) ||
    (typeof recipient === 'string' ? recipient : recipientText).trim() !== '';
  const needsRecipient = reason === 'Gift';
  const needsNote = reason === 'Gift' || reason === 'Other';
  const showRecipient = reason === 'Gift' || reason === 'Giveaway';
  const valid =
    quantity >= 1 && quantity <= free && (!needsRecipient || hasRecipient) && (!needsNote || note.trim() !== '');

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t('inventory.writeOff.title')}</DialogTitle>
      <DialogContent>
        {target.isLoading || !data ? (
          target.error ? (
            <Alert severity="error">{(target.error as Error).message}</Alert>
          ) : (
            <CircularProgress />
          )
        ) : (
          <Stack spacing={2} sx={{ mt: 1 }}>
            <Box>
              <Typography variant="subtitle1">{data.name}</Typography>
              <Typography variant="body2" color="text.secondary">
                {[data.setCode?.toUpperCase(), data.locationName].filter(Boolean).join(' · ')}
              </Typography>
              <Typography variant="body2" color="text.secondary">
                {t('inventory.writeOff.freeOf', { free: data.free, count: data.quantity })}
              </Typography>
            </Box>
            {free === 0 && <Alert severity="warning">{t('inventory.writeOff.noneFree')}</Alert>}
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
              <TextField
                label={t('common.labels.quantity')}
                type="number"
                value={quantity}
                onChange={(e) => setQuantity(Math.max(1, Math.min(free || 1, Math.floor(Number(e.target.value) || 1))))}
                slotProps={{ htmlInput: { min: 1, max: free } }}
                sx={{ width: { sm: 120 } }}
                disabled={free === 0}
              />
              <SelectField
                label={t('inventory.writeOff.reason')}
                value={reason}
                onChange={(e) => setReason(e.target.value as WriteOffReason)}
                sx={{ flexGrow: 1 }}
              >
                {WRITE_OFF_REASONS.map((r) => (
                  <MenuItem key={r} value={r}>
                    {t(`inventory.writeOff.reasons.${r}`)}
                  </MenuItem>
                ))}
              </SelectField>
            </Stack>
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
              required={needsNote}
              multiline
              minRows={2}
              value={note}
              onChange={(e) => setNote(e.target.value)}
              slotProps={{ htmlInput: { maxLength: 500 } }}
            />
            <Alert severity="info" icon={false}>
              {data.unitCost != null
                ? t('inventory.writeOff.costLine', {
                    cost: fmt.money(data.unitCost * quantity),
                    each: fmt.money(data.unitCost),
                  })
                : t('inventory.writeOff.noCost')}
              {data.unitMarket != null && (
                <Typography variant="body2" color="text.secondary">
                  {t('inventory.writeOff.marketLine', { market: fmt.money(data.unitMarket * quantity) })}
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
          disabled={!valid || save.isPending || !data}
          onClick={() => save.mutate()}
        >
          {save.isPending ? t('common.states.saving') : t('inventory.writeOff.confirm', { count: quantity })}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
