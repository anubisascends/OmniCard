import { useCallback, useMemo, useState, type MouseEvent, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Button, IconButton, Menu, MenuItem, Tooltip, type ButtonProps } from '@mui/material';
import OpenInNewIcon from '@mui/icons-material/OpenInNew';
import { tcgPlayerHref, type TcgCardRef } from '../lib/tcgplayer';

const LINK_PROPS = { target: '_blank', rel: 'noopener noreferrer' } as const;

/** "View on TCGplayer" button for a card-details view; opens the card on TCGplayer in a new tab. With
 * `iconOnly` it is a small icon button with the label as its tooltip. Renders nothing without a card. */
export function TcgPlayerButton({
  card,
  iconOnly,
  size = 'small',
  variant = 'outlined',
  sx,
}: {
  card: TcgCardRef | null | undefined;
  iconOnly?: boolean;
  size?: ButtonProps['size'];
  variant?: ButtonProps['variant'];
  sx?: ButtonProps['sx'];
}) {
  const { t } = useTranslation();
  const href = tcgPlayerHref(card);
  if (!href) return null;
  const label = t('common.actions.viewOnTcgplayer');
  if (iconOnly)
    return (
      <Tooltip title={label}>
        <IconButton size={size} href={href} {...LINK_PROPS} aria-label={label} sx={sx} onClick={(e) => e.stopPropagation()}>
          <OpenInNewIcon fontSize="inherit" />
        </IconButton>
      </Tooltip>
    );
  return (
    <Button size={size} variant={variant} endIcon={<OpenInNewIcon />} href={href} {...LINK_PROPS} sx={sx}>
      {label}
    </Button>
  );
}

/** "View on TCGplayer" item for a card's menu: a link that opens a new tab, then `onClick` (close the menu). */
export function TcgPlayerMenuItem({ card, onClick }: { card: TcgCardRef | null | undefined; onClick?: () => void }) {
  const { t } = useTranslation();
  const href = tcgPlayerHref(card);
  if (!href) return null;
  return (
    <MenuItem component="a" href={href} {...LINK_PROPS} onClick={onClick}>
      <OpenInNewIcon fontSize="small" sx={{ mr: 1 }} />
      {t('common.actions.viewOnTcgplayer')}
    </MenuItem>
  );
}

export type CardMenuState<T> = { x: number; y: number; card: T } | null;
export type CardMenu<T> = {
  state: CardMenuState<T>;
  open: (e: MouseEvent<HTMLElement>, card: T) => void;
  close: () => void;
};

/**
 * Right-click menu for a card in any list. `const cardMenu = useCardMenu<Row>();`, put
 * `onContextMenu={(e) => cardMenu.open(e, row)}` on each card and render
 * `<CardContextMenu menu={cardMenu}>{(card, close) => [<MenuItem key=…/>, …]}</CardContextMenu>` once (an
 * array, not a Fragment: MUI menus don't take Fragments); the menu always ends with View on TCGplayer. The menu key / Shift+F10 opens it at the focused card.
 */
export function useCardMenu<T extends TcgCardRef>(): CardMenu<T> {
  const [state, setState] = useState<CardMenuState<T>>(null);
  const open = useCallback((e: MouseEvent<HTMLElement>, card: T) => {
    e.preventDefault();
    e.stopPropagation();
    // A keyboard-opened context menu has no pointer position: anchor it at the element instead.
    if (e.clientX === 0 && e.clientY === 0) {
      const r = e.currentTarget.getBoundingClientRect();
      setState({ x: r.left + 8, y: r.bottom, card });
    } else {
      setState({ x: e.clientX, y: e.clientY, card });
    }
  }, []);
  const close = useCallback(() => setState(null), []);
  return useMemo(() => ({ state, open, close }), [state, open, close]);
}

export function CardContextMenu<T extends TcgCardRef>({
  menu,
  children,
}: {
  menu: CardMenu<T>;
  /** Items shown above View on TCGplayer; `close` closes the menu. */
  children?: (card: T, close: () => void) => ReactNode;
}) {
  const { state, close } = menu;
  return (
    <Menu
      open={state != null}
      onClose={close}
      anchorReference="anchorPosition"
      anchorPosition={state ? { top: state.y, left: state.x } : undefined}
      // Right-clicking the backdrop shouldn't open the browser's menu over ours.
      onContextMenu={(e) => {
        e.preventDefault();
        close();
      }}
    >
      {state && children?.(state.card, close)}
      {state && <TcgPlayerMenuItem card={state.card} onClick={close} />}
    </Menu>
  );
}
