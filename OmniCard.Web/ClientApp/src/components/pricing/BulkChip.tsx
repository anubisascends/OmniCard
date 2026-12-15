import { Chip, Tooltip } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { useFormatters } from '../../i18n/format';

/** Marks a card that counts as bulk (Settings ▸ Pricing ▸ Bulk pricing); the tooltip gives what one copy counts
 * for in value totals. */
export function BulkChip({ unitValue, size = 'small' }: { unitValue?: number | null; size?: 'small' | 'medium' }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  return (
    <Tooltip
      title={
        unitValue != null
          ? t('sales.pricing.bulk.chipTooltip', { value: fmt.rate(unitValue) })
          : t('sales.pricing.bulk.chipTooltipPlain')
      }
    >
      <Chip
        size={size}
        variant="outlined"
        label={t('sales.pricing.bulk.chip')}
        sx={size === 'small' ? { height: 18, fontSize: '0.7rem', '& .MuiChip-label': { px: 0.75 } } : undefined}
      />
    </Tooltip>
  );
}
