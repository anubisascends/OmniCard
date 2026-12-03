import { useCallback, useEffect, useMemo, useRef, useState, type KeyboardEvent, type SyntheticEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import { List, ListItemButton, ListItemText, Paper, Popper, Typography } from '@mui/material';
import { api } from '../../api/client';
import type { SearchContext } from '../../api/types';
import {
  completeField,
  completeValue,
  fieldForAlias,
  opFor,
  suggestFields,
  suggestValues,
  tokenAt,
  type CaretToken,
} from './completion';
import { fieldLabel } from './queryModel';
import { useValueOptions } from './useValueOptions';

interface Item {
  key: string;
  primary: string;
  secondary?: string;
  apply: () => { text: string; caret: number };
}

/**
 * Autocomplete inside a search box: typing the start of a field name offers the fields (`se` → `set:`),
 * and after `field:` the field's values (sets, tags, locations, a game's own values…). The same field list
 * and value sources as the query builder, for the same box `context`.
 *
 * Keys: ↓/↑ pick a suggestion, Tab (or Enter once one is picked) completes, Esc closes. A plain Enter still
 * runs the box's own action, so typing a name and pressing Enter is unchanged.
 *
 * Wire it up: `inputRef` on the TextField, `onKeyDown` first in the box's own key handler (it returns true
 * when it used the key), `htmlInputProps` merged into the html input's props, and render `popup`.
 */
export function useQueryAutocomplete({
  value,
  onChange,
  game,
  context = 'collection',
  disabled,
}: {
  value: string;
  onChange: (value: string) => void;
  game: string | undefined;
  context?: SearchContext;
  disabled?: boolean;
}) {
  const { t } = useTranslation();
  const inputRef = useRef<HTMLInputElement | HTMLTextAreaElement | null>(null);
  const [caret, setCaret] = useState<number | null>(null);
  const [focused, setFocused] = useState(false);
  const [highlight, setHighlight] = useState(-1);
  // Esc hides the list until the text changes.
  const [dismissedAt, setDismissedAt] = useState<string | null>(null);
  const pendingCaret = useRef<number | null>(null);

  const { data: schema } = useQuery({
    queryKey: ['searchFields', game ?? 'all', context],
    queryFn: () => api.searchFields(game, context),
    staleTime: 5 * 60 * 1000,
    enabled: !disabled,
  });

  const token: CaretToken | null = useMemo(
    () => (focused && caret != null && !disabled ? tokenAt(value, caret) : null),
    [focused, caret, value, disabled],
  );
  const field = token?.stage === 'value' ? fieldForAlias(schema, token.field) : undefined;
  const options = useValueOptions(field, field?.canonical ?? '', game, !!field);

  const items: Item[] = useMemo(() => {
    if (!token || dismissedAt === value) return [];
    if (token.stage === 'field') {
      return suggestFields(schema, token.prefix).map((s) => ({
        key: s.field.canonical,
        primary: `${s.alias}${opFor(s.field)}`,
        secondary: s.field.description || fieldLabel(t, s.field.canonical),
        apply: () => completeField(value, token, s),
      }));
    }
    if (!field) return [];
    return suggestValues(options, token.prefix).map((o) => ({
      key: o.value,
      primary: o.label,
      apply: () => completeValue(value, token, o.value),
    }));
  }, [token, dismissedAt, value, schema, field, options, t]);

  const open = items.length > 0;

  // The list changed: nothing picked until the user arrows into it.
  useEffect(() => setHighlight(-1), [items.length, token?.stage, token?.start]);

  // After a completion, put the caret where the completion ended; any other change (typing, a pasted or
  // applied query), read where the caret now is.
  useEffect(() => {
    const el = inputRef.current;
    if (!el || el.value !== value) return;
    const at = pendingCaret.current;
    if (at != null) {
      pendingCaret.current = null;
      el.setSelectionRange(at, at);
      setCaret(at);
    } else if (el.ownerDocument.activeElement === el) {
      setCaret(el.selectionStart ?? null);
    }
  }, [value]);

  const accept = useCallback(
    (item: Item) => {
      const next = item.apply();
      pendingCaret.current = next.caret;
      onChange(next.text);
      setHighlight(-1);
    },
    [onChange],
  );

  const readCaret = (e: SyntheticEvent<HTMLInputElement | HTMLTextAreaElement>) =>
    setCaret(e.currentTarget.selectionStart ?? null);

  /** The box's key handler calls this first; true = the key was used here. */
  const onKeyDown = (e: KeyboardEvent<HTMLElement>): boolean => {
    if (!open || e.nativeEvent.isComposing) return false;
    switch (e.key) {
      case 'ArrowDown':
      case 'ArrowUp': {
        const delta = e.key === 'ArrowDown' ? 1 : -1;
        // -1 = nothing picked; wraps through it.
        setHighlight((h) => {
          const next = h + delta;
          return next >= items.length ? -1 : next < -1 ? items.length - 1 : next;
        });
        break;
      }
      case 'Tab':
        if (e.shiftKey) return false;
        accept(items[Math.max(highlight, 0)]);
        break;
      case 'Enter':
        if (highlight < 0 || e.ctrlKey || e.metaKey || e.shiftKey) return false;
        accept(items[highlight]);
        break;
      case 'Escape':
        setDismissedAt(value);
        break;
      default:
        return false;
    }
    e.preventDefault();
    e.stopPropagation();
    return true;
  };

  /** Goes on the html input itself (`inputProps` / `slotProps.htmlInput`). */
  const htmlInputProps = {
    onSelect: readCaret,
    onClick: readCaret,
    onFocus: () => setFocused(true),
    onBlur: () => setFocused(false),
    autoComplete: 'off',
  };

  const anchor = inputRef.current?.closest('.MuiInputBase-root') ?? inputRef.current;
  const popup = (
    <Popper
      open={open && !!anchor}
      anchorEl={anchor}
      placement="bottom-start"
      sx={{ zIndex: (th) => th.zIndex.modal + 1 }}
      modifiers={[{ name: 'flip', enabled: true }]}
    >
      <Paper
        elevation={8}
        sx={{ minWidth: 260, maxWidth: 480, mt: 0.5 }}
        // Clicking a suggestion mustn't take focus from the box.
        onMouseDown={(e) => e.preventDefault()}
      >
        <List dense disablePadding role="listbox" sx={{ maxHeight: 320, overflow: 'auto' }}>
          {items.map((item, i) => (
            <ListItemButton
              key={item.key}
              selected={i === highlight}
              role="option"
              aria-selected={i === highlight}
              onClick={() => accept(item)}
            >
              <ListItemText
                primary={item.primary}
                secondary={item.secondary}
                primaryTypographyProps={{ sx: token?.stage === 'field' ? { fontFamily: 'monospace' } : undefined }}
                secondaryTypographyProps={{ noWrap: true }}
              />
            </ListItemButton>
          ))}
        </List>
        <Typography variant="caption" color="text.secondary" sx={{ display: 'block', px: 2, py: 0.5, borderTop: 1, borderColor: 'divider' }}>
          {t('search.autocomplete.hint')}
        </Typography>
      </Paper>
    </Popper>
  );

  return { inputRef, htmlInputProps, onKeyDown, popup, open };
}
