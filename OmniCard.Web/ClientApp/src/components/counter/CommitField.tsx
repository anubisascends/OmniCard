import { useEffect, useState } from 'react';
import { InputAdornment, TextField, type TextFieldProps } from '@mui/material';

/**
 * A small number box for cart edits: typing stays local, and the value is sent once, on Enter or when the
 * box loses focus (so each keystroke doesn't call the server). Esc puts the stored value back.
 */
export function CommitField({
  value,
  onCommit,
  money,
  percent,
  min = 0,
  integer,
  width = 90,
  ...rest
}: {
  value: number | null | undefined;
  onCommit: (value: number | null) => void;
  money?: boolean;
  percent?: boolean;
  min?: number;
  integer?: boolean;
  width?: number;
} & Omit<TextFieldProps, 'value' | 'onChange'>) {
  const shown = value == null ? '' : String(value);
  const [text, setText] = useState(shown);
  useEffect(() => setText(shown), [shown]);

  const commit = () => {
    const trimmed = text.trim();
    if (trimmed === shown) return;
    if (trimmed === '') {
      onCommit(null);
      return;
    }
    let n = Number(trimmed);
    if (!Number.isFinite(n)) {
      setText(shown);
      return;
    }
    if (integer) n = Math.round(n);
    n = Math.max(min, n);
    onCommit(n);
  };

  return (
    <TextField
      size="small"
      type="number"
      value={text}
      onChange={(e) => setText(e.target.value)}
      onBlur={commit}
      onKeyDown={(e) => {
        if (e.key === 'Enter') {
          e.preventDefault();
          (e.target as HTMLInputElement).blur();
        } else if (e.key === 'Escape') {
          setText(shown);
        }
      }}
      sx={{ width }}
      slotProps={{
        htmlInput: { min, step: integer ? 1 : 0.01, style: { textAlign: 'right' } },
        input: {
          startAdornment: money ? <InputAdornment position="start">$</InputAdornment> : undefined,
          endAdornment: percent ? <InputAdornment position="end">%</InputAdornment> : undefined,
        },
      }}
      {...rest}
    />
  );
}
