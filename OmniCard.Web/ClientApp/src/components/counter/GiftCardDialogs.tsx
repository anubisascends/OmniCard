import { useEffect, useState } from 'react';
import { useMutation } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  InputAdornment,
  Radio,
  RadioGroup,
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
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { GiftCardDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { usePermissions } from '../../context/usePermissions';

/** Sell (load) a gift card: a new number, or the number printed on a card from the counter's stack. */
export function SellGiftCardDialog({
  open,
  onClose,
  onSell,
}: {
  open: boolean;
  onClose: () => void;
  onSell: (code: string | null, amount: number) => Promise<void>;
}) {
  const { t } = useTranslation();
  const [mode, setMode] = useState<'new' | 'card'>('card');
  const [code, setCode] = useState('');
  const [amount, setAmount] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (open) {
      setCode('');
      setAmount('');
      setError(null);
    }
  }, [open]);

  const value = Number(amount);
  const valid = Number.isFinite(value) && value > 0 && (mode === 'new' || code.trim().length >= 6);

  const submit = async () => {
    if (!valid) return;
    setBusy(true);
    setError(null);
    try {
      await onSell(mode === 'new' ? null : code.trim(), Math.round(value * 100) / 100);
      onClose();
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{t('counter.giftCards.sellTitle')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <RadioGroup value={mode} onChange={(e) => setMode(e.target.value as 'new' | 'card')}>
            <FormControlLabel value="card" control={<Radio />} label={t('counter.giftCards.printedCard')} />
            <FormControlLabel value="new" control={<Radio />} label={t('counter.giftCards.newNumber')} />
          </RadioGroup>
          {mode === 'card' && (
            <TextField
              autoFocus
              label={t('counter.giftCards.number')}
              helperText={t('counter.giftCards.numberHint')}
              value={code}
              onChange={(e) => setCode(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter') {
                  e.preventDefault();
                  void submit();
                }
              }}
            />
          )}
          <TextField
            autoFocus={mode === 'new'}
            type="number"
            label={t('counter.giftCards.amount')}
            value={amount}
            onChange={(e) => setAmount(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Enter') {
                e.preventDefault();
                void submit();
              }
            }}
            slotProps={{
              htmlInput: { min: 0, step: 0.01 },
              input: { startAdornment: <InputAdornment position="start">$</InputAdornment> },
            }}
          />
          <Typography variant="caption" color="text.secondary">
            {t('counter.giftCards.sellHint')}
          </Typography>
          {error && <Alert severity="error">{error}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={!valid || busy} onClick={() => void submit()}>
          {t('counter.giftCards.addToSale')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** Look up a gift card's balance and history; admins can also correct the balance or turn a card off. */
export function GiftCardLookupDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { isAdmin } = usePermissions();
  const [code, setCode] = useState('');
  const [card, setCard] = useState<GiftCardDto | null>(null);
  const [adjustAmount, setAdjustAmount] = useState('');
  const [adjustReason, setAdjustReason] = useState('');

  useEffect(() => {
    if (open) {
      setCode('');
      setCard(null);
      lookup.reset();
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);

  const lookup = useMutation({
    mutationFn: (c: string) => api.giftCard(c),
    onSuccess: (c) => setCard(c),
    onError: () => setCard(null),
  });
  const adjust = useMutation({
    mutationFn: () => api.giftCardAdjust(card!.code, Number(adjustAmount), adjustReason.trim()),
    onSuccess: (c) => {
      setCard(c);
      setAdjustAmount('');
      setAdjustReason('');
    },
  });
  const disable = useMutation({
    mutationFn: (disabled: boolean) => api.giftCardSetDisabled(card!.code, disabled),
    onSuccess: (c) => setCard(c),
  });

  const adjustValue = Number(adjustAmount);
  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t('counter.giftCards.lookupTitle')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <Stack direction="row" spacing={1}>
            <TextField
              autoFocus
              fullWidth
              label={t('counter.giftCards.number')}
              value={code}
              onChange={(e) => setCode(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter' && code.trim()) {
                  e.preventDefault();
                  lookup.mutate(code.trim());
                }
              }}
            />
            <Button variant="outlined" disabled={!code.trim() || lookup.isPending} onClick={() => lookup.mutate(code.trim())}>
              {t('counter.giftCards.check')}
            </Button>
          </Stack>
          {lookup.isError && <Alert severity="warning">{(lookup.error as Error).message}</Alert>}
          {card && (
            <>
              <Stack direction="row" spacing={1} alignItems="center">
                <Typography variant="h5" sx={{ flexGrow: 1 }}>
                  {t('counter.giftCards.balance', { amount: fmt.money(card.balance) })}
                </Typography>
                {card.disabled && <Chip color="error" label={t('counter.giftCards.disabled')} />}
              </Stack>
              <Typography variant="body2" color="text.secondary">
                {card.code} · {t('counter.giftCards.issued', { date: fmt.date(card.createdAt) })}
              </Typography>
              <Table size="small">
                <TableHead>
                  <TableRow>
                    <TableCell>{t('counter.giftCards.when')}</TableCell>
                    <TableCell>{t('counter.giftCards.what')}</TableCell>
                    <TableCell align="right">{t('counter.giftCards.amount')}</TableCell>
                  </TableRow>
                </TableHead>
                <TableBody>
                  {card.entries.map((e, i) => (
                    <TableRow key={i}>
                      <TableCell>{fmt.dateTime(e.createdAt)}</TableCell>
                      <TableCell>
                        {e.reason}
                        <Typography variant="caption" color="text.secondary" component="div">
                          {e.createdByName}
                        </Typography>
                      </TableCell>
                      <TableCell align="right">{fmt.money(e.amount)}</TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
              {isAdmin && (
                <Stack spacing={1}>
                  <Typography variant="subtitle2">{t('counter.giftCards.adjustTitle')}</Typography>
                  <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
                    <TextField
                      size="small"
                      type="number"
                      label={t('counter.giftCards.adjustAmount')}
                      helperText={t('counter.giftCards.adjustHint')}
                      value={adjustAmount}
                      onChange={(e) => setAdjustAmount(e.target.value)}
                      slotProps={{ input: { startAdornment: <InputAdornment position="start">$</InputAdornment> } }}
                      sx={{ width: 170 }}
                    />
                    <TextField
                      size="small"
                      fullWidth
                      label={t('counter.giftCards.reason')}
                      value={adjustReason}
                      onChange={(e) => setAdjustReason(e.target.value)}
                      slotProps={{ htmlInput: { maxLength: 300 } }}
                    />
                    <Button
                      variant="outlined"
                      disabled={!adjustValue || !adjustReason.trim() || adjust.isPending}
                      onClick={() => adjust.mutate()}
                    >
                      {t('counter.giftCards.adjust')}
                    </Button>
                  </Stack>
                  {adjust.isError && <Alert severity="error">{(adjust.error as Error).message}</Alert>}
                  <FormControlLabel
                    control={
                      <Switch
                        checked={card.disabled}
                        disabled={disable.isPending}
                        onChange={(e) => disable.mutate(e.target.checked)}
                      />
                    }
                    label={t('counter.giftCards.disableLabel')}
                  />
                </Stack>
              )}
            </>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.close')}</Button>
      </DialogActions>
    </Dialog>
  );
}
