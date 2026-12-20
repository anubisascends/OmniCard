import { Chip, Tooltip } from '@mui/material';
import { useTranslation } from 'react-i18next';

/** "Held" on a card row: copies of this stack held for customers (hover names them). Held copies aren't listed or
 *  sold until the hold is fulfilled or released (Sales ▸ Customer holds). */
export function HeldChip({ copies, heldFor, small }: { copies: number; heldFor?: string | null; small?: boolean }) {
  const { t } = useTranslation();
  return (
    <Tooltip title={t('collection.status.heldTooltip', { count: copies, customers: heldFor ?? '' })}>
      <Chip
        size="small"
        color="secondary"
        variant="outlined"
        sx={small ? { height: 18, fontSize: 11 } : { ml: 0.5 }}
        label={t('collection.status.held', { count: copies })}
      />
    </Tooltip>
  );
}
