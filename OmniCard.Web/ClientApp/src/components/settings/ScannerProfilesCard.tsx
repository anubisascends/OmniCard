import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  IconButton,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableRow,
  Tooltip,
  Typography,
} from '@mui/material';
import ContentCopyIcon from '@mui/icons-material/ContentCopy';
import DeleteIcon from '@mui/icons-material/Delete';
import DownloadIcon from '@mui/icons-material/Download';
import EditIcon from '@mui/icons-material/Edit';
import VerifiedIcon from '@mui/icons-material/Verified';
import { api } from '../../api/client';
import type { ScannerProfileDto, ScannerProfilesResponse } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { ScannerSelect, useScannerProfiles } from '../ScannerSelect';
import { ScannerProfileEditorDialog, type ScannerProfileEditorTarget } from './ScannerProfileEditorDialog';

/**
 * Settings ▸ Scan: the scanners the app knows how to read. Every scan is reshaped into the reference
 * scanner's framing before matching, so the OCR regions land on the card; each profile lists the settings
 * to make in the scanner's own software (and a settings file to import when there is one). Anyone may read
 * the list; only an administrator picks the defaults (overall and per site) and makes custom profiles.
 */
export function ScannerProfilesCard() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const { isAdmin } = usePermissions();
  const query = useScannerProfiles();
  const sitesQuery = useQuery({ queryKey: ['sites'], queryFn: api.sites });
  const [editing, setEditing] = useState<ScannerProfileEditorTarget | null>(null);

  const refresh = () => void qc.invalidateQueries({ queryKey: ['scanner-profiles'] });
  const setDefault = useMutation({
    mutationFn: (profileId: string) => api.scannerProfileSetDefault(profileId),
    onSuccess: refresh,
  });
  const setSiteDefault = useMutation({
    mutationFn: ({ siteId, profileId }: { siteId: number; profileId: string | null }) =>
      api.scannerProfileSetSiteDefault(siteId, profileId),
    onSuccess: refresh,
  });
  const remove = useMutation({ mutationFn: (id: string) => api.scannerProfileDelete(id), onSuccess: refresh });

  const data = query.data;
  const overall = data?.profiles.find((p) => p.id === data.defaultProfileId);
  const sites = sitesQuery.data ?? [];
  const error = setDefault.error ?? setSiteDefault.error ?? remove.error;
  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 960 }}>
      <Typography variant="h6" gutterBottom>
        {t('settings.scannerProfiles.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {t('settings.scannerProfiles.description')}
      </Typography>

      {!data ? (
        query.error ? (
          <Alert severity="error">{(query.error as Error).message}</Alert>
        ) : (
          <CircularProgress size={24} sx={{ mt: 1 }} />
        )
      ) : (
        <Stack spacing={2} sx={{ mt: 1 }}>
          <Box>
            <SelectField
              size="small"
              label={t('settings.scannerProfiles.default')}
              value={data.defaultProfileId}
              disabled={!isAdmin || setDefault.isPending}
              onChange={(e) => setDefault.mutate(String(e.target.value))}
              sx={{ minWidth: 320 }}
            >
              {data.profiles.map((p) => (
                <MenuItem key={p.id} value={p.id}>
                  {p.name}
                </MenuItem>
              ))}
            </SelectField>
            <Typography variant="caption" color="text.secondary" display="block" sx={{ mt: 0.5 }}>
              {isAdmin ? t('settings.scannerProfiles.defaultHelp') : t('settings.scannerProfiles.adminOnly')}
            </Typography>
          </Box>

          {sites.length > 1 && (
            <Box>
              <Typography variant="subtitle2">{t('settings.scannerProfiles.siteDefaults')}</Typography>
              <Typography variant="caption" color="text.secondary" display="block" sx={{ mb: 1 }}>
                {t('settings.scannerProfiles.siteDefaultsHelp')}
              </Typography>
              <Stack spacing={1}>
                {sites.map((site) => (
                  <Stack key={site.id} direction="row" spacing={2} alignItems="center" flexWrap="wrap" useFlexGap>
                    <Typography variant="body2" sx={{ minWidth: 200 }}>
                      {site.name}
                    </Typography>
                    <ScannerSelect
                      label={t('scan.controls.scanner')}
                      value={siteDefault(data, site.id)}
                      disabled={!isAdmin || setSiteDefault.isPending}
                      onChange={(profileId) => setSiteDefault.mutate({ siteId: site.id, profileId: profileId || null })}
                      automaticLabel={t('settings.scannerProfiles.sameAsDefault', { name: overall?.name ?? '…' })}
                      sx={{ minWidth: 320 }}
                    />
                  </Stack>
                ))}
              </Stack>
            </Box>
          )}

          {error && <Alert severity="error">{(error as Error).message}</Alert>}

          {data.profiles.map((p) => (
            <ProfileDetails
              key={p.id}
              profile={p}
              isDefault={p.id === data.defaultProfileId}
              isAdmin={isAdmin}
              onCopy={() => setEditing({ copyOf: p })}
              onEdit={() => setEditing({ edit: p })}
              onDelete={() => {
                if (confirm(t('settings.scannerProfiles.confirmDelete', { name: p.name }))) remove.mutate(p.id);
              }}
            />
          ))}
          {isAdmin && (
            <Typography variant="caption" color="text.secondary">
              {t('settings.scannerProfiles.customHelp')}
            </Typography>
          )}
        </Stack>
      )}
      {editing && data && (
        <ScannerProfileEditorDialog
          target={editing}
          profiles={data.profiles}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null);
            refresh();
          }}
        />
      )}
    </Paper>
  );
}

const siteDefault = (data: ScannerProfilesResponse, siteId: number) =>
  data.siteDefaults.find((s) => s.siteId === siteId)?.profileId ?? '';

function ProfileDetails({
  profile,
  isDefault,
  isAdmin,
  onCopy,
  onEdit,
  onDelete,
}: {
  profile: ScannerProfileDto;
  isDefault: boolean;
  isAdmin: boolean;
  onCopy: () => void;
  onEdit: () => void;
  onDelete: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const c = profile.calibration;
  const n = (v: number, digits: number) => fmt.number(v, { maximumFractionDigits: digits });
  return (
    <Paper variant="outlined" sx={{ p: 1.5 }}>
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
        <Typography variant="subtitle1" sx={{ fontWeight: 600 }}>
          {profile.name}
        </Typography>
        {profile.verified && (
          <Chip
            size="small"
            color="success"
            icon={<VerifiedIcon />}
            label={t('settings.scannerProfiles.verified')}
            title={t('settings.scannerProfiles.verifiedHelp')}
          />
        )}
        {!profile.builtIn && <Chip size="small" variant="outlined" label={t('settings.scannerProfiles.custom')} />}
        {profile.isReference && (
          <Chip size="small" variant="outlined" label={t('settings.scannerProfiles.reference')} />
        )}
        {isDefault && <Chip size="small" color="primary" label={t('settings.scannerProfiles.isDefault')} />}
        <Box sx={{ flex: 1 }} />
        {profile.settingsDownloadUrl && (
          <Button size="small" startIcon={<DownloadIcon />} href={profile.settingsDownloadUrl} download>
            {t('settings.scannerProfiles.download')}
          </Button>
        )}
        {isAdmin && (
          <Tooltip title={t('settings.scannerProfiles.copy')}>
            <IconButton size="small" aria-label={t('settings.scannerProfiles.copy')} onClick={onCopy}>
              <ContentCopyIcon fontSize="small" />
            </IconButton>
          </Tooltip>
        )}
        {isAdmin && !profile.builtIn && (
          <>
            <Tooltip title={t('common.actions.edit')}>
              <IconButton size="small" aria-label={t('common.actions.edit')} onClick={onEdit}>
                <EditIcon fontSize="small" />
              </IconButton>
            </Tooltip>
            <Tooltip title={t('common.actions.delete')}>
              <IconButton size="small" aria-label={t('common.actions.delete')} onClick={onDelete}>
                <DeleteIcon fontSize="small" />
              </IconButton>
            </Tooltip>
          </>
        )}
      </Stack>
      {profile.software && (
        <Typography variant="body2" color="text.secondary">
          {t('settings.scannerProfiles.software', { software: profile.software })}
        </Typography>
      )}
      {profile.settingsDownloadUrl?.toLowerCase().endsWith('.cot') && (
        <Alert severity="warning" sx={{ mt: 1 }}>
          {t('settings.scannerProfiles.backupWarning')}
        </Alert>
      )}
      <Typography variant="body2" sx={{ mt: 1 }}>
        {profile.isReference ? t('settings.scannerProfiles.referenceHelp') : t('settings.scannerProfiles.normalizedHelp')}
      </Typography>
      {!profile.builtIn && !c.isReference && (
        <Typography variant="caption" color="text.secondary" display="block">
          {t('settings.scannerProfiles.calibrationSummary', {
            x: n(c.centerOffsetXMm, 2),
            y: n(c.centerOffsetYMm, 2),
            sx: n(c.stretchX, 4),
            sy: n(c.stretchY, 4),
            min: n(c.minCoverage, 2),
            max: n(c.maxCoverage, 2),
          })}
          {c.tone ? ` · ${t('settings.scannerProfiles.withColour')}` : ''}
        </Typography>
      )}
      {profile.settings.length > 0 && (
        <Table size="small" sx={{ mt: 1, maxWidth: 560 }}>
          <TableBody>
            {profile.settings.map((s, i) => (
              <TableRow key={`${i}-${s.setting}`}>
                <TableCell sx={{ color: 'text.secondary', width: '40%' }}>{s.setting}</TableCell>
                <TableCell>{s.value}</TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      )}
    </Paper>
  );
}
