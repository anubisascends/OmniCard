import { useMemo, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  FormControlLabel,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import CheckIcon from '@mui/icons-material/Check';
import ContactMailIcon from '@mui/icons-material/ContactMail';
import ContentCopyIcon from '@mui/icons-material/ContentCopy';
import EmailIcon from '@mui/icons-material/Email';
import MoreTimeIcon from '@mui/icons-material/MoreTime';
import ShoppingCartCheckoutIcon from '@mui/icons-material/ShoppingCartCheckout';
import UndoIcon from '@mui/icons-material/Undo';
import { api } from '../../api/client';
import type { CustomerHoldActionResultDto, CustomerHoldDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useFormatters } from '../../i18n/format';
import { contactMessage, earliestExpiry, mailtoLink } from '../../lib/customerHolds';
import { printingText, useHoldAction } from './holdBits';

type Action = 'confirm' | 'contact' | 'extend' | 'fulfill' | 'release';

/** A `datetime-local` value (the browser's local time) as an ISO time; '' → null. */
export function fromLocalInput(value: string): string | null {
  if (!value) return null;
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? null : d.toISOString();
}

/** An ISO time as a `datetime-local` value in the browser's local time. */
export function toLocalInput(iso: string | null | undefined): string {
  if (!iso) return '';
  const d = new Date(iso);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

/**
 * The buttons that act on a set of holds (one customer's, or the ones ticked): Confirm hold, Contact, Extend,
 * Fulfill, Release. Each opens its own small dialog. Buttons that don't apply to any of the holds are hidden;
 * nothing shows without `sales.holds.manage` or when none of the holds can be changed at their site.
 */
export function HoldActions({
  holds,
  size = 'small',
  onDone,
}: {
  holds: CustomerHoldDto[];
  size?: 'small' | 'medium';
  onDone?: (result: CustomerHoldActionResultDto, action: Action) => void;
}) {
  const { t } = useTranslation();
  const { can } = usePermissions();
  const [open, setOpen] = useState<Action | null>(null);
  const writable = holds.filter((h) => h.canWrite && h.active);
  if (!can('sales.holds.manage') || writable.length === 0) return null;
  const pending = writable.filter((h) => h.status === 'PendingHold');
  const held = writable.filter((h) => h.status !== 'PendingHold');
  const close = () => setOpen(null);
  const done = (action: Action) => (r: CustomerHoldActionResultDto) => {
    close();
    onDone?.(r, action);
  };

  return (
    <>
      <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
        {pending.length > 0 && (
          <Button size={size} variant="contained" startIcon={<CheckIcon />} onClick={() => setOpen('confirm')}>
            {t('sales.holds.actions.confirm')}
          </Button>
        )}
        <Button size={size} variant="outlined" startIcon={<ContactMailIcon />} onClick={() => setOpen('contact')}>
          {t('sales.holds.actions.contact')}
        </Button>
        {held.length > 0 && (
          <Button size={size} startIcon={<MoreTimeIcon />} onClick={() => setOpen('extend')}>
            {t('sales.holds.actions.extend')}
          </Button>
        )}
        <Button size={size} startIcon={<ShoppingCartCheckoutIcon />} onClick={() => setOpen('fulfill')}>
          {t('sales.holds.actions.fulfill')}
        </Button>
        <Button size={size} color="warning" startIcon={<UndoIcon />} onClick={() => setOpen('release')}>
          {t('sales.holds.actions.release')}
        </Button>
      </Stack>
      {open === 'confirm' && <ConfirmHoldDialog holds={pending} onClose={close} onDone={done('confirm')} />}
      {open === 'contact' && <ContactDialog holds={writable} onClose={close} onDone={done('contact')} />}
      {open === 'extend' && <ExtendDialog holds={held} onClose={close} onDone={done('extend')} />}
      {open === 'fulfill' && <FulfillDialog holds={writable} onClose={close} onDone={done('fulfill')} />}
      {open === 'release' && <ReleaseDialog holds={writable} onClose={close} onDone={done('release')} />}
    </>
  );
}

type DialogProps = {
  holds: CustomerHoldDto[];
  onClose: () => void;
  onDone: (result: CustomerHoldActionResultDto) => void;
};

/** The cards a dialog acts on, one line each. */
function HoldList({ holds }: { holds: CustomerHoldDto[] }) {
  const { t } = useTranslation();
  return (
    <Box component="ul" sx={{ m: 0, pl: 2.5 }}>
      {holds.map((h) => (
        <li key={h.id}>
          <Typography variant="body2">
            {t('sales.holds.line', { quantity: h.quantity, name: h.name })}{' '}
            <Typography component="span" variant="body2" color="text.secondary">
              {printingText(t, h)}
              {h.customerName ? ` — ${h.customerName}` : ''}
            </Typography>
          </Typography>
        </li>
      ))}
    </Box>
  );
}

const ids = (holds: CustomerHoldDto[]) => holds.map((h) => h.id);

/** Confirm flagged holds: start their time (the default window, or until a chosen time), optionally moving the copies
 *  to the site's hold location. */
export function ConfirmHoldDialog({ holds, onClose, onDone }: DialogProps) {
  const { t } = useTranslation();
  const settings = useQuery({ queryKey: ['customer-hold-settings'], queryFn: api.customerHoldSettings });
  const [custom, setCustom] = useState(false);
  const [until, setUntil] = useState('');
  const sitesWithLocation = new Set(
    (settings.data?.holdLocations ?? []).filter((l) => l.locationId != null).map((l) => l.siteId),
  );
  const canMove = holds.some((h) => h.siteId != null && sitesWithLocation.has(h.siteId));
  const [move, setMove] = useState(true);
  const action = useHoldAction(onDone);
  const windowText = holdWindowText(t, settings.data?.defaultHoldHours, settings.data?.timerStartsOn);

  return (
    <Dialog open onClose={onClose} maxWidth="sm" fullWidth>
      <DialogTitle>{t('sales.holds.confirm.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <HoldList holds={holds} />
          <DialogContentText>{windowText}</DialogContentText>
          <FormControlLabel
            control={<Checkbox checked={custom} onChange={(e) => setCustom(e.target.checked)} />}
            label={t('sales.holds.confirm.chooseTime')}
          />
          {custom && (
            <TextField
              type="datetime-local"
              label={t('sales.holds.confirm.until')}
              value={until}
              onChange={(e) => setUntil(e.target.value)}
              slotProps={{ inputLabel: { shrink: true } }}
            />
          )}
          {canMove && (
            <FormControlLabel
              control={<Checkbox checked={move} onChange={(e) => setMove(e.target.checked)} />}
              label={t('sales.holds.confirm.move')}
            />
          )}
          {action.isError && <Alert severity="error">{(action.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          variant="contained"
          disabled={action.isPending || (custom && !fromLocalInput(until))}
          onClick={() =>
            action.mutate(() => api.customerHoldConfirm(ids(holds), custom ? fromLocalInput(until) : null, canMove && move))
          }
        >
          {t('sales.holds.actions.confirm')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** How the default hold window works, in words. */
export function holdWindowText(
  t: (key: string, options?: Record<string, unknown>) => string,
  hours: number | null | undefined,
  start: string | undefined,
): string {
  if (!hours) return t('sales.holds.confirm.windowNone');
  return start === 'OnContacted'
    ? t('sales.holds.confirm.windowOnContact', { hours })
    : t('sales.holds.confirm.windowOnHold', { hours });
}

/** The contact helper: a ready message listing the cards and how long they're held, to copy or open in the mail app,
 *  then Mark as contacted (with what was said). Marking a flagged hold contacted confirms it too. */
export function ContactDialog({ holds, onClose, onDone }: DialogProps) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { can } = usePermissions();
  const settings = useQuery({ queryKey: ['customer-hold-settings'], queryFn: api.customerHoldSettings });
  const receipt = useQuery({ queryKey: ['receipt-config'], queryFn: api.receiptConfig, enabled: can('settings.view'), retry: false });
  const store = receipt.data?.company?.name?.trim() || null;
  const first = holds[0];
  const customers = new Set(holds.map((h) => h.customerId));
  const email = customers.size === 1 ? first?.customerEmail : null;
  const phone = customers.size === 1 ? first?.customerPhone : null;

  const generated = useMemo(() => {
    if (!first) return '';
    const expiry = earliestExpiry(holds);
    const hours = settings.data?.defaultHoldHours;
    // A hold whose time starts when the customer is told runs from now once this is sent.
    const startsNow = !expiry && !!hours && settings.data?.timerStartsOn === 'OnContacted';
    const until = expiry
      ? t('sales.holds.contact.message.until', { when: fmt.dateTime(expiry) })
      : startsNow
        ? t('sales.holds.contact.message.forHours', { hours })
        : t('sales.holds.contact.message.noEnd');
    return contactMessage({
      greeting: t('sales.holds.contact.message.greeting', { name: first.customerName.split(' ')[0] || first.customerName }),
      intro: t('sales.holds.contact.message.intro', { store: store ?? t('sales.holds.contact.message.us') }),
      lines: holds.map((h) => ({
        quantity: h.quantity,
        name: h.name,
        printing: printingText(t, h),
        price: h.unitPrice ? fmt.money(h.unitPrice) : null,
      })),
      until,
      closing: t('sales.holds.contact.message.closing'),
      signature: store,
      formatLine: (l) =>
        l.price
          ? t('sales.holds.contact.message.linePrice', { ...l })
          : t('sales.holds.contact.message.line', { ...l }),
    });
  }, [first, holds, settings.data, store, t, fmt]);

  const [edited, setEdited] = useState<string | null>(null);
  const text = edited ?? generated;
  const [note, setNote] = useState('');
  const [copied, setCopied] = useState(false);
  const action = useHoldAction(onDone);
  const subject = t('sales.holds.contact.subject', { store: store ?? '' }).trim();
  const mailto = mailtoLink(email, subject, text);

  return (
    <Dialog open onClose={onClose} maxWidth="sm" fullWidth>
      <DialogTitle>{t('sales.holds.contact.title', { name: customers.size === 1 ? first?.customerName : '' })}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          {customers.size === 1 && (
            <Typography variant="body2" color="text.secondary">
              {[email, phone].filter(Boolean).join(' · ') || t('sales.holds.contact.noContact')}
            </Typography>
          )}
          <TextField
            label={t('sales.holds.contact.messageLabel')}
            value={text}
            onChange={(e) => setEdited(e.target.value)}
            multiline
            minRows={8}
          />
          <Stack direction="row" spacing={1}>
            <Button
              startIcon={<ContentCopyIcon />}
              onClick={() => {
                void navigator.clipboard?.writeText(text).then(() => setCopied(true));
              }}
            >
              {copied ? t('sales.holds.contact.copied') : t('sales.holds.contact.copy')}
            </Button>
            <Button startIcon={<EmailIcon />} disabled={!mailto} href={mailto ?? undefined}>
              {t('sales.holds.contact.email')}
            </Button>
          </Stack>
          <TextField
            label={t('sales.holds.contact.note')}
            helperText={t('sales.holds.contact.noteHint')}
            value={note}
            onChange={(e) => setNote(e.target.value)}
          />
          {action.isError && <Alert severity="error">{(action.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.close')}</Button>
        <Button
          variant="contained"
          disabled={action.isPending}
          onClick={() => action.mutate(() => api.customerHoldContacted(ids(holds), note.trim() || null))}
        >
          {t('sales.holds.contact.markContacted')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** Keep holds longer: 24 h / 48 h / a week more, or until a chosen time. */
export function ExtendDialog({ holds, onClose, onDone }: DialogProps) {
  const { t } = useTranslation();
  const [until, setUntil] = useState('');
  const action = useHoldAction(onDone);
  const extend = (change: { hours?: number; until?: string }) => action.mutate(() => api.customerHoldExtend(ids(holds), change));
  return (
    <Dialog open onClose={onClose} maxWidth="xs" fullWidth>
      <DialogTitle>{t('sales.holds.extend.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <HoldList holds={holds} />
          <Stack direction="row" spacing={1}>
            {[24, 48, 168].map((hours) => (
              <Button key={hours} variant="outlined" disabled={action.isPending} onClick={() => extend({ hours })}>
                {t('sales.holds.extend.plusHours', { hours })}
              </Button>
            ))}
          </Stack>
          <Stack direction="row" spacing={1} alignItems="center">
            <TextField
              type="datetime-local"
              size="small"
              label={t('sales.holds.extend.until')}
              value={until}
              onChange={(e) => setUntil(e.target.value)}
              slotProps={{ inputLabel: { shrink: true } }}
              sx={{ flex: 1 }}
            />
            <Button
              disabled={action.isPending || !fromLocalInput(until)}
              onClick={() => extend({ until: fromLocalInput(until)! })}
            >
              {t('common.actions.apply')}
            </Button>
          </Stack>
          {action.isError && <Alert severity="error">{(action.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
      </DialogActions>
    </Dialog>
  );
}

/** The customer has (or is buying) the cards: put them on an open order, or just end the hold. */
export function FulfillDialog({ holds, onClose, onDone }: DialogProps) {
  const { t } = useTranslation();
  const { can } = usePermissions();
  const canOrder = can('sales.orders.create');
  const [createOrder, setCreateOrder] = useState(canOrder);
  const [note, setNote] = useState('');
  const action = useHoldAction(onDone);
  return (
    <Dialog open onClose={onClose} maxWidth="sm" fullWidth>
      <DialogTitle>{t('sales.holds.fulfill.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <HoldList holds={holds} />
          <FormControlLabel
            control={
              <Checkbox checked={createOrder} disabled={!canOrder} onChange={(e) => setCreateOrder(e.target.checked)} />
            }
            label={t('sales.holds.fulfill.createOrder')}
          />
          <DialogContentText variant="body2">
            {createOrder ? t('sales.holds.fulfill.createOrderHint') : t('sales.holds.fulfill.noOrderHint')}
          </DialogContentText>
          <TextField label={t('common.labels.note')} value={note} onChange={(e) => setNote(e.target.value)} />
          {action.isError && <Alert severity="error">{(action.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          variant="contained"
          disabled={action.isPending}
          onClick={() => action.mutate(() => api.customerHoldFulfill(ids(holds), createOrder, note.trim() || null))}
        >
          {t('sales.holds.actions.fulfill')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** Let holds go: the copies are offered to the next customer waiting for the card (never this one again). */
export function ReleaseDialog({ holds, onClose, onDone }: DialogProps) {
  const { t } = useTranslation();
  const [note, setNote] = useState('');
  const [stopWanting, setStopWanting] = useState(false);
  const action = useHoldAction(onDone);
  return (
    <Dialog open onClose={onClose} maxWidth="sm" fullWidth>
      <DialogTitle>{t('sales.holds.release.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <HoldList holds={holds} />
          <DialogContentText variant="body2">{t('sales.holds.release.hint')}</DialogContentText>
          <TextField
            label={t('sales.holds.release.reason')}
            value={note}
            onChange={(e) => setNote(e.target.value)}
          />
          <FormControlLabel
            control={<Checkbox checked={stopWanting} onChange={(e) => setStopWanting(e.target.checked)} />}
            label={t('sales.holds.release.stopWanting')}
          />
          {action.isError && <Alert severity="error">{(action.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          variant="contained"
          color="warning"
          disabled={action.isPending}
          onClick={() => action.mutate(() => api.customerHoldRelease(ids(holds), note.trim() || null, stopWanting))}
        >
          {t('sales.holds.actions.release')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
