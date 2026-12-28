import { useEffect, useRef, useState } from 'react';
import { Box, Button, Chip, IconButton, Stack, Typography } from '@mui/material';
import { keyframes } from '@mui/system';
import AddIcon from '@mui/icons-material/Add';
import RemoveIcon from '@mui/icons-material/Remove';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import { useTranslation } from 'react-i18next';
import type { CounterCartDto, CounterLineDto, CounterLineUpdateRequest } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { languageName } from '../../lib/languageName';
import type { CounterRights } from '../counter/CounterCart';
import { whereKept } from '../counter/CounterStockSearch';
import { KeypadDialog, touchSx } from './TouchKeypad';

const flash = keyframes`
  from { background-color: rgba(76, 175, 80, 0.35); }
  to { background-color: transparent; }
`;

/** Which line just went in or grew (a scan, an ad-hoc item): it flashes and scrolls into view. `n` changes each time. */
export interface TicketHighlight {
  lineId: number;
  n: number;
}

type Editing = { line: CounterLineDto; field: 'quantity' | 'price' | 'discount' } | null;

/**
 * The register's ticket: each line large enough to work with a finger. − / + change the quantity (stock lines up
 * to the copies free to sell), tapping the quantity, price or discount opens a keypad, and Remove sits apart on the
 * right so it isn't hit by mistake. Every change goes to the server, which answers with the recalculated cart.
 */
export function RegisterTicket({
  cart,
  rights,
  busy,
  highlight,
  onLine,
  onRemove,
}: {
  cart: CounterCartDto;
  rights: CounterRights;
  busy: boolean;
  highlight: TicketHighlight | null;
  onLine: (lineId: number, change: CounterLineUpdateRequest) => void;
  onRemove: (lineId: number) => void;
}) {
  const { t } = useTranslation();
  const [editing, setEditing] = useState<Editing>(null);

  if (cart.lines.length === 0)
    return (
      <Typography color="text.secondary" sx={{ py: 6, textAlign: 'center' }}>
        {t('register.ticket.empty')}
      </Typography>
    );

  return (
    <>
      <Stack spacing={1}>
        {cart.lines.map((line) => (
          <TicketLine
            key={line.id}
            line={line}
            rights={rights}
            busy={busy}
            highlight={highlight?.lineId === line.id ? highlight.n : null}
            onLine={onLine}
            onRemove={onRemove}
            onEdit={(field) => setEditing({ line, field })}
          />
        ))}
      </Stack>
      <KeypadDialog
        open={editing != null}
        title={
          editing
            ? t(`register.ticket.edit.${editing.field}`, { name: editing.line.name })
            : ''
        }
        mode={editing?.field === 'quantity' ? 'integer' : 'money'}
        value={
          editing?.field === 'quantity'
            ? editing.line.quantity
            : editing?.field === 'price'
              ? editing.line.unitPrice
              : (editing?.line.discount ?? 0)
        }
        min={editing?.field === 'quantity' ? 1 : undefined}
        max={editing?.field === 'quantity' && !editing.line.adHoc ? editing.line.available : undefined}
        allowZero={editing?.field === 'discount' || (editing?.field === 'price' && !editing.line.adHoc)}
        onClose={() => setEditing(null)}
        onSubmit={(value) => {
          if (!editing) return;
          const { line, field } = editing;
          setEditing(null);
          if (field === 'quantity') onLine(line.id, { quantity: value });
          else if (field === 'price') onLine(line.id, { unitPrice: value });
          else onLine(line.id, { discount: value });
        }}
      />
    </>
  );
}

function TicketLine({
  line,
  rights,
  busy,
  highlight,
  onLine,
  onRemove,
  onEdit,
}: {
  line: CounterLineDto;
  rights: CounterRights;
  busy: boolean;
  highlight: number | null;
  onLine: (lineId: number, change: CounterLineUpdateRequest) => void;
  onRemove: (lineId: number) => void;
  onEdit: (field: 'quantity' | 'price' | 'discount') => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (highlight != null) ref.current?.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
  }, [highlight]);

  const giftCard = line.category === 'GiftCard';
  const adHoc = !!line.adHoc;
  // Anyone may price an ad-hoc item or a copy with no price yet; changing a set price needs the permission.
  const canPrice = giftCard || (adHoc && !line.eventEntry) || rights.canPrice || !!line.unpriced;
  // Stock lines stop at the copies free to sell (`available` counts this line's own copies).
  const canMore = !giftCard && (adHoc || line.quantity < line.available);
  const details = giftCard
    ? [line.giftCardCode]
    : adHoc
      ? [t(line.eventEntry ? 'events.entry' : 'register.ticket.adHoc')]
      : [
          line.set,
          line.condition,
          line.language && line.language !== 'en' ? languageName(t, line.language) : null,
          line.foilType ?? (line.isFoil ? t('counter.cart.foil') : null),
          line.category !== 'Single' ? t(`inventory.categories.${line.category}`, { defaultValue: line.category }) : null,
          line.department,
        ];
  const where = giftCard || adHoc ? '' : whereKept(t, line);
  const big = { minHeight: 48, minWidth: 48, ...touchSx };

  return (
    <Box
      ref={ref}
      key={highlight ?? 'line'}
      sx={{
        p: 1.25,
        border: 1,
        borderColor: 'divider',
        borderRadius: 1,
        ...(highlight != null ? { animation: `${flash} 1.6s ease-out` } : null),
      }}
    >
      <Stack direction="row" spacing={1} alignItems="flex-start">
        <Box sx={{ flexGrow: 1, minWidth: 0 }}>
          <Typography fontWeight={600} sx={{ fontSize: '1.05rem' }}>
            {line.name}
            {line.isFoil ? ' ✦' : ''}
          </Typography>
          <Typography variant="body2" color="text.secondary">
            {details.filter(Boolean).join(' · ')}
          </Typography>
          {where && (
            <Typography variant="caption" color="text.secondary" component="div">
              {where}
            </Typography>
          )}
        </Box>
        <Box sx={{ textAlign: 'right' }}>
          <Typography fontWeight={600} sx={{ fontSize: '1.15rem', whiteSpace: 'nowrap' }}>
            {fmt.money(line.net)}
          </Typography>
          {line.quantity > 1 && (
            <Typography variant="caption" color="text.secondary" sx={{ whiteSpace: 'nowrap' }}>
              {t('register.ticket.each', { quantity: fmt.number(line.quantity), price: fmt.money(line.unitPrice) })}
            </Typography>
          )}
        </Box>
      </Stack>

      <Stack direction="row" spacing={1} alignItems="center" sx={{ mt: 1 }} flexWrap="wrap" useFlexGap>
        {!giftCard && !line.eventEntry && (
          <Stack direction="row" alignItems="center" sx={{ border: 1, borderColor: 'divider', borderRadius: 1 }}>
            <IconButton
              aria-label={t('register.ticket.less')}
              disabled={busy || line.quantity <= 1}
              onClick={() => onLine(line.id, { quantity: line.quantity - 1 })}
              sx={big}
            >
              <RemoveIcon />
            </IconButton>
            <Button
              aria-label={t('register.ticket.quantity')}
              disabled={busy}
              onClick={() => onEdit('quantity')}
              sx={{ ...big, fontSize: '1.15rem', fontWeight: 600, color: 'text.primary' }}
            >
              {fmt.number(line.quantity)}
            </Button>
            <IconButton
              aria-label={t('register.ticket.more')}
              disabled={busy || !canMore}
              onClick={() => onLine(line.id, { quantity: line.quantity + 1 })}
              sx={big}
            >
              <AddIcon />
            </IconButton>
          </Stack>
        )}
        <Button variant="outlined" disabled={busy || !canPrice} onClick={() => onEdit('price')} sx={big}>
          {t('register.ticket.price', { price: fmt.money(line.unitPrice) })}
        </Button>
        {!giftCard && (
          <Button variant="outlined" disabled={busy || !rights.canDiscount} onClick={() => onEdit('discount')} sx={big}>
            {line.discount > 0
              ? t('register.ticket.discountAmount', { amount: fmt.money(line.discount) })
              : t('register.ticket.discount')}
          </Button>
        )}
        {!giftCard && (
          <Button
            variant={line.taxable ? 'outlined' : 'contained'}
            color={line.taxable ? 'primary' : 'warning'}
            // Taking the tax off is a discount; putting it back isn't.
            disabled={busy || (line.taxable && !rights.canDiscount)}
            onClick={() => onLine(line.id, { taxable: !line.taxable })}
            sx={big}
          >
            {line.taxable ? t('register.ticket.tax') : t('register.ticket.noTax')}
          </Button>
        )}
        {line.priceOverridden && <Chip size="small" variant="outlined" label={t('counter.cart.priceChanged')} />}
        {/* Remove stays apart, on the far right, away from the quantity and price buttons. */}
        <Box sx={{ flexGrow: 1, minWidth: 16 }} />
        <Button
          color="error"
          variant="outlined"
          startIcon={<DeleteOutlineIcon />}
          disabled={busy}
          onClick={() => onRemove(line.id)}
          sx={big}
        >
          {t('register.ticket.remove')}
        </Button>
      </Stack>
    </Box>
  );
}
