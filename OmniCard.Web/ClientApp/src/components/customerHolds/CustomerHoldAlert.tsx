import { useEffect, useState } from 'react';
import { useMutation, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router-dom';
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
  List,
  ListItem,
  ListItemIcon,
  ListItemText,
} from '@mui/material';
import { api, onCustomerHolds } from '../../api/client';
import type { CustomerHoldDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useSite } from '../../context/SiteContext';
import { useFormatters } from '../../i18n/format';
import { holdWindowText } from './HoldActions';
import { printingText, useRefreshHolds, whereText } from './holdBits';

/**
 * "Hold for a customer?" — shown wherever the user is when cards they just brought in (a scan commit, an import,
 * intake, an Add card, a released hold passed on) are wanted by customers. Hold confirms the ticked ones (their time
 * starts, and they can go to the site's hold location); Don't hold lets them go to the next customer waiting; Later
 * leaves them flagged in Sales ▸ Customer holds. Mounted once, in the app shell.
 */
export function CustomerHoldAlert() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const navigate = useNavigate();
  const { can } = usePermissions();
  const { multiSite } = useSite();
  const canView = can('sales.holds.view');
  const canManage = can('sales.holds.manage');
  const refresh = useRefreshHolds();
  const [queue, setQueue] = useState<CustomerHoldDto[]>([]);
  const [unticked, setUnticked] = useState<number[]>([]);
  const [move, setMove] = useState(true);

  useEffect(
    () =>
      onCustomerHolds((holds) => {
        const pending = holds.filter((h) => h.status === 'PendingHold');
        if (pending.length === 0) return;
        setQueue((q) => [...q, ...pending.filter((h) => !q.some((x) => x.id === h.id))]);
        // Something just changed stock: the badge and lists should show it at once.
        refresh();
      }),
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [],
  );

  const open = canView && queue.length > 0;
  const settings = useQuery({ queryKey: ['customer-hold-settings'], queryFn: api.customerHoldSettings, enabled: open });
  const ticked = queue.filter((h) => !unticked.includes(h.id) && h.canWrite);
  const sitesWithLocation = new Set(
    (settings.data?.holdLocations ?? []).filter((l) => l.locationId != null).map((l) => l.siteId),
  );
  const canMove = ticked.some((h) => h.siteId != null && sitesWithLocation.has(h.siteId));

  const close = () => {
    setQueue([]);
    setUnticked([]);
  };
  const act = useMutation({
    mutationFn: async (kind: 'hold' | 'release') => {
      const ids = ticked.map((h) => h.id);
      if (ids.length === 0) return;
      if (kind === 'hold') await api.customerHoldConfirm(ids, null, canMove && move);
      else await api.customerHoldRelease(ids, t('sales.holds.alert.declinedNote'));
    },
    onSuccess: () => {
      refresh();
      // Unticked ones stay flagged for later; a release may have flagged copies for someone else (they arrive here).
      setQueue((q) => q.filter((h) => !ticked.some((x) => x.id === h.id)));
      setUnticked([]);
    },
  });

  if (!open) return null;
  const customers = new Set(queue.map((h) => h.customerId)).size;
  return (
    <Dialog open onClose={close} maxWidth="sm" fullWidth>
      <DialogTitle>{t('sales.holds.alert.title', { count: queue.length })}</DialogTitle>
      <DialogContent>
        <DialogContentText>{t('sales.holds.alert.body', { count: customers })}</DialogContentText>
        <List dense>
          {queue.map((h) => (
            <ListItem key={h.id} disableGutters>
              {canManage && (
                <ListItemIcon sx={{ minWidth: 36 }}>
                  <Checkbox
                    edge="start"
                    size="small"
                    checked={!unticked.includes(h.id) && h.canWrite}
                    disabled={!h.canWrite}
                    onChange={() => setUnticked((u) => (u.includes(h.id) ? u.filter((x) => x !== h.id) : [...u, h.id]))}
                  />
                </ListItemIcon>
              )}
              <ListItemText
                primary={t('sales.holds.alert.line', { quantity: h.quantity, name: h.name, customer: h.customerName })}
                secondary={[
                  printingText(t, h),
                  whereText(t, h, multiSite),
                  h.unitPrice ? fmt.money(h.unitPrice) : null,
                  h.priority !== 'Normal' ? t(`buyList.priority.${h.priority}`) : null,
                ]
                  .filter(Boolean)
                  .join(' · ')}
              />
            </ListItem>
          ))}
        </List>
        {canManage && (
          <Box>
            <DialogContentText variant="body2">
              {holdWindowText(t, settings.data?.defaultHoldHours, settings.data?.timerStartsOn)}
            </DialogContentText>
            {canMove && (
              <FormControlLabel
                control={<Checkbox checked={move} onChange={(e) => setMove(e.target.checked)} />}
                label={t('sales.holds.confirm.move')}
              />
            )}
          </Box>
        )}
        {act.isError && (
          <Alert severity="error" sx={{ mt: 1 }}>
            {(act.error as Error).message}
          </Alert>
        )}
      </DialogContent>
      <DialogActions>
        <Button
          onClick={() => {
            close();
            navigate('/sales/holds');
          }}
        >
          {t('sales.holds.alert.openQueue')}
        </Button>
        <Box sx={{ flex: 1 }} />
        <Button onClick={close}>{t('sales.holds.alert.later')}</Button>
        {canManage && (
          <>
            <Button color="warning" disabled={act.isPending || ticked.length === 0} onClick={() => act.mutate('release')}>
              {t('sales.holds.alert.dontHold')}
            </Button>
            <Button variant="contained" disabled={act.isPending || ticked.length === 0} onClick={() => act.mutate('hold')}>
              {t('sales.holds.alert.hold', { count: ticked.length })}
            </Button>
          </>
        )}
      </DialogActions>
    </Dialog>
  );
}
