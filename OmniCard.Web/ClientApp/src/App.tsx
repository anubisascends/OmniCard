import { lazy, Suspense } from 'react';
import { Route, Routes } from 'react-router-dom';
import { LinearProgress } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { AppShell } from './components/AppShell';
import { RequirePermission } from './components/RequirePermission';
import { PersonalWelcome } from './components/PersonalWelcome';
import { DashboardPage } from './pages/DashboardPage';
import { CollectionPage } from './pages/CollectionPage';
import { LocationsPage } from './pages/LocationsPage';
import { LocationDetailPage } from './pages/LocationDetailPage';
import { BinderPage } from './pages/BinderPage';
import { SetsPage } from './pages/SetsPage';
import { SalesPage } from './pages/SalesPage';
import { CounterPage } from './pages/CounterPage';
import { RegisterPage } from './pages/RegisterPage';
import { InventoryPage } from './pages/InventoryPage';
import { ImportPage } from './pages/ImportPage';
import { ScanPage } from './pages/ScanPage';
import { AuditPage } from './pages/AuditPage';
import { ScanBatchPage } from './pages/ScanBatchPage';
import { ListsPage } from './pages/ListsPage';
import { TradesPage } from './pages/TradesPage';
import { BuyListPage } from './pages/BuyListPage';
import { IntakePage } from './pages/IntakePage';
import { IntakeHistoryPage } from './pages/IntakeHistoryPage';
import { SettingsPage } from './pages/SettingsPage';
import { AccountPage } from './pages/AccountPage';
import { CardDetailPage } from './pages/CardDetailPage';
import { PlaceholderPage } from './pages/PlaceholderPage';

// Help bundles every topic's Markdown, so it's split into its own chunk and only loaded on demand.
const HelpPage = lazy(() => import('./pages/HelpPage').then((m) => ({ default: m.HelpPage })));
// Ship carries the barcode decoder, so it's split out too.
const ShipPage = lazy(() => import('./pages/ShipPage').then((m) => ({ default: m.ShipPage })));
const PURCHASING_PERMS = ['purchasing.view', 'purchasing.manage', 'purchasing.receive'];
const PurchasingPage = lazy(() => import('./pages/PurchasingPage').then((m) => ({ default: m.PurchasingPage })));
const OpenProductPage = lazy(() => import('./pages/OpenProductPage').then((m) => ({ default: m.OpenProductPage })));
const PurchaseOrderPage = lazy(() => import('./pages/PurchaseOrderPage').then((m) => ({ default: m.PurchaseOrderPage })));
const PreOrdersPage = lazy(() => import('./pages/PreOrdersPage').then((m) => ({ default: m.PreOrdersPage })));
const EventsPage = lazy(() => import('./pages/EventsPage').then((m) => ({ default: m.EventsPage })));
const LocationMovementsPage = lazy(() => import('./pages/LocationMovementsPage').then((m) => ({ default: m.LocationMovementsPage })));
const EventPage = lazy(() => import('./pages/EventPage').then((m) => ({ default: m.EventPage })));
const ReportsPage = lazy(() => import('./pages/ReportsPage').then((m) => ({ default: m.ReportsPage })));

export function App() {
  const { t } = useTranslation();
  return (
    <AppShell>
      {/* OmniCard Personal's first run: offers to download card data while there is none. */}
      <PersonalWelcome />
      {/* Pages split into sidebar sections (Sales, Reports, Purchasing, Pre-orders, Open product,
          Administration) take `/<page>/:section?`: the bare page, an old `?tab=` link, or a section the user
          can't see redirects to one they can (useSectionRoute). */}
      <Routes>
        <Route path="/" element={<RequirePermission anyOf={['dashboard.view']}><DashboardPage /></RequirePermission>} />
        <Route path="/scan" element={<RequirePermission anyOf={['scan.view']}><ScanPage /></RequirePermission>} />
        <Route path="/scan/batch/:batchId" element={<RequirePermission anyOf={['scan.view']}><ScanBatchPage /></RequirePermission>} />
        <Route path="/collection" element={<RequirePermission anyOf={['collection.view']}><CollectionPage /></RequirePermission>} />
        {/* A card's own page — where the QR code on a printed label leads. */}
        <Route path="/card/:id" element={<RequirePermission anyOf={['collection.view']}><CardDetailPage /></RequirePermission>} />
        <Route path="/locations" element={<RequirePermission anyOf={['locations.view']}><LocationsPage /></RequirePermission>} />
        {/* Admins only: the page checks (a permission can't say it). */}
        <Route path="/locations/movements" element={<RequirePermission anyOf={['locations.view']}><Suspense fallback={<LinearProgress />}><LocationMovementsPage /></Suspense></RequirePermission>} />
        <Route path="/location/:id" element={<RequirePermission anyOf={['locations.view']}><LocationDetailPage /></RequirePermission>} />
        <Route path="/audit/:locationId" element={<RequirePermission anyOf={['collection.delete']}><AuditPage /></RequirePermission>} />
        <Route path="/binder/:id" element={<RequirePermission anyOf={['binder.view', 'binder.edit']}><BinderPage /></RequirePermission>} />
        <Route path="/sets" element={<RequirePermission anyOf={['sets.view']}><SetsPage /></RequirePermission>} />
        <Route path="/inventory/:section?" element={<RequirePermission anyOf={['inventory.view', 'transfers.view']}><InventoryPage /></RequirePermission>} />
        <Route path="/open-product/:section?" element={<RequirePermission anyOf={['inventory.open']}><Suspense fallback={<LinearProgress />}><OpenProductPage /></Suspense></RequirePermission>} />
        <Route path="/purchasing/:section?" element={<RequirePermission anyOf={PURCHASING_PERMS} requiresStoreEdition><Suspense fallback={<LinearProgress />}><PurchasingPage /></Suspense></RequirePermission>} />
        <Route path="/purchasing/orders/:id" element={<RequirePermission anyOf={PURCHASING_PERMS} requiresStoreEdition><Suspense fallback={<LinearProgress />}><PurchaseOrderPage /></Suspense></RequirePermission>} />
        <Route path="/import" element={<RequirePermission anyOf={['import.run']}><ImportPage /></RequirePermission>} />
        <Route path="/lists" element={<RequirePermission anyOf={['lists.view']}><ListsPage /></RequirePermission>} />
        <Route path="/buy-list" element={<BuyListPage />} />
        <Route path="/intake" element={<RequirePermission anyOf={['intake.quote']} requiresStoreEdition><IntakePage /></RequirePermission>} />
        <Route path="/intake/history" element={<RequirePermission anyOf={['intake.history']} requiresStoreEdition><IntakeHistoryPage /></RequirePermission>} />
        <Route path="/trades" element={<RequirePermission anyOf={['trades.view']}><TradesPage /></RequirePermission>} />
        <Route path="/ship" element={<RequirePermission anyOf={['sales.orders.ship', 'sales.orders.edit']}><Suspense fallback={<LinearProgress />}><ShipPage /></Suspense></RequirePermission>} />
        <Route path="/reports/:section?" element={<RequirePermission anyOf={['reports.read', 'reports.financials']}><Suspense fallback={<LinearProgress />}><ReportsPage /></Suspense></RequirePermission>} />
        <Route path="/counter" element={<RequirePermission anyOf={['sales.counter.sell']} requiresStoreEdition><CounterPage /></RequirePermission>} />
        <Route path="/register" element={<RequirePermission anyOf={['sales.counter.sell']} requiresStoreEdition><RegisterPage /></RequirePermission>} />
        <Route path="/preorders/:section?" element={<RequirePermission anyOf={['sales.preorders.view', 'sales.preorders.manage']} requiresStoreEdition><Suspense fallback={<LinearProgress />}><PreOrdersPage /></Suspense></RequirePermission>} />
        <Route path="/events" element={<RequirePermission anyOf={['events.view']} requiresStoreEdition><Suspense fallback={<LinearProgress />}><EventsPage /></Suspense></RequirePermission>} />
        <Route path="/events/:id" element={<RequirePermission anyOf={['events.view']} requiresStoreEdition><Suspense fallback={<LinearProgress />}><EventPage /></Suspense></RequirePermission>} />
        <Route path="/sales/:section?" element={<RequirePermission anyOf={['sales.orders.view', 'sales.customers.view', 'sales.listings.view', 'sales.kiosk.view', 'reports.financials']}><SalesPage /></RequirePermission>} />
        {/* Administration is always reachable: Appearance and Components are everyone's. Each section gates
            itself (SETTINGS_SECTIONS). */}
        <Route path="/settings/:section?" element={<SettingsPage />} />
        <Route path="/account" element={<AccountPage />} />
        {/* Help is open to everyone (no permission gate). */}
        <Route path="/help/:topicId?" element={<Suspense fallback={<LinearProgress />}><HelpPage /></Suspense>} />
        <Route path="*" element={<PlaceholderPage title={t('common.notFound')} />} />
      </Routes>
    </AppShell>
  );
}
