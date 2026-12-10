import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import { Link as RouterLink } from 'react-router-dom';
import { Alert, Button, Stack } from '@mui/material';
import { api } from '../api/client';
import { useEdition } from '../context/useEdition';
import { usePermissions } from '../context/usePermissions';
import { useUserPreference } from '../lib/userPreferences';

/**
 * A brand-new OmniCard Server (no collection yet) offers its admins the import of a transfer file from
 * OmniCard Personal, on the Dashboard. "Start fresh" puts it away for good (preference `transfer.offer`).
 */
export function TransferOffer() {
  const { t } = useTranslation();
  const { isPersonal } = useEdition();
  const { isAdmin } = usePermissions();
  const [pref, setPref] = useUserPreference('transfer.offer', { dismissed: false });
  const enabled = !isPersonal && isAdmin && !pref.dismissed;
  const status = useQuery({
    queryKey: ['transfer-import'],
    queryFn: api.transferImportStatus,
    enabled,
    staleTime: 60_000,
  });
  if (!enabled || !status.data?.canImport || status.data.latest) return null;
  return (
    <Alert
      severity="info"
      action={
        <Stack direction="row" spacing={1}>
          <Button color="inherit" size="small" component={RouterLink} to="/settings?tab=import-personal">
            {t('settings.transfer.offer.import')}
          </Button>
          <Button color="inherit" size="small" onClick={() => setPref({ dismissed: true })}>
            {t('settings.transfer.offer.startFresh')}
          </Button>
        </Stack>
      }
    >
      {t('settings.transfer.offer.text')}
    </Alert>
  );
}
