import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { IconButton, Tooltip } from '@mui/material';
import AccountTreeOutlinedIcon from '@mui/icons-material/AccountTreeOutlined';
import type { SearchContext } from '../../api/types';
import { QueryBuilderDialog } from './QueryBuilderDialog';
import type { PreviewScope } from './QueryPreview';

/**
 * The button beside a search/filter box that opens the query builder on the box's text. Apply only
 * writes the built text into the box (`onApply`); the box's own Enter / button still runs it.
 */
export function QueryBuilderButton({
  value,
  onApply,
  game,
  context = 'collection',
  disabled,
  edge,
  previewScope,
}: {
  value: string;
  onApply: (query: string) => void;
  /** The game whose fields are offered; undefined = All Games (shared fields only). */
  game: string | undefined;
  context?: SearchContext;
  disabled?: boolean;
  edge?: 'start' | 'end' | false;
  /** Narrows the live preview (e.g. to the page's location). */
  previewScope?: PreviewScope;
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  return (
    <>
      <Tooltip title={t('search.builder.open')}>
        <span>
          <IconButton
            size="small"
            edge={edge}
            disabled={disabled}
            aria-label={t('search.builder.open')}
            onClick={() => setOpen(true)}
          >
            <AccountTreeOutlinedIcon fontSize="small" />
          </IconButton>
        </span>
      </Tooltip>
      {open && (
        <QueryBuilderDialog
          open
          initialQuery={value}
          game={game || undefined}
          context={context}
          previewScope={previewScope}
          onApply={onApply}
          onClose={() => setOpen(false)}
        />
      )}
    </>
  );
}
