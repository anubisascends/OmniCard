import { Box, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { PurchaseOrdersTab } from '../components/purchasing/PurchaseOrdersTab';
import { LowStockTab } from '../components/purchasing/LowStockTab';
import { SuppliersTab } from '../components/purchasing/SuppliersTab';
import { PURCHASING_LEGACY, PURCHASING_SECTIONS } from '../components/nav/navConfig';
import { SectionHeading, useSectionRoute } from '../components/nav/useSectionRoute';

/** Purchasing: purchase orders to distributors, low stock with Reorder, and the supplier list; each a sidebar
 *  item (`/purchasing/orders`, `/purchasing/low-stock`, `/purchasing/suppliers`). */
export function PurchasingPage() {
  const { t } = useTranslation();
  const { section, redirect } = useSectionRoute('/purchasing', PURCHASING_SECTIONS, PURCHASING_LEGACY);
  if (redirect) return redirect;
  if (!section) return null;

  return (
    <Box>
      <Box sx={{ mb: 1 }}>
        <SectionHeading pageKey="purchasing.title" section={section} />
      </Box>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
        {t('purchasing.intro')}
      </Typography>
      {section.key === 'orders' && <PurchaseOrdersTab />}
      {section.key === 'low-stock' && <LowStockTab />}
      {section.key === 'suppliers' && <SuppliersTab />}
    </Box>
  );
}
