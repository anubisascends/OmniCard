import { Box, LinearProgress, Stack, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { RewardProgressDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';

/** How far a customer is to the next reward level. */
export function RewardProgress({ next }: { next: RewardProgressDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const spend = next.qualificationType === 'LifetimeSpend' || next.qualificationType === 'RollingSpend';
  const show = (n: number) => (spend ? fmt.money(n) : fmt.number(n));
  const share = next.threshold > 0 ? Math.min(100, Math.max(0, (next.current / next.threshold) * 100)) : 100;
  const label = t('rewards.customer.next', { level: next.level.name });
  return (
    <Box>
      <Stack direction="row" justifyContent="space-between" spacing={1} sx={{ mb: 0.5 }}>
        <Typography variant="body2" fontWeight={600}>
          {label}
        </Typography>
        <Typography variant="body2" color="text.secondary">
          {t(spend ? 'rewards.customer.progressSpend' : 'rewards.customer.progressPoints', {
            current: show(next.current),
            threshold: show(next.threshold),
          })}
          {next.qualificationDays ? ` ${t('rewards.customer.inDays', { count: next.qualificationDays })}` : ''}
        </Typography>
      </Stack>
      <LinearProgress variant="determinate" value={share} aria-label={label} sx={{ height: 8, borderRadius: 4 }} />
    </Box>
  );
}
