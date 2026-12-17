import { useEffect, useState } from 'react';
import {
  Alert,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Stack,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { RewardPreviewDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { creditFor, pointsFor } from '../../lib/rewardMath';
import { KeypadDisplay, TouchKeypad, pressKey, touchSx } from '../register/TouchKeypad';
import { usePointsText } from './useRewards';

const MAX_DIGITS = 8;
const big = { minHeight: 48, ...touchSx };

/**
 * Redeem points on a sale: type points or dollars (keypad or keyboard), or take the most or half of it with one tap.
 * It never goes over what the sale can use; the server checks again and answers with the recalculated cart.
 */
export function RedeemPointsDialog({
  open,
  rewards,
  onClose,
  onSubmit,
}: {
  open: boolean;
  rewards: RewardPreviewDto;
  onClose: () => void;
  onSubmit: (change: { points: number } | { credit: number }) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const pointsText = usePointsText();
  const [by, setBy] = useState<'points' | 'credit'>('points');
  // Whole points, or cents.
  const [units, setUnits] = useState(0);
  const { pointsPerDollar, maxPoints, maxCredit, minimumPoints, redeemPoints } = rewards;

  // Opens on what the sale uses now, else on the most it can.
  useEffect(() => {
    if (!open) return;
    setBy('points');
    setUnits(redeemPoints > 0 ? redeemPoints : maxPoints);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);

  const points = by === 'points' ? units : pointsFor(units / 100, pointsPerDollar);
  const credit = by === 'points' ? creditFor(units, pointsPerDollar) : units / 100;
  const tooMany = by === 'points' ? points > maxPoints : credit > maxCredit;
  const tooFew = points > 0 && points < minimumPoints;
  const valid = units === 0 || (!tooMany && !tooFew && credit > 0);

  const choose = (value: number) => setUnits(by === 'points' ? value : Math.round(creditFor(value, pointsPerDollar) * 100));
  const half = Math.floor(maxPoints / 2);
  const submit = () => {
    if (valid) onSubmit(by === 'points' ? { points: units } : { credit: units / 100 });
  };

  return (
    <Dialog
      open={open}
      onClose={onClose}
      fullWidth
      maxWidth="xs"
      onKeyDown={(e) => {
        if (/^\d$/.test(e.key)) setUnits((u) => pressKey(u, e.key, MAX_DIGITS));
        else if (e.key === 'Backspace') setUnits((u) => pressKey(u, 'back', MAX_DIGITS));
        // Enter on a focused button presses that button.
        else if (e.key === 'Enter' && !(e.target as HTMLElement).closest('button')) {
          e.preventDefault();
          submit();
        } else return;
        e.stopPropagation();
      }}
    >
      <DialogTitle>{t('rewards.redeem.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={1.5} sx={{ pt: 0.5 }}>
          <Typography variant="body2" color="text.secondary">
            {pointsText('redeem.have', rewards.balance, { amount: fmt.money(rewards.creditValue) })}
            <br />
            {pointsText('redeem.upTo', maxPoints, { amount: fmt.money(maxCredit) })}
          </Typography>
          <ToggleButtonGroup
            exclusive
            fullWidth
            value={by}
            onChange={(_, next: 'points' | 'credit' | null) => {
              if (!next || next === by) return;
              setUnits(next === 'points' ? points : Math.round(credit * 100));
              setBy(next);
            }}
          >
            <ToggleButton value="points" sx={big}>
              {t('rewards.redeem.byPoints')}
            </ToggleButton>
            <ToggleButton value="credit" sx={big}>
              {t('rewards.redeem.byAmount')}
            </ToggleButton>
          </ToggleButtonGroup>
          <KeypadDisplay units={units} mode={by === 'points' ? 'integer' : 'money'} />
          <Typography variant="body2" textAlign="right" color="text.secondary">
            {by === 'points' ? t('rewards.redeem.worth', { amount: fmt.money(credit) }) : pointsText('redeem.costs', points)}
          </Typography>
          <Stack direction="row" spacing={1}>
            <Button variant="outlined" sx={{ ...big, flex: 1 }} onClick={() => choose(maxPoints)}>
              {t('rewards.redeem.useMax')}
            </Button>
            <Button variant="outlined" sx={{ ...big, flex: 1 }} disabled={half <= 0 || half < minimumPoints} onClick={() => choose(half)}>
              {t('rewards.redeem.half')}
            </Button>
            <Button variant="outlined" color="inherit" sx={{ ...big, flex: 1 }} onClick={() => setUnits(0)}>
              {t('rewards.redeem.clear')}
            </Button>
          </Stack>
          <TouchKeypad units={units} onChange={setUnits} mode={by === 'points' ? 'integer' : 'money'} maxDigits={MAX_DIGITS} />
          {tooMany && <Alert severity="warning">{pointsText('redeem.upTo', maxPoints, { amount: fmt.money(maxCredit) })}</Alert>}
          {tooFew && <Alert severity="warning">{pointsText('redeem.minimum', minimumPoints)}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2, gap: 1, ...touchSx }}>
        <Button onClick={onClose} sx={{ minHeight: 48 }}>
          {t('common.actions.cancel')}
        </Button>
        <Button variant="contained" disabled={!valid} onClick={submit} sx={{ minHeight: 48, minWidth: 140 }}>
          {units === 0 ? t('rewards.redeem.takeOff') : t('rewards.redeem.apply', { amount: fmt.money(credit) })}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
