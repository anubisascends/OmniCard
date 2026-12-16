import { useEffect, useState } from 'react';
import { Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, Paper, Stack, Typography } from '@mui/material';
import BackspaceOutlinedIcon from '@mui/icons-material/BackspaceOutlined';
import { useTranslation } from 'react-i18next';
import { useFormatters } from '../../i18n/format';

/** Touch styling every register control shares: big enough to hit, no double-tap zoom, no text selection. */
export const touchSx = {
  touchAction: 'manipulation',
  userSelect: 'none',
  WebkitUserSelect: 'none',
  WebkitTapHighlightColor: 'transparent',
} as const;

/** What the keypad types: money and percentages fill from the right (1, 2, 5 → 1.25), counts are whole numbers. */
export type KeypadMode = 'money' | 'percent' | 'integer';

/** The number typed so far, as the keypad keeps it: hundredths for money/percent, the count itself for integers. */
export const toUnits = (value: number, mode: KeypadMode) => (mode === 'integer' ? Math.round(value) : Math.round(value * 100));
export const fromUnits = (units: number, mode: KeypadMode) => (mode === 'integer' ? units : units / 100);

/** One key press applied to the typed units (`maxDigits` keeps a stray long press from typing a huge number). */
export function pressKey(units: number, key: string, maxDigits: number): number {
  if (key === 'back') return Math.floor(units / 10);
  if (key === 'clear') return 0;
  const next = Number(`${units === 0 ? '' : units}${key}`);
  return String(next).length > maxDigits ? units : next;
}

/** The keys, top to bottom like a calculator; money adds a 00 key. */
function keysFor(mode: KeypadMode): string[] {
  return ['7', '8', '9', '4', '5', '6', '1', '2', '3', mode === 'integer' ? 'clear' : '00', '0', 'back'];
}

/**
 * An on-screen number pad for the register: large keys, no double-tap zoom. Controlled by `units` (hundredths of
 * money/percent, or a whole count); `onChange` gets the new units after each key.
 */
export function TouchKeypad({
  units,
  onChange,
  mode = 'money',
  maxDigits = 7,
  disabled,
}: {
  units: number;
  onChange: (units: number) => void;
  mode?: KeypadMode;
  maxDigits?: number;
  disabled?: boolean;
}) {
  const { t } = useTranslation();
  return (
    <Box sx={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 1, ...touchSx }}>
      {keysFor(mode).map((key) => (
        <Button
          key={key}
          variant="outlined"
          disabled={disabled}
          onClick={() => onChange(pressKey(units, key, maxDigits))}
          aria-label={key === 'back' ? t('register.keypad.backspace') : key === 'clear' ? t('register.keypad.clear') : key}
          color={key === 'back' || key === 'clear' ? 'inherit' : 'primary'}
          sx={{ minHeight: 56, fontSize: '1.4rem', fontWeight: 600, ...touchSx }}
        >
          {key === 'back' ? <BackspaceOutlinedIcon /> : key === 'clear' ? 'C' : key}
        </Button>
      ))}
    </Box>
  );
}

/** The typed number as it will be used (money, a percentage or a count). */
export function KeypadDisplay({ units, mode, label }: { units: number; mode: KeypadMode; label?: string }) {
  const fmt = useFormatters();
  const value = fromUnits(units, mode);
  return (
    <Paper variant="outlined" sx={{ px: 2, py: 1, textAlign: 'right', ...touchSx }}>
      {label && (
        <Typography variant="caption" color="text.secondary" component="div" sx={{ textAlign: 'left' }}>
          {label}
        </Typography>
      )}
      <Typography variant="h4" component="div" fontWeight={600} sx={{ fontVariantNumeric: 'tabular-nums' }}>
        {mode === 'money' ? fmt.money(value) : mode === 'percent' ? fmt.percent(value / 100) : fmt.number(value)}
      </Typography>
    </Paper>
  );
}

/**
 * A keypad in a dialog, for changing one number (a line's price, quantity or discount, the sale's discount).
 * The physical keyboard works too: digits, Backspace, Escape, Enter.
 */
export function KeypadDialog({
  open,
  title,
  mode,
  value,
  min,
  max,
  allowZero,
  extraAction,
  onClose,
  onSubmit,
}: {
  open: boolean;
  title: string;
  mode: KeypadMode;
  value: number;
  /** The smallest value Done takes (default: more than 0, or 0 with `allowZero`). */
  min?: number;
  max?: number;
  allowZero?: boolean;
  /** An extra button left of Done (e.g. "No discount"). */
  extraAction?: { label: string; onClick: () => void };
  onClose: () => void;
  onSubmit: (value: number) => void;
}) {
  const { t } = useTranslation();
  const [units, setUnits] = useState(() => toUnits(value, mode));
  // Each time it opens it starts from the current value.
  useEffect(() => {
    if (open) setUnits(toUnits(value, mode));
  }, [open, value, mode]);

  const typed = fromUnits(units, mode);
  const tooSmall = min != null ? typed < min : allowZero ? typed < 0 : typed <= 0;
  const tooBig = max != null && typed > max;
  const valid = !tooSmall && !tooBig;
  const maxDigits = mode === 'integer' ? 4 : 8;

  const submit = () => {
    if (valid) onSubmit(typed);
  };

  return (
    <Dialog
      open={open}
      onClose={onClose}
      fullWidth
      maxWidth="xs"
      onKeyDown={(e) => {
        if (/^\d$/.test(e.key)) setUnits((u) => pressKey(u, e.key, maxDigits));
        else if (e.key === 'Backspace') setUnits((u) => pressKey(u, 'back', maxDigits));
        else if (e.key === 'Enter') {
          e.preventDefault();
          submit();
        } else return;
        e.stopPropagation();
      }}
    >
      <DialogTitle>{title}</DialogTitle>
      <DialogContent>
        <Stack spacing={1.5} sx={{ pt: 0.5 }}>
          <KeypadDisplay units={units} mode={mode} />
          <TouchKeypad units={units} onChange={setUnits} mode={mode} maxDigits={maxDigits} />
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2, gap: 1, ...touchSx }}>
        {extraAction && (
          <Button onClick={extraAction.onClick} sx={{ minHeight: 48, mr: 'auto' }}>
            {extraAction.label}
          </Button>
        )}
        <Button onClick={onClose} sx={{ minHeight: 48 }}>
          {t('common.actions.cancel')}
        </Button>
        <Button variant="contained" disabled={!valid} onClick={submit} sx={{ minHeight: 48, minWidth: 110 }}>
          {t('register.keypad.done')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
