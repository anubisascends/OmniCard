import { Chip, Tooltip } from '@mui/material';
import { useTranslation } from 'react-i18next';

const COLORS = { listed: 'success', pending: 'info', soldOut: 'default', error: 'error', removing: 'default', notConnected: 'warning' } as const;

/** How a copy's CardNexus listing is doing; nothing when it has none. `plain` leaves out the name (its own table). */
export function CardNexusChip({ status, small, plain }: { status?: string | null; small?: boolean; plain?: boolean }) {
  const { t } = useTranslation();
  if (!status) return null;
  const state = t(`sales.cardNexus.status.${status}`);
  return (
    <Tooltip title={t(`sales.cardNexus.statusHelp.${status}`)}>
      <Chip
        size="small"
        variant="outlined"
        color={COLORS[status as keyof typeof COLORS] ?? 'default'}
        sx={small ? { height: 18, fontSize: 11 } : undefined}
        label={plain ? state : status === 'listed' ? t('common.channels.CardNexus') : t('sales.cardNexus.chip', { state })}
      />
    </Tooltip>
  );
}
