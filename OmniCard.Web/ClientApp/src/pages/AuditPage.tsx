import { useTranslation } from 'react-i18next';
import { useParams, useNavigate, useSearchParams, Link as RouterLink } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { Alert, Breadcrumbs, Link, Stack, Typography } from '@mui/material';
import { api } from '../api/client';
import { ScanPage } from './ScanPage';
import type { AuditCommitResultDto } from '../api/types';

/** Router state handed to the location page after a commit, so it can show the audit summary. */
export interface AuditReturnState {
  auditSummary: AuditCommitResultDto;
}

/**
 * Location audit: a Scan view locked to one location. The user scans/imports/photographs every card
 * physically present, confirms the matches, then commits — which makes the scan the source of truth
 * for the location (matched cards kept, absent cards deleted, new cards added). The reconcile runs
 * server-side; on success we return to the audited location, which shows the summary of the changes.
 */
export function AuditPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { locationId } = useParams();
  const id = Number(locationId);
  // `?lane=2`: audit one lane of a box split into lanes.
  const [params] = useSearchParams();
  const lane = params.get('lane') || null;

  const locQuery = useQuery({ queryKey: ['location', id], queryFn: () => api.location(id) });
  const baseName = locQuery.data?.name ?? t('locations.detail.fallbackName');
  const locationName = lane ? t('dialogs.locationPicker.laneSuffix', { location: baseName, lane }) : baseName;
  const back = `/location/${id}${lane ? `?lane=${encodeURIComponent(lane)}` : ''}`;

  return (
    <Stack spacing={2}>
      <Breadcrumbs>
        <Link component={RouterLink} to="/locations">
          {t('locations.title')}
        </Link>
        <Link component={RouterLink} to={`/location/${id}`}>
          {locQuery.data?.name ?? '…'}
        </Link>
        <Typography color="text.primary">{t('scan.audit.breadcrumb')}</Typography>
      </Breadcrumbs>

      <Typography variant="h4">{t('scan.audit.title', { location: locationName })}</Typography>
      <Alert severity="warning">{lane ? t('scan.audit.laneBanner', { lane }) : t('scan.audit.banner')}</Alert>

      <ScanPage
        lockedContainerId={id}
        auditMode
        auditLane={lane}
        // Replace (not push) so Back from the location doesn't land on the now-empty audit.
        onAuditCommitted={(result) =>
          navigate(back, { replace: true, state: { auditSummary: result } satisfies AuditReturnState })
        }
      />
    </Stack>
  );
}
