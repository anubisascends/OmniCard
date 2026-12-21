import { useEffect, useMemo, useRef, useState } from 'react';
import {
  Alert,
  Badge,
  Box,
  Button,
  Divider,
  IconButton,
  List,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  Popover,
  Snackbar,
  Tooltip,
  Typography,
} from '@mui/material';
import NotificationsIcon from '@mui/icons-material/Notifications';
import NotificationsNoneIcon from '@mui/icons-material/NotificationsNone';
import WarningAmberIcon from '@mui/icons-material/WarningAmber';
import ShoppingBagOutlinedIcon from '@mui/icons-material/ShoppingBagOutlined';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router-dom';
import { api } from '../../api/client';
import type { NotificationDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { notificationArgs, seenFrom, unseenCount } from './notificationModel';

const LOCAL_SEEN_KEY = 'omnicard.notifications.seenUpTo';

function localSeen(): number {
  const n = Number(localStorage.getItem(LOCAL_SEEN_KEY));
  return Number.isFinite(n) ? n : 0;
}

/**
 * The top bar's bell: what happened while you looked elsewhere (an eBay order came in, a payout went out, a
 * listing drifted from market…). New ones pop up as a toast once; opening the list marks them seen (per user on the
 * server, per browser as a fallback for sites without sign-in).
 */
export function NotificationBell({ enabled }: { enabled: boolean }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const navigate = useNavigate();
  const qc = useQueryClient();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const [localSeenUpTo, setLocalSeenUpTo] = useState(localSeen);
  const [toast, setToast] = useState<NotificationDto | null>(null);
  const latestShown = useRef<number | null>(null);

  const query = useQuery({
    queryKey: ['notifications'],
    queryFn: () => api.notifications(),
    enabled,
    refetchInterval: 30_000,
    refetchIntervalInBackground: false,
  });
  const data = query.data;
  const seen = seenFrom(data?.seenUpTo ?? 0, localSeenUpTo);
  const unseen = data ? unseenCount(data, seen) : 0;

  // A toast for what arrived since the page loaded (never for what was already there).
  useEffect(() => {
    if (!data) return;
    if (latestShown.current === null) {
      latestShown.current = data.latestId;
      return;
    }
    if (data.latestId > latestShown.current) {
      const fresh = data.items.find((n) => n.id > latestShown.current! && n.id > seen);
      latestShown.current = data.latestId;
      if (fresh) setToast(fresh);
    }
  }, [data, seen]);

  const text = (n: NotificationDto) =>
    t(`notifications.kinds.${n.kind}`, { ...notificationArgs(n.args, fmt), defaultValue: t('notifications.unknown') });

  const markSeen = () => {
    if (!data || data.latestId <= seen) return;
    localStorage.setItem(LOCAL_SEEN_KEY, String(data.latestId));
    setLocalSeenUpTo(data.latestId);
    void api.notificationsSeen(data.latestId).then(() => qc.invalidateQueries({ queryKey: ['notifications'] }));
  };

  const open = (n: NotificationDto) => {
    setAnchor(null);
    setToast(null);
    if (n.link) navigate(n.link);
  };

  const items = useMemo(() => data?.items ?? [], [data]);
  if (!enabled) return null;

  return (
    <>
      <Tooltip title={t('notifications.title')}>
        <IconButton
          color="inherit"
          aria-label={unseen > 0 ? t('notifications.titleUnseen', { count: unseen }) : t('notifications.title')}
          onClick={(e) => {
            setAnchor(e.currentTarget);
            markSeen();
          }}
          sx={{ ml: 0.5 }}
        >
          <Badge badgeContent={unseen} color="secondary" max={99}>
            {unseen > 0 ? <NotificationsIcon /> : <NotificationsNoneIcon />}
          </Badge>
        </IconButton>
      </Tooltip>
      <Popover
        open={!!anchor}
        anchorEl={anchor}
        onClose={() => setAnchor(null)}
        anchorOrigin={{ vertical: 'bottom', horizontal: 'right' }}
        transformOrigin={{ vertical: 'top', horizontal: 'right' }}
        slotProps={{ paper: { sx: { width: 380, maxWidth: '95vw' } } }}
      >
        <Box sx={{ px: 2, py: 1.5 }}>
          <Typography variant="subtitle1">{t('notifications.title')}</Typography>
        </Box>
        <Divider />
        {items.length === 0 ? (
          <Typography variant="body2" color="text.secondary" sx={{ px: 2, py: 3 }}>
            {t('notifications.empty')}
          </Typography>
        ) : (
          <List dense disablePadding sx={{ maxHeight: 420, overflowY: 'auto' }} aria-label={t('notifications.title')}>
            {items.map((n) => (
              <ListItemButton key={n.id} onClick={() => open(n)} disabled={!n.link} sx={{ alignItems: 'flex-start', opacity: '1 !important' }}>
                <ListItemIcon sx={{ minWidth: 36, mt: 0.5 }}>
                  {n.warning ? <WarningAmberIcon color="warning" fontSize="small" /> : <ShoppingBagOutlinedIcon fontSize="small" />}
                </ListItemIcon>
                <ListItemText
                  primary={text(n)}
                  secondary={fmt.dateTime(n.createdAt)}
                  slotProps={{ primary: { sx: { fontWeight: n.id > (data?.seenUpTo ?? 0) && n.id > localSeenUpTo ? 600 : 400 } } }}
                />
              </ListItemButton>
            ))}
          </List>
        )}
      </Popover>
      <Snackbar
        open={!!toast}
        autoHideDuration={8000}
        onClose={(_, reason) => reason !== 'clickaway' && setToast(null)}
        anchorOrigin={{ vertical: 'top', horizontal: 'right' }}
      >
        {toast ? (
          <Alert
            severity={toast.warning ? 'warning' : 'info'}
            variant="filled"
            onClose={() => setToast(null)}
            action={
              toast.link ? (
                <Button color="inherit" size="small" onClick={() => open(toast)}>
                  {t('notifications.view')}
                </Button>
              ) : undefined
            }
          >
            {text(toast)}
          </Alert>
        ) : undefined}
      </Snackbar>
    </>
  );
}
