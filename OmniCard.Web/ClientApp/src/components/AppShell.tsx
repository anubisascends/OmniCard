import { useCallback, useEffect, useState, type ReactNode } from 'react';
import { Link as RouterLink, useLocation, useNavigate } from 'react-router-dom';
import {
  Alert,
  AppBar,
  Badge,
  BottomNavigation,
  BottomNavigationAction,
  Box,
  Button,
  Paper,
  Divider,
  Drawer,
  IconButton,
  ListItemIcon,
  ListItemText,
  Menu,
  MenuItem,
  Toolbar,
  Typography,
  useMediaQuery,
  useTheme,
} from '@mui/material';
import MenuIcon from '@mui/icons-material/Menu';
import MoreHorizIcon from '@mui/icons-material/MoreHoriz';
import AccountCircleIcon from '@mui/icons-material/AccountCircle';
import LogoutIcon from '@mui/icons-material/Logout';
import AdminPanelSettingsIcon from '@mui/icons-material/AdminPanelSettings';
import ManageAccountsIcon from '@mui/icons-material/ManageAccounts';
import LockIcon from '@mui/icons-material/Lock';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import { useGame } from '../context/GameContext';
import { useSite } from '../context/SiteContext';
import { usePermissions } from '../context/usePermissions';
import { useEdition } from '../context/useEdition';
import { SelectField } from './SelectField';
import { GameSelector } from './GameSelector';
import { NotificationBell } from './notifications/NotificationBell';
import { SideNav } from './nav/SideNav';
import { BOTTOM_NAV, NAV_TREE } from './nav/navConfig';
import {
  activeItem,
  allItems,
  loadMiniMode,
  PIN_SESSION_PATHS,
  saveMiniMode,
  startsWithPath,
  visibleTree,
  type NavBadge,
} from './nav/navModel';
import { useNavGate } from './nav/useSectionRoute';
import { ApprovalProvider } from './staff/ManagerApproval';
import { useIdleLock } from './staff/useIdleLock';
import { CustomerHoldAlert } from './customerHolds/CustomerHoldAlert';

const DRAWER_WIDTH = 240;
/** The icon-only rail (desktop when collapsed; always on a tablet). */
const RAIL_WIDTH = 64;
const BOTTOM_NAV_HEIGHT = 56;

/** The top bar's pickers (site, game): white text and outline on the coloured bar. */
const topBarSelectSx = {
  '& .MuiInputBase-root, & .MuiAutocomplete-popupIndicator, & .MuiInputAdornment-root': { color: 'inherit' },
  '& .MuiOutlinedInput-root': {
    '& .MuiOutlinedInput-notchedOutline': { borderColor: 'rgba(255,255,255,0.5)' },
    '&:hover .MuiOutlinedInput-notchedOutline': { borderColor: 'rgba(255,255,255,0.8)' },
    '&.Mui-focused .MuiOutlinedInput-notchedOutline': { borderColor: '#fff' },
  },
} as const;

export function AppShell({ children }: { children: ReactNode }) {
  const { t } = useTranslation();
  const location = useLocation();
  const { game, setGame } = useGame();
  const { siteId, setSiteId, sites, multiSite } = useSite();
  const qc = useQueryClient();
  const authQuery = useQuery({ queryKey: ['auth-status'], queryFn: api.authStatus });
  const { canAny, isAdmin } = usePermissions();
  const { isPersonal } = useEdition();
  const theme = useTheme();
  const isDesktop = useMediaQuery(theme.breakpoints.up('md'));
  const isPhone = useMediaQuery(theme.breakpoints.down('sm'));
  const [mobileOpen, setMobileOpen] = useState(false);
  const [accountAnchor, setAccountAnchor] = useState<null | HTMLElement>(null);

  const logout = useMutation({
    mutationFn: () => api.logout(),
    onSuccess: (status) => {
      setAccountAnchor(null);
      qc.setQueryData(['auth-status'], status);
    },
  });

  const username = authQuery.data?.username;
  const register = authQuery.data?.register ?? null;
  const pinSession = !!authQuery.data?.pinSession;
  const signedIn = !!authQuery.data?.authenticated;
  const navigate = useNavigate();

  // A register signs whoever is at it out (back to the PIN pad) after its idle minutes.
  const signOut = logout.mutate; // stable across renders, so the idle timer isn't restarted by them
  const lock = useCallback(() => signOut(), [signOut]);
  useIdleLock(register?.idleLockMinutes ?? 0, !!register && signedIn, lock);

  // A PIN sign-in reaches only the counter: anything else leads back to it.
  useEffect(() => {
    if (pinSession && !PIN_SESSION_PATHS.some((p) => location.pathname.startsWith(p))) navigate('/counter', { replace: true });
  }, [pinSession, location.pathname, navigate]);

  // Re-check permissions when navigating so an admin's change to this user (applied server-side
  // immediately) is reflected in the nav/UI within a click, without a reload.
  useEffect(() => {
    qc.invalidateQueries({ queryKey: ['auth-status'] });
  }, [location.pathname, qc]);

  const gate = useNavGate();
  const tree = visibleTree(NAV_TREE, gate);
  const items = allItems(tree);
  const [mini, setMini] = useState(loadMiniMode);
  const toggleMini = () =>
    setMini((m) => {
      saveMiniMode(!m);
      return !m;
    });
  // The rail's search button: widen the sidebar (a tablet slides the full one over) and focus its search box.
  const [searchRequest, setSearchRequest] = useState(0);
  const openSearch = () => {
    if (railOnly) setMobileOpen(true);
    else if (mini) {
      setMini(false);
      saveMiniMode(false);
    }
    setSearchRequest((n) => n + 1);
  };

  // Background scan batches nobody has opened yet (watched scan folders) — the Scan item's badge.
  const batchCount = useQuery({
    queryKey: ['scan-batches-count'],
    queryFn: api.scanBatchCount,
    enabled: canAny('scan.view') && !pinSession,
    refetchInterval: 20_000,
    refetchIntervalInBackground: false,
  });
  // Kiosk pick lists customers sent to the counter that nobody has started picking — the Sales item's badge.
  const kioskCount = useQuery({
    queryKey: ['kiosk-queue-count', siteId ?? null],
    queryFn: () => api.kioskQueueCount(siteId),
    enabled: canAny('sales.kiosk.view') && !pinSession,
    refetchInterval: 20_000,
    refetchIntervalInBackground: false,
  });
  // Copies flagged for customers but not confirmed yet, and holds past their time — the Customer holds item's badge.
  const holdCount = useQuery({
    queryKey: ['customer-hold-count', siteId ?? null],
    queryFn: () => api.customerHoldCount(siteId),
    enabled: canAny('sales.holds.view') && !pinSession,
    refetchInterval: 30_000,
    refetchIntervalInBackground: false,
  });
  // eBay and CardNexus orders waiting to be shipped here — the Orders item's badge.
  const ebayToShip = useQuery({
    queryKey: ['ebay-to-ship', siteId ?? null],
    queryFn: () => api.ebayToShip(siteId),
    enabled: canAny('sales.orders.view') && !pinSession,
    refetchInterval: 60_000,
    refetchIntervalInBackground: false,
  });
  // Transfers from other sites on their way here — the Transfers item's badge.
  const incomingTransfers = useQuery({
    queryKey: ['transfers-incoming', siteId ?? null],
    queryFn: () => api.incomingTransferCount(siteId),
    enabled: canAny('transfers.view') && !pinSession,
    refetchInterval: 60_000,
    refetchIntervalInBackground: false,
  });
  const badges = {
    scanBatches: batchCount.data?.unclaimed ?? 0,
    kioskQueue: kioskCount.data?.queued ?? 0,
    customerHolds: (holdCount.data?.pending ?? 0) + (holdCount.data?.expired ?? 0),
    ebayToShip: ebayToShip.data?.count ?? 0,
    incomingTransfers: incomingTransfers.data ?? 0,
  };

  const withBadge = (icon: ReactNode, badge?: NavBadge) =>
    badge ? (
      <Badge badgeContent={badges[badge]} color="secondary" max={99}>
        {icon}
      </Badge>
    ) : (
      icon
    );

  // A tab shows when the user can reach something under it; it's lit for the page on screen (detail pages
  // count for the item that owns them: a binder lights Locations).
  const bottomNav = BOTTOM_NAV.filter((b) => items.some((i) => startsWithPath(i.to, b.prefix))).slice(0, 4);
  const activeTo = activeItem(tree, location.pathname)?.to;
  const bottomValue = bottomNav.find((b) => activeTo && startsWithPath(activeTo, b.prefix))?.to ?? 'more';

  // Desktop: the full drawer or, collapsed, the icon rail. Tablet: the rail, whose expand button (like the
  // top bar's menu button) slides the full drawer over the page. Phone: the bottom tabs, More slides it over.
  const railOnly = !isDesktop && !isPhone;
  const permanentMini = railOnly || mini;
  const permanentWidth = permanentMini ? RAIL_WIDTH : DRAWER_WIDTH;
  const closeMobile = () => setMobileOpen(false);

  return (
    <Box sx={{ display: 'flex' }}>
      {/* Above the permanent sidebar (desktop drawer, tablet rail); on a phone, under drawers (card editor,
          menu) like any page. */}
      <AppBar position="fixed" sx={{ zIndex: (t) => (isPhone ? t.zIndex.appBar : t.zIndex.drawer + 1) }}>
        <Toolbar variant="dense">
          {!isDesktop && !isPhone && (
            <IconButton
              color="inherit"
              edge="start"
              aria-label={t('nav.openNavigation')}
              onClick={() => setMobileOpen((v) => !v)}
              sx={{ mr: 1 }}
            >
              <MenuIcon />
            </IconButton>
          )}
          <Typography variant="h6" sx={{ flexGrow: 1 }}>
            {t('common.app.name')}
          </Typography>
          {/* The app-wide site filter: only once there's more than one site to choose from. */}
          {multiSite && (
            <SelectField
              size="small"
              value={siteId ?? '__all__'}
              onChange={(e) => setSiteId(e.target.value === '__all__' ? undefined : Number(e.target.value))}
              slotProps={{ htmlInput: { 'aria-label': t('locations.sites.label') } }}
              sx={{ ...topBarSelectSx, width: { xs: 120, sm: 180 }, mr: 1 }}
            >
              <MenuItem value="__all__">{t('locations.sites.all')}</MenuItem>
              {sites.map((s) => (
                <MenuItem key={s.id} value={s.id}>
                  {s.name}
                </MenuItem>
              ))}
            </SelectField>
          )}
          <GameSelector
            size="small"
            value={game ?? '__all__'}
            onChange={(v) => setGame(v === '__all__' ? undefined : v)}
            options={[{ value: '__all__', label: t('nav.allGames') }]}
            ariaLabel={t('common.labels.game')}
            sx={{ ...topBarSelectSx, width: { xs: 150, sm: 220 } }}
          />

          <NotificationBell enabled={!pinSession && (signedIn || isPersonal)} />

          {/* On a register: hand the counter to the next cashier. */}
          {register && signedIn && (
            <Button
              color="inherit"
              startIcon={<LockIcon />}
              onClick={lock}
              disabled={logout.isPending}
              sx={{ ml: 1, whiteSpace: 'nowrap' }}
            >
              {isPhone ? null : pinSession && username ? t('staff.lock.lockAs', { name: username }) : t('staff.lock.lock')}
            </Button>
          )}
          {/* Personal has one user and no sign-in: no account menu. */}
          {!isPersonal && (
            <>
              <IconButton
                color="inherit"
                aria-label={t('nav.account')}
                onClick={(e) => setAccountAnchor(e.currentTarget)}
                sx={{ ml: 0.5 }}
              >
                <AccountCircleIcon />
              </IconButton>
              <Menu
                anchorEl={accountAnchor}
                open={Boolean(accountAnchor)}
                onClose={() => setAccountAnchor(null)}
              >
                {username && (
                  <MenuItem disabled sx={{ opacity: '1 !important' }}>
                    <Typography variant="body2" color="text.secondary">
                      {t('nav.signedInAs')} <strong>{username}</strong>
                    </Typography>
                  </MenuItem>
                )}
                {username && <Divider />}
                {!pinSession && (
                  <MenuItem component={RouterLink} to="/account" onClick={() => setAccountAnchor(null)}>
                    <ListItemIcon>
                      <ManageAccountsIcon fontSize="small" />
                    </ListItemIcon>
                    <ListItemText>{t('nav.myAccount')}</ListItemText>
                  </MenuItem>
                )}
                {isAdmin && !pinSession && (
                  <MenuItem
                    component={RouterLink}
                    to="/settings/users"
                    onClick={() => setAccountAnchor(null)}
                  >
                    <ListItemIcon>
                      <AdminPanelSettingsIcon fontSize="small" />
                    </ListItemIcon>
                    <ListItemText>{t('nav.manageUsers')}</ListItemText>
                  </MenuItem>
                )}
                <MenuItem disabled={logout.isPending} onClick={() => logout.mutate()}>
                  <ListItemIcon>
                    <LogoutIcon fontSize="small" />
                  </ListItemIcon>
                  <ListItemText>{t('nav.signOut')}</ListItemText>
                </MenuItem>
              </Menu>
            </>
          )}
        </Toolbar>
      </AppBar>

      {!isPhone && (
        <Drawer
          variant="permanent"
          sx={{
            width: permanentWidth,
            flexShrink: 0,
            transition: (th) => th.transitions.create('width', { duration: th.transitions.duration.shorter }),
            [`& .MuiDrawer-paper`]: {
              width: permanentWidth,
              boxSizing: 'border-box',
              overflowX: 'hidden',
              transition: (th) => th.transitions.create('width', { duration: th.transitions.duration.shorter }),
            },
          }}
        >
          <Toolbar variant="dense" />
          <SideNav
            tree={tree}
            mini={permanentMini}
            badges={badges}
            onToggleMini={railOnly ? () => setMobileOpen(true) : toggleMini}
            onOpenSearch={openSearch}
            focusSearch={searchRequest}
          />
        </Drawer>
      )}
      {!isDesktop && (
        <Drawer
          variant="temporary"
          open={mobileOpen}
          onClose={closeMobile}
          ModalProps={{ keepMounted: true }}
          sx={{
            [`& .MuiDrawer-paper`]: { width: DRAWER_WIDTH, boxSizing: 'border-box', pb: 'env(safe-area-inset-bottom)' },
          }}
        >
          <SideNav tree={tree} mini={false} badges={badges} onNavigate={closeMobile} focusSearch={searchRequest} />
        </Drawer>
      )}

      <Box
        component="main"
        sx={{
          flexGrow: 1,
          p: { xs: 1.5, sm: 3 },
          // Room for the bottom tab bar (and the phone's home indicator under it).
          pb: { xs: `calc(${BOTTOM_NAV_HEIGHT + 16}px + env(safe-area-inset-bottom))`, sm: 3 },
          minHeight: '100vh',
          width: 0,
        }}
      >
        <Toolbar variant="dense" />
        {pinSession && (
          <Alert severity="info" sx={{ mb: 2 }}>
            {t('staff.pinSession.banner')}
          </Alert>
        )}
        <ApprovalProvider>{children}</ApprovalProvider>
        {!pinSession && <CustomerHoldAlert />}
      </Box>

      {isPhone && (
        <Paper
          elevation={8}
          square
          sx={{
            position: 'fixed',
            left: 0,
            right: 0,
            bottom: 0,
            zIndex: (t) => t.zIndex.appBar,
            pb: 'env(safe-area-inset-bottom)',
          }}
        >
          <BottomNavigation value={bottomValue} showLabels sx={{ height: BOTTOM_NAV_HEIGHT }}>
            {bottomNav.map((item) => (
              <BottomNavigationAction
                key={item.to}
                value={item.to}
                component={RouterLink}
                to={item.to}
                label={t(item.labelKey)}
                icon={withBadge(item.icon, item.badge)}
                sx={{ minWidth: 0, px: 0.5 }}
              />
            ))}
            <BottomNavigationAction
              value="more"
              label={t('nav.more')}
              icon={<MoreHorizIcon />}
              onClick={() => setMobileOpen(true)}
              sx={{ minWidth: 0, px: 0.5 }}
            />
          </BottomNavigation>
        </Paper>
      )}
    </Box>
  );
}
