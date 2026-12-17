import { useEffect, useState } from 'react';
import {
  Box,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  InputAdornment,
  List,
  ListItemButton,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import SearchIcon from '@mui/icons-material/Search';
import { useTranslation } from 'react-i18next';
import type { CounterDraftDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { useCanHover } from '../../lib/responsive';
import { matchesTicket } from '../../lib/tickets';
import { touchSx } from '../register/TouchKeypad';

/** The sales put aside at this site, found by name, customer or ticket number; a tab shows what was paid and what's
 * left. */
export function ParkedSalesDialog({
  open,
  parked,
  onClose,
  onResume,
}: {
  open: boolean;
  parked: CounterDraftDto[];
  onClose: () => void;
  onResume: (id: number) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  // On a touch screen the keyboard would cover the list.
  const canHover = useCanHover();
  const [query, setQuery] = useState('');
  useEffect(() => {
    if (open) setQuery('');
  }, [open]);
  const walkIn = t('counter.cart.walkIn');
  const found = parked.filter((d) => matchesTicket(d, query, walkIn));
  const pick = (d: CounterDraftDto) => {
    onClose();
    onResume(d.id);
  };
  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t('counter.parked.title')}</DialogTitle>
      <DialogContent>
        <TextField
          fullWidth
          autoFocus={canHover}
          placeholder={t('counter.parked.search')}
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          onKeyDown={(e) => {
            if (e.key !== 'Enter') return;
            // Or the same key press lands on the button that opened this, which gets the focus back.
            e.preventDefault();
            if (found.length === 1) pick(found[0]);
          }}
          slotProps={{
            htmlInput: { 'aria-label': t('counter.parked.search') },
            input: {
              startAdornment: (
                <InputAdornment position="start">
                  <SearchIcon />
                </InputAdornment>
              ),
            },
          }}
          sx={{ mt: 0.5 }}
        />
        <List>
          {found.map((d) => {
            const who = d.walkIn ? walkIn : d.customerName;
            return (
              <ListItemButton key={d.id} divider onClick={() => pick(d)} sx={{ minHeight: 72, gap: 2, ...touchSx }}>
                <Box sx={{ flexGrow: 1, minWidth: 0 }}>
                  <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
                    <Typography fontWeight={600} sx={{ overflowWrap: 'anywhere' }}>
                      {d.note || who}
                    </Typography>
                    {d.paymentStatus !== 'Unpaid' && (
                      <Chip
                        size="small"
                        color={d.paymentStatus === 'Paid' ? 'success' : 'warning'}
                        label={t(`counter.tab.status.${d.paymentStatus}`)}
                      />
                    )}
                  </Stack>
                  <Typography variant="body2" color="text.secondary">
                    {[`#${d.id}`, d.note ? who : null, t('counter.parked.items', { count: d.items })].filter(Boolean).join(' · ')}
                  </Typography>
                  <Typography variant="caption" color="text.secondary" component="div">
                    {t(d.parkedAt ? 'counter.parked.parkedAt' : 'counter.parked.startedAt', {
                      when: fmt.dateTime(d.parkedAt ?? d.createdAt),
                      cashier: d.cashierName || '—',
                    })}
                  </Typography>
                </Box>
                <Box sx={{ textAlign: 'right', whiteSpace: 'nowrap' }}>
                  {d.paid > 0 ? (
                    <>
                      <Typography variant="h6">{t('counter.parked.left', { amount: fmt.money(d.balanceDue) })}</Typography>
                      <Typography variant="body2" color="text.secondary">
                        {t('counter.parked.paidOf', { paid: fmt.money(d.paid), total: fmt.money(d.total) })}
                      </Typography>
                    </>
                  ) : (
                    <Typography variant="h6">{fmt.money(d.total)}</Typography>
                  )}
                </Box>
              </ListItemButton>
            );
          })}
        </List>
        {found.length === 0 && (
          <Typography color="text.secondary" sx={{ py: 3, textAlign: 'center' }}>
            {t('counter.parked.none')}
          </Typography>
        )}
        <Typography variant="caption" color="text.secondary">
          {t('counter.parked.hint')}
        </Typography>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} sx={{ minHeight: 48, ...touchSx }}>
          {t('common.actions.close')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
