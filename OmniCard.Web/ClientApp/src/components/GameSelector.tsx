import {
  useEffect,
  useId,
  useMemo,
  useRef,
  useState,
  type KeyboardEvent,
  type PointerEvent as ReactPointerEvent,
  type ReactNode,
} from 'react';
import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import {
  Box,
  IconButton,
  InputAdornment,
  ListSubheader,
  Popover,
  TextField,
  Tooltip,
  Typography,
  type SxProps,
  type Theme,
} from '@mui/material';
import ArrowDropDownIcon from '@mui/icons-material/ArrowDropDown';
import ClearIcon from '@mui/icons-material/Clear';
import SearchIcon from '@mui/icons-material/Search';
import StarIcon from '@mui/icons-material/Star';
import StarBorderIcon from '@mui/icons-material/StarBorder';
import { api } from '../api/client';
import { useCanHover } from '../lib/responsive';
import { useUserPreference } from '../lib/userPreferences';
import {
  MIN_MENU_SIZE,
  VIEWPORT_MARGIN,
  clampSize,
  cleanFavorites,
  gameSections,
  matchesText,
  readSavedSize,
  saveSize,
  toggleFavorite,
  type GameChoice,
  type MenuSize,
} from '../lib/gameSelector';

/** A choice shown above the games, such as "All Games", "Any game" or "Keep each location's game". */
export interface GameSelectorOption {
  value: string;
  label: string;
  /** Drawn in italics, like the "no game" choices elsewhere. */
  italic?: boolean;
}

export interface GameSelectorProps {
  /** A game id, or the value of one of {@link options}. */
  value: string;
  onChange: (value: string) => void;
  /** Choices pinned above the games (e.g. All Games). */
  options?: GameSelectorOption[];
  /** The games to offer. Defaults to every supported game. */
  games?: GameChoice[];
  /** Heading over the games when the user has no favorites (e.g. "Only this game"). */
  gamesHeader?: string;
  label?: ReactNode;
  /** Names the field when it has no visible label (the top bar). */
  ariaLabel?: string;
  size?: 'small' | 'medium';
  sx?: SxProps<Theme>;
  fullWidth?: boolean;
  disabled?: boolean;
  required?: boolean;
  error?: boolean;
  helperText?: ReactNode;
}

const DEFAULT_WIDTH = 300;
const DEFAULT_HEIGHT = 420;
/** How far one arrow key press on the resize handle moves it. */
const KEY_STEP = 16;

type Row = { value: string; label: string; italic?: boolean; game?: GameChoice };

const viewport = (): MenuSize => ({ width: window.innerWidth, height: window.innerHeight });

/**
 * The game picker used everywhere a single game is chosen. Its menu lists the games A–Z, the user's favorites
 * (★, saved for the user on the server, so they follow them between devices) first; a search box pinned at the top
 * narrows it (by name, id or short name like "MTG"); and it can be resized from its corner, the size being
 * remembered in this browser for every game selector.
 */
export function GameSelector({
  value,
  onChange,
  options = [],
  games: gamesProp,
  gamesHeader,
  label,
  ariaLabel,
  size,
  sx,
  fullWidth,
  disabled,
  required,
  error,
  helperText,
}: GameSelectorProps) {
  const { t, i18n } = useTranslation();
  const touch = !useCanHover();
  const listId = useId();
  // The supported games don't change while the app runs.
  const gamesQuery = useQuery({ queryKey: ['games'], queryFn: api.games, staleTime: Infinity });
  const games = gamesProp ?? gamesQuery.data ?? [];

  const [pref, setPref] = useUserPreference<{ favorites: string[] }>('gameSelector', { favorites: [] });
  // Dropped games are cleaned out once the full list is known (a caller's own list may be a subset).
  const favorites = useMemo(() => cleanFavorites(pref.favorites, gamesQuery.data), [pref.favorites, gamesQuery.data]);

  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const [query, setQuery] = useState('');
  const [active, setActive] = useState(0);
  // The menu's size while open: a fixed size once one was saved or the user drags the corner, else only a width.
  const [menuSize, setMenuSize] = useState<{ width: number; height?: number } | null>(null);
  const fieldRef = useRef<HTMLDivElement>(null);
  const searchRef = useRef<HTMLInputElement>(null);
  const paperRef = useRef<HTMLDivElement>(null);
  const drag = useRef<{ x: number; y: number; rect: DOMRect } | null>(null);
  // A field nearer the window's right edge (the top bar's) opens its menu right-aligned, growing to the left from a
  // bottom-left handle; otherwise it's left-aligned with the handle bottom-right. Either way the menu grows into room.
  const [alignRight, setAlignRight] = useState(false);
  const open = !!anchor;

  const shownOptions = options.filter((o) => matchesText(o.label, query));
  const sections = gameSections(games, favorites, query, i18n.language);
  const rows: Row[] = [
    ...shownOptions,
    ...sections.favorites.map((g) => ({ value: g.id, label: g.displayName, game: g })),
    ...sections.others.map((g) => ({ value: g.id, label: g.displayName, game: g })),
  ];
  const othersHeader = sections.favorites.length ? t('common.gameSelector.otherGames') : gamesHeader;

  const display =
    options.find((o) => o.value === value)?.label ??
    games.find((g) => g.id === value)?.displayName ??
    gamesQuery.data?.find((g) => g.id === value)?.displayName ??
    value;

  const openMenu = (initialQuery = '') => {
    if (disabled || !fieldRef.current) return;
    // Hang the menu under the box itself, not under its helper text.
    const field = fieldRef.current.querySelector<HTMLElement>('.MuiInputBase-root') ?? fieldRef.current;
    const saved = readSavedSize();
    const width = Math.max(field.offsetWidth, DEFAULT_WIDTH);
    const r = field.getBoundingClientRect();
    setAlignRight(window.innerWidth - r.left < r.right);
    setMenuSize(saved ? clampSize(saved, viewport()) : { width: clampSize({ width, height: DEFAULT_HEIGHT }, viewport()).width });
    setQuery(initialQuery);
    setAnchor(field);
  };

  const close = () => {
    setAnchor(null);
    setQuery('');
    drag.current = null;
  };

  const pick = (row: Row) => {
    if (row.value !== value) onChange(row.value);
    close();
  };

  const toggle = (id: string) => setPref({ favorites: toggleFavorite(favorites, id) });

  // Highlight the current choice when the menu opens (or the search is cleared), else the best match.
  const rowKey = rows.map((r) => r.value).join('|');
  useEffect(() => {
    if (!open) return;
    const current = query ? -1 : rows.findIndex((r) => r.value === value);
    setActive(Math.max(0, current));
  }, [open, query, rowKey]);

  useEffect(() => {
    if (!open) return;
    document.getElementById(`${listId}-${active}`)?.scrollIntoView({ block: 'nearest' });
  }, [open, active, listId]);

  const onFieldKeyDown = (e: KeyboardEvent<HTMLDivElement>) => {
    if (disabled || open) return;
    if (['ArrowDown', 'ArrowUp', 'Enter', ' ', 'F4'].includes(e.key)) {
      e.preventDefault();
      openMenu();
    } else if (e.key.length === 1 && !e.ctrlKey && !e.metaKey && !e.altKey) {
      // Typing on the field starts a search with that letter.
      e.preventDefault();
      openMenu(e.key);
    }
  };

  const onSearchKeyDown = (e: KeyboardEvent<HTMLInputElement>) => {
    // Never let a key reach a menu's type-ahead or a dialog's shortcut keys.
    e.stopPropagation();
    switch (e.key) {
      case 'ArrowDown':
        e.preventDefault();
        setActive((a) => Math.min(a + 1, rows.length - 1));
        break;
      case 'ArrowUp':
        e.preventDefault();
        setActive((a) => Math.max(a - 1, 0));
        break;
      case 'PageDown':
        e.preventDefault();
        setActive((a) => Math.min(a + 8, rows.length - 1));
        break;
      case 'PageUp':
        e.preventDefault();
        setActive((a) => Math.max(a - 8, 0));
        break;
      case 'Enter':
        e.preventDefault();
        if (rows[active]) pick(rows[active]);
        break;
      case 'Escape':
        e.preventDefault();
        if (query) setQuery('');
        else close();
        break;
    }
  };

  // ---- Resizing from the corner ----

  /** A size for the menu now at `rect`, kept between the smallest menu and the window's edges on the side it grows. */
  const resizeTo = (width: number, height: number, rect: DOMRect) => {
    const roomW = alignRight ? rect.right - VIEWPORT_MARGIN : window.innerWidth - rect.left - VIEWPORT_MARGIN;
    const roomH = window.innerHeight - rect.top - VIEWPORT_MARGIN;
    const fit = (v: number, min: number, room: number) => Math.round(Math.min(Math.max(v, min), Math.max(min, room)));
    const next = { width: fit(width, MIN_MENU_SIZE.width, roomW), height: fit(height, MIN_MENU_SIZE.height, roomH) };
    setMenuSize(next);
    return next;
  };

  /** The size a drag to (x, y) asks for: the handle's corner follows the pointer. */
  const dragged = (d: NonNullable<typeof drag.current>, x: number, y: number) =>
    resizeTo(d.rect.width + (alignRight ? d.x - x : x - d.x), d.rect.height + y - d.y, d.rect);

  const onResizeStart = (e: ReactPointerEvent<HTMLDivElement>) => {
    const paper = paperRef.current;
    if (!paper || e.button !== 0) return;
    e.preventDefault();
    e.stopPropagation();
    e.currentTarget.setPointerCapture(e.pointerId);
    drag.current = { x: e.clientX, y: e.clientY, rect: paper.getBoundingClientRect() };
  };

  const onResizeMove = (e: ReactPointerEvent<HTMLDivElement>) => {
    if (drag.current) dragged(drag.current, e.clientX, e.clientY);
  };

  const onResizeEnd = (e: ReactPointerEvent<HTMLDivElement>) => {
    const d = drag.current;
    if (!d) return;
    drag.current = null;
    e.currentTarget.releasePointerCapture?.(e.pointerId);
    saveSize(dragged(d, e.clientX, e.clientY));
  };

  /** Arrow keys on the focused handle move it like a drag would. */
  const onResizeKeyDown = (e: KeyboardEvent<HTMLDivElement>) => {
    const paper = paperRef.current;
    const step = { ArrowRight: [KEY_STEP, 0], ArrowLeft: [-KEY_STEP, 0], ArrowDown: [0, KEY_STEP], ArrowUp: [0, -KEY_STEP] }[e.key];
    if (!paper || !step) return;
    e.preventDefault();
    e.stopPropagation();
    const r = paper.getBoundingClientRect();
    saveSize(resizeTo(r.width + (alignRight ? -step[0] : step[0]), r.height + step[1], r));
  };

  /** Double-click the corner: back to the default size (and forget the saved one). */
  const resetSize = () => {
    saveSize(null);
    const width = Math.max(anchor?.offsetWidth ?? 0, DEFAULT_WIDTH);
    setMenuSize({ width: clampSize({ width, height: DEFAULT_HEIGHT }, viewport()).width });
  };

  // ---- Drawing ----

  const rowHeight = touch ? 48 : 36;
  const header = (text: string) => (
    <ListSubheader component="li" role="presentation" sx={{ lineHeight: '32px', bgcolor: 'background.paper' }}>
      {text}
    </ListSubheader>
  );
  const renderRow = (row: Row, index: number) => {
    const selected = row.value === value;
    const fav = row.game ? favorites.includes(row.game.id) : false;
    return (
      <Box
        component="li"
        key={`${row.game ? 'g' : 'o'}:${row.value}`}
        id={`${listId}-${index}`}
        role="option"
        aria-selected={selected}
        onClick={() => pick(row)}
        onMouseMove={() => index !== active && setActive(index)}
        sx={{
          display: 'flex',
          alignItems: 'center',
          minHeight: rowHeight,
          pl: 2,
          pr: row.game ? 0.5 : 2,
          cursor: 'pointer',
          userSelect: 'none',
          touchAction: 'manipulation',
          bgcolor: selected ? 'action.selected' : index === active ? 'action.hover' : undefined,
          fontWeight: selected ? 500 : undefined,
        }}
      >
        <Typography
          variant="body2"
          sx={{ flex: 1, minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap', fontWeight: 'inherit' }}
          fontStyle={row.italic ? 'italic' : undefined}
          title={row.label}
        >
          {row.label}
        </Typography>
        {row.game && (
          <IconButton
            size="small"
            tabIndex={-1}
            aria-label={t(fav ? 'common.gameSelector.removeFavorite' : 'common.gameSelector.addFavorite', { name: row.label })}
            aria-pressed={fav}
            // Starring never picks the game or closes the menu, and the search box keeps the focus.
            onMouseDown={(e) => e.preventDefault()}
            onClick={(e) => {
              e.stopPropagation();
              toggle(row.value);
            }}
            onKeyDown={(e) => e.stopPropagation()}
            sx={{ width: touch ? 44 : 32, height: touch ? 44 : 32, color: fav ? 'warning.main' : 'action.active' }}
          >
            {fav ? <StarIcon fontSize="small" /> : <StarBorderIcon fontSize="small" />}
          </IconButton>
        )}
      </Box>
    );
  };

  let index = 0;
  const optionRows = shownOptions.map((o) => renderRow(o, index++));
  const favoriteRows = sections.favorites.map((g) => renderRow({ value: g.id, label: g.displayName, game: g }, index++));
  const otherRows = sections.others.map((g) => renderRow({ value: g.id, label: g.displayName, game: g }, index++));

  return (
    <>
      <TextField
        ref={fieldRef}
        value={display}
        label={label}
        size={size}
        fullWidth={fullWidth}
        disabled={disabled}
        required={required}
        error={error}
        helperText={helperText}
        onClick={() => !open && openMenu()}
        onKeyDown={onFieldKeyDown}
        sx={[{ '& .MuiInputBase-root, & input': { cursor: disabled ? undefined : 'pointer' } }, ...(Array.isArray(sx) ? sx : [sx])]}
        slotProps={{
          input: {
            endAdornment: (
              <InputAdornment position="end" sx={{ color: 'inherit', mr: -0.75, pointerEvents: 'none' }}>
                <ArrowDropDownIcon sx={{ transform: open ? 'rotate(180deg)' : undefined, opacity: disabled ? 0.4 : 0.7 }} />
              </InputAdornment>
            ),
          },
          htmlInput: {
            readOnly: true,
            role: 'combobox',
            'aria-haspopup': 'listbox',
            'aria-expanded': open,
            'aria-controls': open ? listId : undefined,
            'aria-label': ariaLabel,
            style: { caretColor: 'transparent', textOverflow: 'ellipsis' },
          },
          // The field always shows a choice's name once a game list is known, so the label sits above it.
          inputLabel: display ? { shrink: true } : undefined,
        }}
      />
      <Popover
        open={open}
        anchorEl={anchor}
        onClose={close}
        anchorOrigin={{ vertical: 'bottom', horizontal: alignRight ? 'right' : 'left' }}
        transformOrigin={{ vertical: 'top', horizontal: alignRight ? 'right' : 'left' }}
        slotProps={{
          paper: {
            ref: paperRef,
            sx: {
              width: menuSize?.width ?? DEFAULT_WIDTH,
              height: menuSize?.height,
              maxHeight: menuSize?.height ? undefined : `min(${DEFAULT_HEIGHT}px, calc(100% - ${2 * VIEWPORT_MARGIN}px))`,
              display: 'flex',
              flexDirection: 'column',
              overflow: 'hidden',
              position: 'relative',
            },
          },
        }}
      >
        <Box
          // Keys stay inside the menu (a parent dialog's shortcuts never see them); Escape closes it.
          onKeyDown={(e) => {
            e.stopPropagation();
            if (e.key === 'Escape') {
              e.preventDefault();
              close();
            }
          }}
          sx={{ display: 'flex', flexDirection: 'column', minHeight: 0, flex: '1 1 auto' }}
        >
          <Box sx={{ p: 1, borderBottom: 1, borderColor: 'divider', flex: '0 0 auto' }}>
            <TextField
              inputRef={searchRef}
              size="small"
              fullWidth
              autoFocus={!touch}
              value={query}
              placeholder={t('common.gameSelector.search')}
              onChange={(e) => setQuery(e.target.value)}
              onKeyDown={onSearchKeyDown}
              slotProps={{
                htmlInput: {
                  'aria-label': t('common.gameSelector.search'),
                  'aria-controls': listId,
                  'aria-activedescendant': rows[active] ? `${listId}-${active}` : undefined,
                  autoComplete: 'off',
                  spellCheck: false,
                },
                input: {
                  startAdornment: (
                    <InputAdornment position="start">
                      <SearchIcon fontSize="small" />
                    </InputAdornment>
                  ),
                  endAdornment: query ? (
                    <InputAdornment position="end">
                      <IconButton
                        size="small"
                        edge="end"
                        aria-label={t('common.gameSelector.clear')}
                        onMouseDown={(e) => e.preventDefault()}
                        onClick={() => {
                          setQuery('');
                          searchRef.current?.focus();
                        }}
                        sx={touch ? { width: 44, height: 44 } : undefined}
                      >
                        <ClearIcon fontSize="small" />
                      </IconButton>
                    </InputAdornment>
                  ) : undefined,
                },
              }}
            />
          </Box>
          <Box
            component="ul"
            id={listId}
            role="listbox"
            aria-label={typeof label === 'string' ? label : (ariaLabel ?? t('common.labels.game'))}
            sx={{ listStyle: 'none', m: 0, p: 0, pb: 2.5, flex: '1 1 auto', minHeight: 0, overflowY: 'auto' }}
          >
            {optionRows}
            {favoriteRows.length > 0 && header(t('common.gameSelector.favorites'))}
            {favoriteRows}
            {otherRows.length > 0 && othersHeader && header(othersHeader)}
            {otherRows}
            {rows.length === 0 && (
              <Typography component="li" variant="body2" color="text.secondary" sx={{ px: 2, py: 1.5 }}>
                {t('common.gameSelector.noMatches')}
              </Typography>
            )}
          </Box>
        </Box>
        <Tooltip title={t('common.gameSelector.resize')} placement={alignRight ? 'right' : 'left'} enterDelay={600}>
          <Box
            role="separator"
            tabIndex={0}
            aria-label={t('common.gameSelector.resize')}
            onPointerDown={onResizeStart}
            onPointerMove={onResizeMove}
            onPointerUp={onResizeEnd}
            onPointerCancel={onResizeEnd}
            onDoubleClick={resetSize}
            onKeyDown={onResizeKeyDown}
            sx={{
              position: 'absolute',
              bottom: 0,
              ...(alignRight ? { left: 0 } : { right: 0 }),
              width: touch ? 32 : 18,
              height: touch ? 32 : 18,
              cursor: alignRight ? 'nesw-resize' : 'nwse-resize',
              touchAction: 'none',
              color: 'text.disabled',
              '&:hover, &:focus-visible': { color: 'text.secondary' },
              // Three short diagonal strokes in the corner.
              backgroundImage: `linear-gradient(${alignRight ? 225 : 135}deg, transparent 0 55%, currentColor 55% 60%, transparent 60% 70%, currentColor 70% 75%, transparent 75% 85%, currentColor 85% 90%, transparent 90%)`,
            }}
          />
        </Tooltip>
      </Popover>
    </>
  );
}
