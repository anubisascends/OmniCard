import { useEffect, useRef, useState, type ReactNode } from 'react';
import { Link as RouterLink, useLocation } from 'react-router-dom';
import {
  Badge,
  Box,
  Collapse,
  Divider,
  List,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  Menu,
  MenuItem,
  Tooltip,
} from '@mui/material';
import ExpandLessIcon from '@mui/icons-material/ExpandLess';
import ExpandMoreIcon from '@mui/icons-material/ExpandMore';
import ChevronLeftIcon from '@mui/icons-material/ChevronLeft';
import ChevronRightIcon from '@mui/icons-material/ChevronRight';
import { useTranslation } from 'react-i18next';
import {
  activeItem,
  groupOf,
  loadExpandedGroups,
  saveExpandedGroups,
  type NavBadge,
  type NavGroup,
  type NavItem,
  type NavTree,
} from './navModel';

/** Touch-friendly rows (44px+), in both the full drawer and the rail. */
const ROW_HEIGHT = 44;

export type NavBadges = Record<NavBadge, number>;

function withBadge(icon: ReactNode, count: number) {
  return count > 0 ? (
    <Badge badgeContent={count} color="secondary" max={99}>
      {icon}
    </Badge>
  ) : (
    icon
  );
}

const itemCount = (item: NavItem, badges: NavBadges) => (item.badge ? badges[item.badge] : 0);
const groupCount = (group: NavGroup, badges: NavBadges) => group.items.reduce((n, i) => n + itemCount(i, badges), 0);

/**
 * The sidebar's contents: pinned items, then collapsible groups, then Help (and the rail toggle) at the bottom.
 * `mini` draws the icon-only rail: an item's name is its tooltip and a group's icon opens a menu of its items.
 * Which groups are open is remembered in localStorage; the group of the page on screen always opens.
 */
export function SideNav({
  tree,
  mini,
  badges,
  onNavigate,
  onToggleMini,
}: {
  /** The tree this user sees (`visibleTree`). */
  tree: NavTree;
  mini: boolean;
  badges: NavBadges;
  /** After a page is picked (closes the slide-over drawer). */
  onNavigate?: () => void;
  /** Shows the collapse / expand button when given. */
  onToggleMini?: () => void;
}) {
  const { t } = useTranslation();
  const { pathname } = useLocation();
  const active = activeItem(tree, pathname);
  const activeGroup = groupOf(tree, active?.id);
  const [expanded, setExpanded] = useState<string[]>(loadExpandedGroups);
  const [flyout, setFlyout] = useState<{ group: NavGroup; anchor: HTMLElement } | null>(null);

  // Arriving on a page (a link, a bookmark) opens its group, and that is remembered like a click.
  useEffect(() => {
    if (!activeGroup) return;
    setExpanded((open) => {
      if (open.includes(activeGroup.id)) return open;
      const next = [...open, activeGroup.id];
      saveExpandedGroups(next);
      return next;
    });
  }, [activeGroup?.id]); // the group object is rebuilt every render; its id is what matters

  // Keep the page's item in sight when a long group (Administration) pushes it below the fold.
  const scroller = useRef<HTMLElement>(null);
  useEffect(() => {
    const timer = window.setTimeout(
      () => scroller.current?.querySelector('[data-nav-active="true"]')?.scrollIntoView({ block: 'nearest' }),
      350, // after the group's Collapse has opened
    );
    return () => window.clearTimeout(timer);
  }, [active?.id, mini]);

  const toggleGroup = (id: string) =>
    setExpanded((open) => {
      const next = open.includes(id) ? open.filter((g) => g !== id) : [...open, id];
      saveExpandedGroups(next);
      return next;
    });

  const picked = () => {
    setFlyout(null);
    onNavigate?.();
  };

  const itemRow = (item: NavItem, nested: boolean) => {
    const label = t(item.labelKey);
    const row = (
      <ListItemButton
        key={item.id}
        component={RouterLink}
        to={item.to}
        selected={active?.id === item.id}
        data-nav-active={active?.id === item.id}
        onClick={picked}
        aria-label={mini ? label : undefined}
        sx={{
          minHeight: ROW_HEIGHT,
          pl: mini ? 2.5 : nested ? 3.5 : 2,
          justifyContent: mini ? 'center' : 'flex-start',
        }}
      >
        <ListItemIcon sx={{ minWidth: mini ? 0 : 40, justifyContent: 'center' }}>
          {withBadge(item.icon, itemCount(item, badges))}
        </ListItemIcon>
        {!mini && <ListItemText primary={label} slotProps={{ primary: { variant: nested ? 'body2' : 'body1' } }} />}
      </ListItemButton>
    );
    return mini ? (
      <Tooltip key={item.id} title={label} placement="right">
        {row}
      </Tooltip>
    ) : (
      row
    );
  };

  const groupBlock = (group: NavGroup) => {
    const label = t(group.labelKey);
    const open = expanded.includes(group.id);
    const holdsActive = activeGroup?.id === group.id;
    const count = groupCount(group, badges);

    if (mini) {
      return (
        <Tooltip key={group.id} title={label} placement="right">
          <ListItemButton
            selected={holdsActive}
            aria-label={label}
            aria-haspopup="menu"
            aria-expanded={flyout?.group.id === group.id}
            onClick={(e) => setFlyout({ group, anchor: e.currentTarget })}
            sx={{ minHeight: ROW_HEIGHT, justifyContent: 'center', pl: 2.5 }}
          >
            <ListItemIcon sx={{ minWidth: 0, justifyContent: 'center' }}>{withBadge(group.icon, count)}</ListItemIcon>
          </ListItemButton>
        </Tooltip>
      );
    }

    const panelId = `nav-group-${group.id}`;
    return (
      <Box key={group.id}>
        <ListItemButton
          onClick={() => toggleGroup(group.id)}
          aria-expanded={open}
          aria-controls={panelId}
          sx={{ minHeight: ROW_HEIGHT }}
        >
          {/* A closed group still shows what's waiting inside it. */}
          <ListItemIcon sx={{ minWidth: 40, color: holdsActive ? 'primary.main' : undefined }}>
            {withBadge(group.icon, open ? 0 : count)}
          </ListItemIcon>
          <ListItemText
            primary={label}
            slotProps={{ primary: { fontWeight: holdsActive ? 600 : 500, variant: 'body2', color: 'text.secondary' } }}
          />
          {open ? <ExpandLessIcon fontSize="small" /> : <ExpandMoreIcon fontSize="small" />}
        </ListItemButton>
        <Collapse in={open} timeout="auto" unmountOnExit id={panelId}>
          <List disablePadding>{group.items.map((i) => itemRow(i, true))}</List>
        </Collapse>
      </Box>
    );
  };

  return (
    <>
      <Box ref={scroller} component="nav" aria-label={t('nav.navigation')} sx={{ flexGrow: 1, overflowY: 'auto', overflowX: 'hidden' }}>
        <List>
          {tree.pinned.map((i) => itemRow(i, false))}
          {tree.groups.map(groupBlock)}
        </List>
      </Box>
      <Divider />
      <List>
        {tree.footer.map((i) => itemRow(i, false))}
        {onToggleMini && (
          <Tooltip title={mini ? t('nav.expandSidebar') : ''} placement="right">
            <ListItemButton
              onClick={onToggleMini}
              aria-label={mini ? t('nav.expandSidebar') : t('nav.collapseSidebar')}
              sx={{ minHeight: ROW_HEIGHT, justifyContent: mini ? 'center' : 'flex-start', pl: mini ? 2.5 : 2 }}
            >
              <ListItemIcon sx={{ minWidth: mini ? 0 : 40, justifyContent: 'center' }}>
                {mini ? <ChevronRightIcon /> : <ChevronLeftIcon />}
              </ListItemIcon>
              {!mini && <ListItemText primary={t('nav.collapseSidebar')} />}
            </ListItemButton>
          </Tooltip>
        )}
      </List>

      {/* The rail's way into a group: its items in a menu beside the icon. */}
      <Menu
        anchorEl={flyout?.anchor}
        open={!!flyout}
        onClose={() => setFlyout(null)}
        anchorOrigin={{ vertical: 'top', horizontal: 'right' }}
        transformOrigin={{ vertical: 'top', horizontal: 'left' }}
        slotProps={{ paper: { sx: { maxHeight: '80vh' } } }}
      >
        {flyout && (
          <MenuItem disabled sx={{ opacity: '1 !important', typography: 'overline', minHeight: 32 }}>
            {t(flyout.group.labelKey)}
          </MenuItem>
        )}
        {flyout?.group.items.map((item) => (
          <MenuItem
            key={item.id}
            component={RouterLink}
            to={item.to}
            selected={active?.id === item.id}
            onClick={picked}
            sx={{ minHeight: ROW_HEIGHT }}
          >
            <ListItemIcon>{withBadge(item.icon, itemCount(item, badges))}</ListItemIcon>
            <ListItemText>{t(item.labelKey)}</ListItemText>
          </MenuItem>
        ))}
      </Menu>
    </>
  );
}
