import { Alert, Button, Snackbar, Tooltip } from '@mui/material';
import SyncIcon from '@mui/icons-material/Sync';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import { useEdition } from '../../context/useEdition';
import { usePermissions } from '../../context/usePermissions';
import { useFormatters } from '../../i18n/format';

/** Sales ▸ Orders: reads the CardNexus orders now. Hidden while CardNexus isn't connected and turned on. */
export function CardNexusSyncButton({ siteId }: { siteId?: number }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { isPersonal } = useEdition();
  const { can } = usePermissions();
  const statusKey = ['cardnexus-sync-status', siteId ?? null];
  const status = useQuery({
    queryKey: statusKey,
    queryFn: () => api.cardNexusSyncStatus(siteId),
    enabled: !isPersonal && can('sales.orders.edit'),
  });
  const sync = useMutation({
    mutationFn: () => api.cardNexusSync(siteId),
    onSettled: () => {
      for (const queryKey of [statusKey, ['orders'], ['customers'], ['ebay-to-ship'], ['notifications'], ['dashboard']])
        qc.invalidateQueries({ queryKey });
    },
  });

  if (!status.data?.connected) return null;
  const { lastSyncAt, lastError } = status.data;
  const r = sync.data;
  const failed = sync.error ? (sync.error as Error).message : r?.errors.join(' ');
  return (
    <>
      <Tooltip title={lastError ?? (lastSyncAt ? t('sales.cardNexusSync.last', { at: fmt.dateTime(lastSyncAt) }) : t('sales.cardNexusSync.never'))}>
        <span>
          <Button variant="outlined" color={lastError ? 'warning' : 'primary'} startIcon={<SyncIcon />} disabled={sync.isPending} onClick={() => sync.mutate()}>
            {t(sync.isPending ? 'sales.cardNexusSync.syncing' : 'sales.cardNexusSync.button')}
          </Button>
        </span>
      </Tooltip>
      <Snackbar open={!sync.isIdle && !sync.isPending} autoHideDuration={failed ? null : 6000} onClose={(_, reason) => reason !== 'clickaway' && sync.reset()}>
        <Alert severity={failed ? 'error' : 'success'} onClose={() => sync.reset()}>
          {r && t('sales.cardNexusSync.result', { created: fmt.number(r.created), updated: fmt.number(r.updated), cancelled: fmt.number(r.cancelled) })}{' '}
          {!!r?.unlinkedCopies && t('sales.cardNexusSync.unlinked', { count: r.unlinkedCopies })} {failed}
        </Alert>
      </Snackbar>
    </>
  );
}
