import { useState } from 'react';
import { Link as RouterLink } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { Box, Button, Chip, Link, List, ListItem, ListItemText, Popover } from '@mui/material';
import LocalShippingIcon from '@mui/icons-material/LocalShipping';
import { api } from '../../../api/client';
import type { StockTransferStatus } from '../../../api/types';
import { useSite } from '../../../context/SiteContext';
import { usePermissions } from '../../../context/usePermissions';
import { useFormatters } from '../../../i18n/format';

const STATUS_COLOR: Record<StockTransferStatus, 'default' | 'info' | 'primary' | 'success' | 'warning'> = {
  Draft: 'default',
  Requested: 'info',
  InTransit: 'primary',
  Received: 'success',
  ReceivedWithDiscrepancy: 'warning',
  Cancelled: 'default',
};

export function TransferStatusChip({ status }: { status: StockTransferStatus }) {
  const { t } = useTranslation();
  return <Chip size="small" color={STATUS_COLOR[status]} label={t(`inventory.transfers.status.${status}`)} />;
}

/** The store's sites as ends of a transfer. Empty for a user who can't make transfers (and in OmniCard Personal). */
export function useTransferSites() {
  const { can } = usePermissions();
  return useQuery({ queryKey: ['sites', 'transfer'], queryFn: api.transferSites, enabled: can('transfers.manage'), staleTime: 60_000 });
}

/** Whether "Transfer to another site" makes sense here: the right to, and somewhere to send it. */
export function useCanTransfer(): boolean {
  return (useTransferSites().data?.length ?? 0) > 1;
}

interface Printing {
  setCode?: string | null;
  collectorNumber?: string | null;
  foil: boolean;
  condition?: string | null;
  language?: string | null;
  slabLabel?: string | null;
}

/** "LEA · #1 · Foil · NM · en" — what tells this copy from others of the same name. */
export function usePrintingText() {
  const { t } = useTranslation();
  return (p: Printing) =>
    [
      p.setCode,
      p.collectorNumber ? `#${p.collectorNumber}` : null,
      p.foil ? t('inventory.transfers.foil') : null,
      p.slabLabel || p.condition,
      p.language,
    ]
      .filter(Boolean)
      .join(' · ');
}

/**
 * "3 in transit": copies on their way from or to the picked site, which aren't in anyone's stock. Opens a list of them
 * with their transfers. Shows nothing when there are none. `cards` keeps to singles or to other products, `productId`
 * to one product.
 */
export function InTransitIndicator({ cards, productId }: { cards?: boolean; productId?: number }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { can } = usePermissions();
  const { siteId } = useSite();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const list = useQuery({
    queryKey: ['in-transit', siteId ?? null],
    queryFn: () => api.transfersInTransit(siteId),
    enabled: can('transfers.view'),
  });
  const items = (list.data ?? []).filter((i) => (cards == null || i.isCard === cards) && (productId == null || i.productId === productId));
  if (items.length === 0) return null;
  const count = items.reduce((sum, i) => sum + i.quantity, 0);
  return (
    <>
      <Button size="small" color="info" variant="outlined" startIcon={<LocalShippingIcon />} onClick={(e) => setAnchor(e.currentTarget)}>
        {t('inventory.transfers.indicator', { count, countText: fmt.number(count) })}
      </Button>
      <Popover
        open={!!anchor}
        anchorEl={anchor}
        onClose={() => setAnchor(null)}
        anchorOrigin={{ vertical: 'bottom', horizontal: 'left' }}
        slotProps={{ paper: { 'aria-label': t('inventory.transfers.indicatorTitle'), role: 'dialog' } }}
      >
        <Box sx={{ px: 2, pt: 1.5, maxWidth: 420, typography: 'body2', color: 'text.secondary' }}>{t('inventory.transfers.indicatorHelp')}</Box>
        <List dense sx={{ maxHeight: 320, overflowY: 'auto', maxWidth: 420 }}>
          {items.map((i) => (
            <ListItem key={`${i.transferId}-${i.productId}`}>
              <ListItemText
                primary={t('inventory.transfers.copiesOf', { quantity: fmt.number(i.quantity), name: i.name })}
                secondary={
                  <>
                    {t('inventory.transfers.route', { from: i.fromSiteName, to: i.toSiteName })}
                    {' · '}
                    <Link component={RouterLink} to={`/inventory/transfers?transfer=${i.transferId}`} onClick={() => setAnchor(null)}>
                      {i.transferNumber}
                    </Link>
                  </>
                }
              />
            </ListItem>
          ))}
        </List>
      </Popover>
    </>
  );
}
