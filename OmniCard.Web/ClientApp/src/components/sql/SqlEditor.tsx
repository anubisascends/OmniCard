import { forwardRef, useRef, type KeyboardEvent } from 'react';
import { Box } from '@mui/material';

const LINE_HEIGHT = 20;
const FONT = 'ui-monospace, SFMono-Regular, Consolas, "Liberation Mono", monospace';

/** A plain monospace SQL box with line numbers in a gutter that scrolls with the text. Lines don't wrap, so each
 * number stays beside its line. */
export const SqlEditor = forwardRef<
  HTMLTextAreaElement,
  {
    value: string;
    onChange: (value: string) => void;
    onKeyDown?: (e: KeyboardEvent<HTMLTextAreaElement>) => void;
    readOnly?: boolean;
    minLines?: number;
    maxLines?: number;
    ariaLabel: string;
    placeholder?: string;
  }
>(function SqlEditor({ value, onChange, onKeyDown, readOnly, minLines = 10, maxLines = 24, ariaLabel, placeholder }, ref) {
  const gutterRef = useRef<HTMLDivElement | null>(null);
  const lines = Math.max(1, value.split('\n').length);
  const visible = Math.min(Math.max(lines, minLines), maxLines);
  const height = visible * LINE_HEIGHT + 16;

  return (
    <Box
      sx={{
        display: 'flex',
        border: 1,
        borderColor: 'divider',
        borderRadius: 1,
        overflow: 'hidden',
        bgcolor: readOnly ? 'action.hover' : 'background.paper',
        '&:focus-within': { borderColor: 'primary.main', boxShadow: (theme) => `0 0 0 1px ${theme.palette.primary.main}` },
      }}
    >
      <Box
        ref={gutterRef}
        aria-hidden
        sx={{
          height,
          overflow: 'hidden',
          py: 1,
          px: 1,
          minWidth: 40,
          textAlign: 'right',
          color: 'text.disabled',
          bgcolor: 'action.hover',
          borderRight: 1,
          borderColor: 'divider',
          fontFamily: FONT,
          fontSize: 13,
          lineHeight: `${LINE_HEIGHT}px`,
          userSelect: 'none',
          whiteSpace: 'pre',
        }}
      >
        {Array.from({ length: lines }, (_, i) => i + 1).join('\n')}
      </Box>
      <Box
        component="textarea"
        ref={ref}
        value={value}
        aria-label={ariaLabel}
        placeholder={placeholder}
        readOnly={readOnly}
        spellCheck={false}
        wrap="off"
        onChange={(e) => onChange((e.target as HTMLTextAreaElement).value)}
        onKeyDown={onKeyDown}
        onScroll={(e) => {
          if (gutterRef.current) gutterRef.current.scrollTop = (e.target as HTMLTextAreaElement).scrollTop;
        }}
        sx={{
          flex: 1,
          height,
          resize: 'none',
          border: 0,
          outline: 'none',
          py: 1,
          px: 1.5,
          bgcolor: 'transparent',
          color: 'text.primary',
          fontFamily: FONT,
          fontSize: 13,
          lineHeight: `${LINE_HEIGHT}px`,
          whiteSpace: 'pre',
          overflow: 'auto',
          tabSize: 4,
        }}
      />
    </Box>
  );
});
