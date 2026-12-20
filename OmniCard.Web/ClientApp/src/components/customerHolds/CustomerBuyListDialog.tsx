import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import {
  Alert,
  Badge,
  Box,
  Button,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  Link,
  Stack,
  Switch,
  Tab,
  Tabs,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import ContentPasteIcon from '@mui/icons-material/ContentPaste';
import { api } from '../../api/client';
import type { CustomerBuyListItemDto } from '../../api/types';
import { useGame } from '../../context/GameContext';
import { useSite } from '../../context/SiteContext';
import { usePermissions } from '../../context/usePermissions';
import { useIsPhone } from '../../lib/responsive';
import { groupByCustomer } from '../../lib/customerHolds';
import { AddCardDialog } from '../dialogs/AddCardDialog';
import { OrderDetailDrawer } from '../dialogs/OrderDetailDrawer';
import {
  CustomerBuyListBulkDialog,
  CustomerBuyListItemDialog,
  CustomerBuyListTable,
  InStockDialog,
  RemoveItemDialog,
} from './CustomerBuyListParts';
import { CustomerGroup, HistoryTable } from './HoldTables';
import { useNow, useRefreshHolds } from './holdBits';

/**
 * One customer's buy list (Sales ▸ Customers ▸ Buy list, or a name in the holds queue): the cards they want, copies
 * held for them now with the hold actions, and the holds that ended. Cards are added from the catalog (Add card) or
 * pasted as a list; In stock holds copies already on hand.
 */
export function CustomerBuyListDialog({ customerId, onClose }: { customerId: number | null; onClose: () => void }) {
  return customerId != null ? <CustomerBuyList key={customerId} customerId={customerId} onClose={onClose} /> : null;
}

function CustomerBuyList({ customerId, onClose }: { customerId: number; onClose: () => void }) {
  const { t } = useTranslation();
  const { game } = useGame();
  const { siteId, sites, multiSite } = useSite();
  const { can } = usePermissions();
  const isPhone = useIsPhone();
  const refresh = useRefreshHolds();
  const now = useNow();
  const canManage = can('sales.holds.manage');
  const [tab, setTab] = useState<'wanted' | 'holds' | 'history'>('wanted');
  const [showClosed, setShowClosed] = useState(false);
  const [adding, setAdding] = useState(false);
  const [pasting, setPasting] = useState(false);
  const [editing, setEditing] = useState<CustomerBuyListItemDto | null>(null);
  const [removing, setRemoving] = useState<CustomerBuyListItemDto | null>(null);
  const [stockFor, setStockFor] = useState<CustomerBuyListItemDto | null>(null);
  const [orderId, setOrderId] = useState<number | null>(null);

  const overview = useQuery({
    queryKey: ['customer-buy-list-overview', customerId],
    queryFn: () => api.customerBuyListOverview(customerId),
  });
  const customers = useQuery({ queryKey: ['customers'], queryFn: api.customers });
  const customer = customers.data?.find((c) => c.id === customerId);
  const name = customer?.name ?? overview.data?.items[0]?.customerName ?? '';
  const items = (overview.data?.items ?? []).filter(
    (i) => showClosed || i.status === 'Active' || i.status === 'PartiallyMatched',
  );
  const closedCount = (overview.data?.items ?? []).filter((i) => i.status === 'Fulfilled' || i.status === 'Cancelled').length;
  const holds = overview.data?.holds ?? [];
  const group = groupByCustomer(holds)[0];
  const siteName = sites.find((s) => s.id === siteId)?.name;

  return (
    <Dialog open onClose={onClose} maxWidth="lg" fullWidth fullScreen={isPhone}>
      <DialogTitle>
        {t('sales.customerBuyLists.dialog.title', { customer: name })}
        {customer && (
          <Typography variant="body2" color="text.secondary">
            {customer.email && (
              <Link href={`mailto:${customer.email}`} underline="hover">
                {customer.email}
              </Link>
            )}
            {customer.email && customer.phone && ' · '}
            {customer.phone}
          </Typography>
        )}
      </DialogTitle>
      <DialogContent>
        <Tabs value={tab} onChange={(_, v) => setTab(v)} sx={{ mb: 2 }}>
          <Tab value="wanted" label={t('sales.customerBuyLists.dialog.wanted')} />
          <Tab
            value="holds"
            label={
              <Badge color="secondary" badgeContent={holds.length} sx={{ pr: holds.length ? 1.5 : 0 }}>
                {t('sales.customerBuyLists.dialog.holds')}
              </Badge>
            }
          />
          <Tab value="history" label={t('sales.customerBuyLists.dialog.history')} />
        </Tabs>
        {overview.isError && <Alert severity="error">{(overview.error as Error).message}</Alert>}
        {overview.isLoading ? (
          <CircularProgress />
        ) : tab === 'wanted' ? (
          <Stack spacing={1.5}>
            <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
              {canManage && (
                <>
                  <Button variant="contained" startIcon={<AddIcon />} onClick={() => setAdding(true)}>
                    {t('sales.customerBuyLists.dialog.addCard')}
                  </Button>
                  <Button startIcon={<ContentPasteIcon />} onClick={() => setPasting(true)}>
                    {t('sales.customerBuyLists.dialog.paste')}
                  </Button>
                </>
              )}
              <Box sx={{ flex: 1 }} />
              {closedCount > 0 && (
                <FormControlLabel
                  control={<Switch checked={showClosed} onChange={(e) => setShowClosed(e.target.checked)} />}
                  label={t('sales.customerBuyLists.showClosed', { count: closedCount })}
                />
              )}
            </Stack>
            <CustomerBuyListTable
              items={items}
              onEdit={setEditing}
              onStock={setStockFor}
              onRemove={setRemoving}
            />
          </Stack>
        ) : tab === 'holds' ? (
          group ? (
            <CustomerGroup group={group} now={now} withSite={multiSite} onDone={(r) => r.orderIds[0] && setOrderId(r.orderIds[0])} />
          ) : (
            <Typography color="text.secondary">{t('sales.customerBuyLists.dialog.noHolds')}</Typography>
          )
        ) : (
          <HistoryTable holds={overview.data?.history ?? []} withSite={multiSite} onOrder={setOrderId} showCustomer={false} />
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.close')}</Button>
      </DialogActions>
      {adding && (
        <AddCardDialog
          open
          onClose={() => setAdding(false)}
          defaultGame={game}
          target={{ kind: 'customerBuyList', customerId, customerName: name, siteId, siteName }}
          onDone={refresh}
        />
      )}
      <CustomerBuyListBulkDialog
        customerId={customerId}
        customerName={name}
        open={pasting}
        defaultGame={game}
        onClose={() => setPasting(false)}
      />
      <CustomerBuyListItemDialog item={editing} onClose={() => setEditing(null)} />
      <RemoveItemDialog item={removing} onClose={() => setRemoving(null)} />
      <InStockDialog item={stockFor} onClose={() => setStockFor(null)} />
      <OrderDetailDrawer orderId={orderId} onClose={() => setOrderId(null)} />
    </Dialog>
  );
}
