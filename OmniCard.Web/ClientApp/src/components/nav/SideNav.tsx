import { useEffect, useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import { Link as RouterLink, useLocation, useNavigate } from 'react-router-dom';
import {
  Badge,
  Box,
  Button,
  Collapse,
  Divider,
  IconButton,
  InputAdornment,
  List,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  Menu,
  MenuItem,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import ExpandLessIcon from '@mui/icons-material/ExpandLess';
import ExpandMoreIcon from '@mui/icons-material/ExpandMore';
import ChevronLeftIcon from '@mui/icons-material/ChevronLeft';
import ChevronRightIcon from '@mui/icons-material/ChevronRight';
import SearchIcon from '@mui/icons-material/Search';
import ClearIcon from '@mui/icons-material/Clear';
import { useTranslation } from 'react-i18next';
import {
  activeItem,
  allItems,
  filterTree,
  groupOf,
  isEmptyTree,
  loadExpandedGroups,
  saveExpandedGroups,
  searchTerms,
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
 * The sidebar's contents: a pinned menu search, pinned items, then collapsible groups, then Help (and the rail
 * toggle) at the bottom. `mini` draws the icon-only rail: an item's name is its tooltip, a group's icon opens a
 * menu of its items and a search button stands in for the search box. Which groups are open is remembered in
 * localStorage; the group of the page on screen always opens.
 *
 * While a search is on, the groups it finds are all open and opening/closing one is only for this search:
 * the remembered groups are left alone, so clearing the search puts the menu back as it was.
 */
export function SideNav({
  tree,
  mini,
  badges,
  onNavigate,
  onToggleMini,
  onOpenSearch,
  focusSearch,
}: {
  /** The tree this user sees (`visibleTree`). */
  tree: NavTree;
  mini: boolean;
  badges: NavBadges;
  /** After a page is picked (closes the slide-over drawer). */
  onNavigate?: () => void;
  /** Shows the collapse / expand button when given. */
  onToggleMini?: () => void;
  /** The rail's search button: widen the sidebar (or slide the full one over) and focus its search box. */
  onOpenSearch?: () => void;
  /** Focuses the search box each time this number changes (after `onOpenSearch`). */
  focusSearch?: number;
}) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { pathname } = useLocation();
  const active = activeItem(tree, pathname);
  const activeGroup = groupOf(tree, active?.id);
  const [expanded, setExpanded] = useState<string[]>(loadExpandedGroups);
  const [flyout, setFlyout] = useState<{ group: NavGroup; anchor: HTMLElement } | null>(null);

  const [query, setQuery] = useState('');
  // Groups closed by hand during this search; never remembered.
  const [searchClosed, setSearchClosed] = useState<string[]>([]);
  const searching = !mini && searchTerms(query).length > 0;
  const shown = searching ? filterTree(tree, query, (key) => t(key)) : tree;
  const searchInput = useRef<HTMLInputElement>(null);

  const clearSearch = () => {
    setQuery('');
    setSearchClosed([]);
  };

  // The rail has no search box: a search typed before collapsing would filter nothing visible.
  useEffect(() => {
    if (mini) clearSearch();
  }, [mini]);

  const focusedFor = useRef(focusSearch ?? 0);
  useEffect(() => {
    if (!focusSearch || mini || focusedFor.current === focusSearch) return;
    focusedFor.current = focusSearch;
    // After the drawer has widened / slid in, so the box is there and the drawer's focus trap has settled.
    const timer = window.setTimeout(() => searchInput.current?.focus(), 50);
    return () => window.clearTimeout(timer);
  }, [focusSearch, mini]);

  // Arriving on a page (a link, a bookmark) opens its group, and that is remembered like a click. Not during a
  // search (the remembered groups stay as they were): a page picked from the results opens its group once the
  // search is cleared.
  const openedFor = useRef<string | null>(null);
  useEffect(() => {
    if (searching) return;
    const id = activeGroup?.id ?? null;
    if (openedFor.current === id) return;
    openedFor.current = id;
    if (!id) return;
    setExpanded((open) => {
      if (open.includes(id)) return open;
      const next = [...open, id];
      saveExpandedGroups(next);
      return next;
    });
  }, [activeGroup?.id, searching]); // the group object is rebuilt every render; its id is what matters

  // Keep the page's item in sight when a long group (Administration) pushes it below the fold.
  const scroller = useRef<HTMLElement>(null);
  useEffect(() => {
    const timer = window.setTimeout(
      () => scroller.current?.querySelector('[data-nav-active="true"]')?.scrollIntoView({ block: 'nearest' }),
      350, // after the group's Collapse has opened
    );
    return () => window.clearTimeout(timer);
  }, [active?.id, mini]);

  const toggleGroup = (id: string) => {
    if (searching) {
      setSearchClosed((closed) => (closed.includes(id) ? closed.filter((g) => g !== id) : [...closed, id]));
      return;
    }
    setExpanded((open) => {
      const next = open.includes(id) ? open.filter((g) => g !== id) : [...open, id];
      saveExpandedGroups(next);
      return next;
    });
  };

  const picked = () => {
    setFlyout(null);
    // The slide-over drawer closes on a pick: it opens next time with the whole menu.
    if (onNavigate) clearSearch();
    onNavigate?.();
  };

  const onSearchKey = (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'Escape' && query !== '') {
      e.preventDefault();
      e.stopPropagation(); // clear the search, don't close the slide-over drawer
      clearSearch();
    } else if (e.key === 'Enter' && searching) {
      // Enter opens the first result.
      const first = allItems(shown)[0];
      if (!first) return;
      e.preventDefault();
      navigate(first.to);
      picked();
    } else if (e.key === 'ArrowDown') {
      const first = scroller.current?.querySelector<HTMLElement>('.MuiListItemButton-root');
      if (!first) return;
      e.preventDefault();
      first.focus();
    }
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
    const open = searching ? !searchClosed.includes(group.id) : expanded.includes(group.id);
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

  const searchHeader = mini ? (
    onOpenSearch && (
      <List disablePadding sx={{ pt: 1 }}>
        <Tooltip title={t('nav.search.label')} placement="right">
          <ListItemButton
            onClick={onOpenSearch}
            aria-label={t('nav.search.label')}
            sx={{ minHeight: ROW_HEIGHT, justifyContent: 'center', pl: 2.5 }}
          >
            <ListItemIcon sx={{ minWidth: 0, justifyContent: 'center' }}>
              <SearchIcon />
            </ListItemIcon>
          </ListItemButton>
        </Tooltip>
      </List>
    )
  ) : (
    <Box role="search" sx={{ px: 1.5, pt: 1.5, pb: 0.5 }}>
      <TextField
        size="small"
        fullWidth
        value={query}
        onChange={(e) => {
          setQuery(e.target.value);
          setSearchClosed([]); // a new search opens everything it finds
        }}
        onKeyDown={onSearchKey}
        placeholder={t('nav.search.placeholder')}
        inputRef={searchInput}
        slotProps={{
          htmlInput: { 'aria-label': t('nav.search.label'), enterKeyHint: 'go', autoComplete: 'off', spellCheck: false },
          input: {
            startAdornment: (
              <InputAdornment position="start">
                <SearchIcon fontSize="small" />
              </InputAdornment>
            ),
            endAdornment: query !== '' && (
              <InputAdornment position="end">
                <IconButton
                  size="small"
                  edge="end"
                  aria-label={t('nav.search.clear')}
                  onClick={() => {
                    clearSearch();
                    searchInput.current?.focus();
                  }}
                  // A 44px tap target around the small button.
                  sx={{ '&::after': { content: '""', position: 'absolute', inset: -6 } }}
                >
                  <ClearIcon fontSize="small" />
                </IconButton>
              </InputAdornment>
            ),
          },
        }}
      />
    </Box>
  );

  return (
    <>
      {searchHeader}
      <Box ref={scroller} component="nav" aria-label={t('nav.navigation')} sx={{ flexGrow: 1, overflowY: 'auto', overflowX: 'hidden' }}>
        {searching && isEmptyTree(shown) ? (
          <Box sx={{ px: 2, py: 4, textAlign: 'center' }} role="status">
            <Typography variant="body2" color="text.secondary" gutterBottom>
              {t('nav.search.noMatches')}
            </Typography>
            <Button
              size="small"
              onClick={() => {
                clearSearch();
                searchInput.current?.focus();
              }}
            >
              {t('nav.search.clear')}
            </Button>
          </Box>
        ) : (
          <List>
            {shown.pinned.map((i) => itemRow(i, false))}
            {shown.groups.map(groupBlock)}
          </List>
        )}
      </Box>
      <Divider />
      <List>
        {shown.footer.map((i) => itemRow(i, false))}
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
