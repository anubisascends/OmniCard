import { useSearchParams } from 'react-router-dom';
import { Box, Tab, Tabs, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { usePermissions } from '../context/usePermissions';
import { PurchaseOrdersTab } from '../components/purchasing/PurchaseOrdersTab';
import { LowStockTab } from '../components/purchasing/LowStockTab';
import { SuppliersTab } from '../components/purchasing/SuppliersTab';

type PurchasingTab = 'orders' | 'lowStock' | 'suppliers';

/** Purchasing: purchase orders to distributors, low stock with Reorder, and the supplier list. */
export function PurchasingPage() {
  const { t } = useTranslation();
  const { canAny } = usePermissions();
  // Low stock is a buyer's view: receivers only work through the orders.
  const tabs: PurchasingTab[] = canAny('purchasing.view', 'purchasing.manage')
    ? ['orders', 'lowStock', 'suppliers']
    : ['orders', 'suppliers'];
  const [params, setParams] = useSearchParams();
  const requested = params.get('tab') as PurchasingTab | null;
  const tab: PurchasingTab = requested && tabs.includes(requested) ? requested : 'orders';

  return (
    <Box>
      <Typography variant="h4" gutterBottom>
        {t('purchasing.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
        {t('purchasing.intro')}
      </Typography>
      <Tabs
        value={tab}
        onChange={(_, v: PurchasingTab) => setParams(v === 'orders' ? {} : { tab: v }, { replace: true })}
        sx={{ mb: 2, borderBottom: 1, borderColor: 'divider' }}
        variant="scrollable"
        allowScrollButtonsMobile
      >
        {tabs.map((k) => (
          <Tab key={k} value={k} label={t(`purchasing.tabs.${k}`)} />
        ))}
      </Tabs>
      {tab === 'orders' && <PurchaseOrdersTab />}
      {tab === 'lowStock' && <LowStockTab />}
      {tab === 'suppliers' && <SuppliersTab />}
    </Box>
  );
}
