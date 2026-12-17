import { useState } from 'react';
import { Button, Paper, Stack, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { CounterCartDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { touchSx } from '../register/TouchKeypad';
import { RedeemPointsDialog } from './RedeemPointsDialog';
import { RewardLevelBadge } from './RewardLevelBadge';
import { usePointsText } from './useRewards';

/** What's left to pay once the cart's reward points have paid their part. */
export const cartDue = (cart: CounterCartDto) => Math.round((cart.total - (cart.rewards?.redeemCredit ?? 0)) * 100) / 100;

/**
 * The customer's rewards on a counter sale (Counter and Register): level, points and their value, the Redeem points
 * button and what the sale will earn. Shows nothing for the walk-in customer or without a reward program.
 */
export function CartRewards({
  cart,
  busy,
  onPoints,
}: {
  cart: CounterCartDto;
  busy: boolean;
  onPoints: (change: { points: number } | { credit: number }) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const pointsText = usePointsText();
  const [open, setOpen] = useState(false);
  const rewards = cart.rewards;
  if (!rewards) return null;
  const redeeming = rewards.redeemPoints > 0;
  const canRedeem = rewards.allowRedemption && rewards.maxPoints > 0;
  const big = { minHeight: 48, ...touchSx };
  return (
    <Paper variant="outlined" sx={{ p: 1.5 }}>
      <Stack spacing={1}>
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
          {rewards.level ? (
            <RewardLevelBadge level={rewards.level} />
          ) : (
            <Typography variant="subtitle2">{t('rewards.checkout.title')}</Typography>
          )}
          <Typography variant="body2">
            {pointsText('checkout.balance', rewards.balance, { amount: fmt.money(rewards.creditValue) })}
          </Typography>
        </Stack>
        {redeeming && (
          <Typography variant="body2" color="success.main" fontWeight={600}>
            {pointsText('checkout.redeeming', rewards.redeemPoints, { amount: fmt.money(rewards.redeemCredit) })}
          </Typography>
        )}
        {rewards.allowRedemption && cart.lines.length > 0 && (canRedeem || redeeming) && (
          <Stack direction="row" spacing={1}>
            <Button variant={redeeming ? 'outlined' : 'contained'} color="secondary" disabled={busy} onClick={() => setOpen(true)} sx={{ ...big, flex: 1 }}>
              {redeeming ? t('rewards.checkout.change') : t('rewards.checkout.redeem')}
            </Button>
            {redeeming && (
              <Button variant="outlined" color="inherit" disabled={busy} onClick={() => onPoints({ points: 0 })} sx={{ ...big, flex: 1 }}>
                {t('rewards.checkout.clear')}
              </Button>
            )}
          </Stack>
        )}
        {rewards.allowRedemption && rewards.balance > 0 && rewards.balance < rewards.minimumPoints && (
          <Typography variant="caption" color="text.secondary">
            {pointsText('checkout.notEnough', rewards.minimumPoints)}
          </Typography>
        )}
        {cart.lines.length > 0 && (
          <Typography variant="caption" color="text.secondary">
            {pointsText('checkout.earns', rewards.estimatedPoints)}
            {rewards.multiplier !== 1 && rewards.estimatedPoints > 0 && ` · ${t('rewards.checkout.multiplier', { multiplier: fmt.number(rewards.multiplier) })}`}
          </Typography>
        )}
      </Stack>
      <RedeemPointsDialog
        open={open}
        rewards={rewards}
        onClose={() => setOpen(false)}
        onSubmit={(change) => {
          setOpen(false);
          onPoints(change);
        }}
      />
    </Paper>
  );
}

/** "Earned 12 points · 340 points now · New level: Gold", after a sale. */
export function EarnedPoints({ result }: { result: { pointsEarned?: number | null; pointsBalance?: number | null; newLevel?: string | null } }) {
  const { t } = useTranslation();
  const pointsText = usePointsText();
  if (result.pointsBalance == null) return null;
  return (
    <Typography variant="body2">
      {[
        result.pointsEarned ? pointsText('done.earned', result.pointsEarned) : null,
        pointsText('done.balance', result.pointsBalance),
        result.newLevel ? t('rewards.done.newLevel', { level: result.newLevel }) : null,
      ]
        .filter(Boolean)
        .join(' · ')}
    </Typography>
  );
}
