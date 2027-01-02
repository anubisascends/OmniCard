import DashboardIcon from '@mui/icons-material/Dashboard';
import PersonSearchIcon from '@mui/icons-material/PersonSearch';
import LibraryBooksIcon from '@mui/icons-material/LibraryBooks';
import CollectionsBookmarkIcon from '@mui/icons-material/CollectionsBookmark';
import Inventory2Icon from '@mui/icons-material/Inventory2';
import UnarchiveIcon from '@mui/icons-material/Unarchive';
import HistoryIcon from '@mui/icons-material/History';
import GridViewIcon from '@mui/icons-material/GridView';
import ChecklistIcon from '@mui/icons-material/Checklist';
import FormatListBulletedIcon from '@mui/icons-material/FormatListBulleted';
import TrackChangesIcon from '@mui/icons-material/TrackChanges';
import SyncAltIcon from '@mui/icons-material/SyncAlt';
import SwapHorizIcon from '@mui/icons-material/SwapHoriz';
import DocumentScannerIcon from '@mui/icons-material/DocumentScanner';
import PhotoCameraIcon from '@mui/icons-material/PhotoCamera';
import UploadFileIcon from '@mui/icons-material/UploadFile';
import PointOfSaleIcon from '@mui/icons-material/PointOfSale';
import CalculateIcon from '@mui/icons-material/Calculate';
import ShoppingCartCheckoutIcon from '@mui/icons-material/ShoppingCartCheckout';
import ViewKanbanIcon from '@mui/icons-material/ViewKanban';
import SellIcon from '@mui/icons-material/Sell';
import PeopleAltIcon from '@mui/icons-material/PeopleAlt';
import TabletMacIcon from '@mui/icons-material/TabletMac';
import EventAvailableIcon from '@mui/icons-material/EventAvailable';
import ViewListIcon from '@mui/icons-material/ViewList';
import LocalShippingIcon from '@mui/icons-material/LocalShipping';
import ShoppingBasketIcon from '@mui/icons-material/ShoppingBasket';
import RequestQuoteIcon from '@mui/icons-material/RequestQuote';
import LocalMallIcon from '@mui/icons-material/LocalMall';
import TrendingDownIcon from '@mui/icons-material/TrendingDown';
import BusinessIcon from '@mui/icons-material/Business';
import AssessmentIcon from '@mui/icons-material/Assessment';
import TrendingUpIcon from '@mui/icons-material/TrendingUp';
import CategoryIcon from '@mui/icons-material/Category';
import PaymentsIcon from '@mui/icons-material/Payments';
import ScheduleIcon from '@mui/icons-material/Schedule';
import HourglassBottomIcon from '@mui/icons-material/HourglassBottom';
import FactCheckIcon from '@mui/icons-material/FactCheck';
import ReportProblemOutlinedIcon from '@mui/icons-material/ReportProblemOutlined';
import RedeemIcon from '@mui/icons-material/Redeem';
import PercentIcon from '@mui/icons-material/Percent';
import MenuBookIcon from '@mui/icons-material/MenuBook';
import CodeIcon from '@mui/icons-material/Code';
import AdminPanelSettingsIcon from '@mui/icons-material/AdminPanelSettings';
import ReceiptLongIcon from '@mui/icons-material/ReceiptLong';
import AutoFixHighIcon from '@mui/icons-material/AutoFixHigh';
import SellOutlinedIcon from '@mui/icons-material/SellOutlined';
import PriceChangeIcon from '@mui/icons-material/PriceChange';
import LabelIcon from '@mui/icons-material/Label';
import StyleIcon from '@mui/icons-material/Style';
import PaletteIcon from '@mui/icons-material/Palette';
import CloudSyncIcon from '@mui/icons-material/CloudSync';
import VerifiedIcon from '@mui/icons-material/Verified';
import HubIcon from '@mui/icons-material/Hub';
import StorefrontIcon from '@mui/icons-material/Storefront';
import BadgeIcon from '@mui/icons-material/Badge';
import StoreMallDirectoryIcon from '@mui/icons-material/StoreMallDirectory';
import PeopleIcon from '@mui/icons-material/People';
import ManageSearchIcon from '@mui/icons-material/ManageSearch';
import BackupIcon from '@mui/icons-material/Backup';
import DriveFileMoveIcon from '@mui/icons-material/DriveFileMove';
import MoveUpIcon from '@mui/icons-material/MoveUp';
import AllInboxIcon from '@mui/icons-material/AllInbox';
import MoveToInboxIcon from '@mui/icons-material/MoveToInbox';
import QrCodeScannerIcon from '@mui/icons-material/QrCodeScanner';
import RestartAltIcon from '@mui/icons-material/RestartAlt';
import WidgetsIcon from '@mui/icons-material/Widgets';
import WorkspacePremiumIcon from '@mui/icons-material/WorkspacePremium';
import HelpOutlineIcon from '@mui/icons-material/HelpOutline';
import BookmarkAddedIcon from '@mui/icons-material/BookmarkAdded';
import ContactPageIcon from '@mui/icons-material/ContactPage';
import AccountBalanceIcon from '@mui/icons-material/AccountBalance';
import CelebrationIcon from '@mui/icons-material/Celebration';
import LocalOfferOutlinedIcon from '@mui/icons-material/LocalOfferOutlined';
import PaymentsOutlinedIcon from '@mui/icons-material/PaymentsOutlined';
import CalendarMonthIcon from '@mui/icons-material/CalendarMonth';
import type { ReactNode } from 'react';
import type { NavGroup, NavItem, NavSection, NavTree } from './navModel';

/**
 * The sidebar, in one place. Pages split into sections (Sales, Reports, Purchasing, Pre-orders, Open product,
 * Administration) have one sidebar item per section at `/<page>/<section>`; their section lists below are shared
 * by the sidebar and by the page, which shows the one in the URL (`useSectionRoute`). Visibility rules mirror
 * the server's. Every page of a store-only feature says `requiresStoreEdition` (its permission is never granted in
 * OmniCard Personal either); see "Edition gate" in CLAUDE.md.
 */

export type Section = NavSection & {
  icon: ReactNode;
  /** Sidebar label when the section's own is too terse. */
  navLabelKey?: string;
  /** Other words the menu search finds it by (`NavItem.keywordsKey`). */
  keywordsKey?: string;
};

const PURCHASING_PERMS = ['purchasing.view', 'purchasing.manage', 'purchasing.receive'];

export const SALES_SECTIONS: Section[] = [
  { key: 'orders', labelKey: 'sales.tabs.orders', icon: <ViewKanbanIcon />, perm: ['sales.orders.view'] },
  { key: 'listings', labelKey: 'sales.tabs.listings', icon: <SellIcon />, perm: ['sales.listings.view'] },
  { key: 'cardnexus', labelKey: 'sales.tabs.cardNexus', navLabelKey: 'nav.items.cardNexusListings', keywordsKey: 'nav.keywords.cardNexusListings', icon: <HubIcon />, perm: ['sales.listings.view'], requiresStoreEdition: true },
  { key: 'cardnexus-offers', labelKey: 'sales.tabs.cardNexusOffers', keywordsKey: 'nav.keywords.cardNexusOffers', icon: <LocalOfferOutlinedIcon />, perm: ['sales.listings.view'], requiresStoreEdition: true },
  { key: 'cardnexus-financials', labelKey: 'sales.tabs.cardNexusFinancials', keywordsKey: 'nav.keywords.cardNexusFinancials', icon: <PaymentsOutlinedIcon />, perm: ['reports.financials'], requiresStoreEdition: true },
  { key: 'customers', labelKey: 'sales.tabs.customers', keywordsKey: 'nav.keywords.customers', icon: <PeopleAltIcon />, perm: ['sales.customers.view'] },
  {
    key: 'kiosk',
    labelKey: 'sales.tabs.kiosk',
    navLabelKey: 'nav.items.kioskQueue',
    icon: <TabletMacIcon />,
    perm: ['sales.kiosk.view'],
    requiresStoreEdition: true,
  },
  // Copies held for customers who asked for them (flagged when cards come in), and what each customer wants.
  { key: 'holds', labelKey: 'sales.tabs.holds', navLabelKey: 'nav.items.customerHolds', keywordsKey: 'nav.keywords.customerHolds', icon: <BookmarkAddedIcon />, perm: ['sales.holds.view'], requiresStoreEdition: true },
  { key: 'customer-buy-lists', labelKey: 'sales.tabs.customerBuyLists', keywordsKey: 'nav.keywords.customerBuyLists', icon: <ContactPageIcon />, perm: ['sales.holds.view'], requiresStoreEdition: true },
  // eBay's money: funds, payouts and what's still to be paid out (issue #308).
  { key: 'ebay', labelKey: 'sales.tabs.ebay', navLabelKey: 'nav.items.ebayPayouts', keywordsKey: 'nav.keywords.ebayPayouts', icon: <AccountBalanceIcon />, perm: ['reports.read'] },
];

export const PREORDER_SECTIONS: Section[] = [
  { key: 'list', labelKey: 'preorders.tabs.list', icon: <EventAvailableIcon />, requiresStoreEdition: true },
  {
    key: 'products',
    labelKey: 'preorders.tabs.products',
    navLabelKey: 'nav.items.preorderProducts',
    icon: <ViewListIcon />,
    requiresStoreEdition: true,
  },
];

// Buying from suppliers is a store's job: none of it is in OmniCard Personal.
export const PURCHASING_SECTIONS: Section[] = [
  { key: 'orders', labelKey: 'purchasing.tabs.orders', icon: <LocalMallIcon />, perm: PURCHASING_PERMS, requiresStoreEdition: true },
  // A buyer's view: receivers only work through the orders.
  { key: 'low-stock', labelKey: 'purchasing.tabs.lowStock', icon: <TrendingDownIcon />, perm: ['purchasing.view', 'purchasing.manage'], requiresStoreEdition: true },
  { key: 'suppliers', labelKey: 'purchasing.tabs.suppliers', icon: <BusinessIcon />, perm: PURCHASING_PERMS, requiresStoreEdition: true },
];
/** `?tab=` values of the old tabbed page that aren't the new URL segment. */
export const PURCHASING_LEGACY: Record<string, string> = { lowStock: 'low-stock' };

// The store's inventory (issue #314): its products, and receiving a delivery by scanning barcodes.
export const INVENTORY_SECTIONS: Section[] = [
  { key: 'products', labelKey: 'inventory.tabs.products', navLabelKey: 'nav.items.inventory', keywordsKey: 'nav.keywords.inventory', icon: <Inventory2Icon />, perm: ['inventory.view'] },
  { key: 'receive', labelKey: 'inventory.tabs.receive', navLabelKey: 'nav.items.receiveInventory', keywordsKey: 'nav.keywords.receiveInventory', icon: <QrCodeScannerIcon />, perm: ['inventory.create'] },
  // Stock on its way between the store's sites (issue #339), which OmniCard Personal doesn't have.
  { key: 'transfers', labelKey: 'inventory.tabs.transfers', navLabelKey: 'nav.items.transfers', keywordsKey: 'nav.keywords.transfers', icon: <SyncAltIcon />, perm: ['transfers.view'], requiresStoreEdition: true },
];

export const OPEN_PRODUCT_SECTIONS: Section[] = [
  { key: 'open', labelKey: 'inventory.open.tabs.open', navLabelKey: 'nav.items.openProduct', icon: <UnarchiveIcon /> },
  { key: 'history', labelKey: 'inventory.open.tabs.history', navLabelKey: 'nav.items.openingHistory', icon: <HistoryIcon /> },
];

/** Reports take `reports.read`, except those that name their own permission. */
const reportSections = (sections: Section[]): Section[] => sections.map((s) => ({ perm: ['reports.read'], ...s }));

export const REPORT_SECTIONS: Section[] = reportSections([
  { key: 'sales', labelKey: 'reports.tabs.sales', icon: <TrendingUpIcon /> },
  { key: 'departments', labelKey: 'reports.tabs.departments', icon: <CategoryIcon /> },
  { key: 'payments', labelKey: 'reports.tabs.payments', icon: <PaymentsIcon /> },
  // Who bought what: order lines searched by customer or product (brings its own optional dates).
  { key: 'customer-purchases', labelKey: 'reports.tabs.customerPurchases', keywordsKey: 'nav.keywords.customerPurchases', icon: <PersonSearchIcon /> },
  // Register shifts are part of the counter, which OmniCard Personal doesn't have.
  { key: 'shifts', labelKey: 'reports.tabs.shifts', keywordsKey: 'nav.keywords.shifts', icon: <ScheduleIcon />, requiresStoreEdition: true },
  { key: 'aging', labelKey: 'reports.tabs.aging', keywordsKey: 'nav.keywords.aging', icon: <HourglassBottomIcon /> },
  // Pick reports made from Stock aging: opened again by code or barcode to check the moves off.
  { key: 'pick-reports', labelKey: 'reports.tabs.pickReports', keywordsKey: 'nav.keywords.pickReports', icon: <FactCheckIcon /> },
  { key: 'sealed', labelKey: 'reports.tabs.sealed', icon: <Inventory2Icon /> },
  { key: 'write-offs', labelKey: 'reports.tabs.writeOffs', icon: <RedeemIcon />, requiresStoreEdition: true },
  // Stolen, lost and damaged copies over time (write-offs whose reason is shrinkage).
  { key: 'shrinkage', labelKey: 'reports.tabs.shrinkage', keywordsKey: 'nav.keywords.shrinkage', icon: <ReportProblemOutlinedIcon />, requiresStoreEdition: true },
  // For the bookkeeper: what tax is due, and the journal for QuickBooks, Xero or another program.
  { key: 'sales-tax', labelKey: 'reports.tabs.salesTax', keywordsKey: 'nav.keywords.salesTax', icon: <PercentIcon />, perm: ['reports.financials'], requiresStoreEdition: true },
  { key: 'accounting-export', labelKey: 'reports.tabs.accountingExport', keywordsKey: 'nav.keywords.accountingExport', icon: <MenuBookIcon />, perm: ['reports.financials'], requiresStoreEdition: true },
  // Saved read-only SQL queries: everyone with reports.read runs them, reports.sql writes them.
  { key: 'custom', labelKey: 'reports.tabs.custom', icon: <CodeIcon /> },
]);
export const REPORT_LEGACY: Record<string, string> = { writeOffs: 'write-offs' };

// Administration is always reachable (Appearance and Components are everyone's); each section gates itself.
// OmniCard Personal has one user and one site, and no kiosk, intake, counter or customer holds: those sections are
// Server-only.
const SETTINGS = ['settings.view'];
export const SETTINGS_SECTIONS: Section[] = [
  { key: 'sales', labelKey: 'settings.tabs.sales', icon: <SellOutlinedIcon />, perm: SETTINGS },
  { key: 'receipt', labelKey: 'settings.tabs.receipt', icon: <ReceiptLongIcon />, perm: SETTINGS },
  { key: 'scan', labelKey: 'settings.tabs.scan', icon: <DocumentScannerIcon />, perm: SETTINGS },
  { key: 'tag-rules', labelKey: 'settings.tabs.tagRules', icon: <AutoFixHighIcon />, requiresAdmin: true },
  { key: 'pricing', labelKey: 'settings.tabs.pricing', keywordsKey: 'nav.keywords.pricing', icon: <PriceChangeIcon />, perm: ['sales.pricing.manage'] },
  { key: 'labels', labelKey: 'settings.tabs.labels', icon: <LabelIcon />, perm: ['labels.edit', 'labels.print'] },
  { key: 'departments', labelKey: 'settings.tabs.departments', icon: <CategoryIcon />, requiresAdmin: true },
  { key: 'accounting', labelKey: 'settings.tabs.accounting', keywordsKey: 'nav.keywords.accounting', icon: <MenuBookIcon />, perm: ['settings.edit'], requiresStoreEdition: true },
  { key: 'location-types', labelKey: 'settings.tabs.locationTypes', keywordsKey: 'nav.keywords.locationTypes', icon: <AllInboxIcon />, requiresAdmin: true },
  { key: 'customer-holds', labelKey: 'settings.tabs.customerHolds', keywordsKey: 'nav.keywords.customerHolds', icon: <BookmarkAddedIcon />, requiresAdmin: true, requiresStoreEdition: true },
  { key: 'deck-types', labelKey: 'settings.tabs.deckTypes', icon: <StyleIcon />, perm: ['decktypes.view'] },
  { key: 'appearance', labelKey: 'settings.tabs.appearance', keywordsKey: 'nav.keywords.appearance', icon: <PaletteIcon /> },
  { key: 'catalog', labelKey: 'settings.tabs.catalog', keywordsKey: 'nav.keywords.catalog', icon: <CloudSyncIcon />, perm: ['catalog.view'] },
  { key: 'slabs', labelKey: 'settings.tabs.slabs', keywordsKey: 'nav.keywords.slabs', icon: <VerifiedIcon />, perm: SETTINGS },
  { key: 'ebay', labelKey: 'settings.tabs.ebay', icon: <StorefrontIcon />, perm: ['ebay.view'] },
  { key: 'cardnexus', labelKey: 'settings.tabs.cardNexus', keywordsKey: 'nav.keywords.cardNexus', icon: <HubIcon />, perm: SETTINGS, requiresStoreEdition: true },
  { key: 'roles', labelKey: 'settings.tabs.roles', keywordsKey: 'nav.keywords.roles', icon: <BadgeIcon />, requiresAdmin: true, requiresStoreEdition: true },
  { key: 'sites', labelKey: 'settings.tabs.sites', icon: <StoreMallDirectoryIcon />, requiresAdmin: true, requiresStoreEdition: true },
  { key: 'kiosk', labelKey: 'settings.tabs.kiosk', icon: <TabletMacIcon />, requiresAdmin: true, requiresStoreEdition: true },
  { key: 'intake', labelKey: 'settings.tabs.intake', icon: <RequestQuoteIcon />, requiresAdmin: true, requiresStoreEdition: true },
  { key: 'counter', labelKey: 'settings.tabs.counter', icon: <PointOfSaleIcon />, requiresAdmin: true, requiresStoreEdition: true },
  { key: 'rewards', labelKey: 'settings.tabs.rewards', icon: <WorkspacePremiumIcon />, requiresAdmin: true, requiresStoreEdition: true },
  { key: 'events', labelKey: 'settings.tabs.events', keywordsKey: 'nav.keywords.events', icon: <CelebrationIcon />, requiresAdmin: true, requiresStoreEdition: true },
  { key: 'google-calendar', labelKey: 'settings.tabs.googleCalendar', keywordsKey: 'nav.keywords.googleCalendar', icon: <CalendarMonthIcon />, requiresAdmin: true, requiresStoreEdition: true },
  { key: 'users', labelKey: 'settings.tabs.users', keywordsKey: 'nav.keywords.users', icon: <PeopleIcon />, requiresAdmin: true, requiresStoreEdition: true },
  { key: 'audit', labelKey: 'settings.tabs.audit', keywordsKey: 'nav.keywords.audit', icon: <ManageSearchIcon />, perm: ['audit.read'], requiresStoreEdition: true },
  { key: 'backup', labelKey: 'settings.tabs.backup', keywordsKey: 'nav.keywords.backup', icon: <BackupIcon />, personalOnly: true },
  { key: 'transfer', labelKey: 'settings.tabs.moveToServer', icon: <DriveFileMoveIcon />, personalOnly: true },
  {
    key: 'import-personal',
    labelKey: 'settings.tabs.importPersonal',
    icon: <MoveToInboxIcon />,
    requiresAdmin: true,
    requiresStoreEdition: true,
  },
  { key: 'reset', labelKey: 'settings.tabs.reset', icon: <RestartAltIcon />, requiresAdmin: true },
  { key: 'components', labelKey: 'settings.tabs.components', icon: <WidgetsIcon /> },
];

/** One sidebar item per section of the page at `base`; `extra` adds the page's own rule (its route's
 *  permission) where the sections have none of their own. */
function sectionItems(base: string, sections: Section[], extra: (s: Section) => Partial<NavItem> = () => ({})): NavItem[] {
  return sections.map((s) => {
    const { key, navLabelKey, labelKey, ...rule } = s;
    return { ...rule, id: `${base.slice(1)}.${key}`, to: `${base}/${key}`, labelKey: navLabelKey ?? labelKey, ...extra(s) };
  });
}

const COUNTER = ['sales.counter.sell'];
const PREORDERS = ['sales.preorders.view', 'sales.preorders.manage'];

const GROUPS: NavGroup[] = [
  {
    id: 'collection',
    labelKey: 'nav.groups.collection',
    icon: <LibraryBooksIcon />,
    items: [
      { id: 'collection', to: '/collection', labelKey: 'nav.items.cards', keywordsKey: 'nav.keywords.cards', icon: <CollectionsBookmarkIcon />, perm: ['collection.view'], owns: ['/card/'] },
      ...sectionItems('/inventory', INVENTORY_SECTIONS, (s) => (s.key === 'transfers' ? { badge: 'incomingTransfers' } : {})),
      ...sectionItems('/open-product', OPEN_PRODUCT_SECTIONS, () => ({ perm: ['inventory.open'] })),
      {
        id: 'locations',
        to: '/locations',
        labelKey: 'nav.items.locations',
        keywordsKey: 'nav.keywords.locations',
        icon: <GridViewIcon />,
        perm: ['locations.view'],
        owns: ['/location/', '/binder/', '/audit/'],
      },
      // Who moved what where. Admins only, like the page's API.
      { id: 'location-movements', to: '/locations/movements', labelKey: 'nav.items.locationMovements', keywordsKey: 'nav.keywords.locationMovements', icon: <MoveUpIcon />, requiresAdmin: true },
      { id: 'sets', to: '/sets', labelKey: 'nav.items.sets', keywordsKey: 'nav.keywords.sets', icon: <ChecklistIcon />, perm: ['sets.view'] },
      { id: 'lists', to: '/lists', labelKey: 'nav.lists', icon: <FormatListBulletedIcon />, perm: ['lists.view'] },
      { id: 'buy-list', to: '/buy-list', labelKey: 'nav.buyList', icon: <TrackChangesIcon /> },
      // Personal keeps trades: it's here, not under Sales.
      { id: 'trades', to: '/trades', labelKey: 'nav.trades', icon: <SwapHorizIcon />, perm: ['trades.view'] },
    ],
  },
  {
    id: 'scan',
    labelKey: 'nav.groups.scan',
    icon: <DocumentScannerIcon />,
    items: [
      { id: 'scan', to: '/scan', labelKey: 'nav.items.scanner', keywordsKey: 'nav.keywords.scanner', icon: <PhotoCameraIcon />, perm: ['scan.view'], badge: 'scanBatches' },
      { id: 'import', to: '/import', labelKey: 'nav.items.import', keywordsKey: 'nav.keywords.import', icon: <UploadFileIcon />, perm: ['import.run'] },
    ],
  },
  {
    id: 'sales',
    labelKey: 'nav.groups.sales',
    icon: <PointOfSaleIcon />,
    items: [
      { id: 'register', to: '/register', labelKey: 'nav.items.register', keywordsKey: 'nav.keywords.register', icon: <CalculateIcon />, perm: COUNTER, requiresStoreEdition: true },
      { id: 'counter', to: '/counter', labelKey: 'nav.counter', keywordsKey: 'nav.keywords.counter', icon: <ShoppingCartCheckoutIcon />, perm: COUNTER, requiresStoreEdition: true },
      ...sectionItems('/sales', SALES_SECTIONS, (s) =>
        s.key === 'kiosk'
          ? { badge: 'kioskQueue' }
          : s.key === 'holds'
            ? { badge: 'customerHolds' }
            : s.key === 'orders'
              ? { badge: 'ebayToShip' }
              : {},
      ),
      ...sectionItems('/preorders', PREORDER_SECTIONS, () => ({ perm: PREORDERS })),
      { id: 'events', to: '/events', labelKey: 'nav.items.events', keywordsKey: 'nav.keywords.events', icon: <CelebrationIcon />, perm: ['events.view'], requiresStoreEdition: true, owns: ['/events/'] },
      { id: 'ship', to: '/ship', labelKey: 'nav.ship', keywordsKey: 'nav.keywords.ship', icon: <LocalShippingIcon />, perm: ['sales.orders.ship', 'sales.orders.edit'] },
    ],
  },
  {
    id: 'buying',
    labelKey: 'nav.groups.buying',
    icon: <ShoppingBasketIcon />,
    items: [
      { id: 'intake', to: '/intake', labelKey: 'nav.intake', keywordsKey: 'nav.keywords.intake', icon: <RequestQuoteIcon />, perm: ['intake.quote'], requiresStoreEdition: true },
      {
        id: 'intake-history',
        to: '/intake/history',
        labelKey: 'nav.items.intakeHistory',
        icon: <HistoryIcon />,
        perm: ['intake.history'],
        requiresStoreEdition: true,
      },
      ...sectionItems('/purchasing', PURCHASING_SECTIONS),
    ],
  },
  {
    id: 'reports',
    labelKey: 'nav.groups.reports',
    icon: <AssessmentIcon />,
    items: sectionItems('/reports', REPORT_SECTIONS),
  },
  {
    id: 'administration',
    labelKey: 'nav.groups.administration',
    icon: <AdminPanelSettingsIcon />,
    items: sectionItems('/settings', SETTINGS_SECTIONS),
  },
];

export const NAV_TREE: NavTree = {
  pinned: [{ id: 'dashboard', to: '/', labelKey: 'nav.dashboard', keywordsKey: 'nav.keywords.dashboard', icon: <DashboardIcon />, perm: ['dashboard.view'] }],
  groups: GROUPS,
  footer: [{ id: 'help', to: '/help', labelKey: 'nav.help', keywordsKey: 'nav.keywords.help', icon: <HelpOutlineIcon /> }],
};

/** A phone's bottom tab bar: the first four of these the user can reach, then More (the drawer). `prefix`
 *  decides when the tab is lit and whether the user has anything there. */
export const BOTTOM_NAV: { to: string; prefix: string; labelKey: string; icon: ReactNode; badge?: 'scanBatches' | 'kioskQueue' }[] = [
  { to: '/', prefix: '/', labelKey: 'nav.dashboard', icon: <DashboardIcon /> },
  { to: '/scan', prefix: '/scan', labelKey: 'nav.scan', icon: <PhotoCameraIcon />, badge: 'scanBatches' },
  { to: '/intake', prefix: '/intake', labelKey: 'nav.intake', icon: <RequestQuoteIcon /> },
  { to: '/collection', prefix: '/collection', labelKey: 'nav.collection', icon: <CollectionsBookmarkIcon /> },
  { to: '/locations', prefix: '/locations', labelKey: 'nav.locations', icon: <GridViewIcon /> },
  { to: '/sets', prefix: '/sets', labelKey: 'nav.sets', icon: <ChecklistIcon /> },
  { to: '/lists', prefix: '/lists', labelKey: 'nav.lists', icon: <FormatListBulletedIcon /> },
  { to: '/sales', prefix: '/sales', labelKey: 'nav.sales', icon: <PointOfSaleIcon />, badge: 'kioskQueue' },
];
