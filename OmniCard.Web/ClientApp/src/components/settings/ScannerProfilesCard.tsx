import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableRow,
  Typography,
} from '@mui/material';
import DownloadIcon from '@mui/icons-material/Download';
import VerifiedIcon from '@mui/icons-material/Verified';
import { api } from '../../api/client';
import type { ScannerProfileDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { SelectField } from '../SelectField';

/**
 * Settings ▸ Scan: the scanners the app knows how to read. Every scan is reshaped into the reference
 * scanner's framing before matching, so the OCR regions land on the card; each profile lists the settings
 * to make in the scanner's own software (and a settings file to import when there is one). Anyone may read
 * the list; only an administrator picks the default.
 */
export function ScannerProfilesCard() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const { isAdmin } = usePermissions();
  const query = useQuery({ queryKey: ['scanner-profiles'], queryFn: api.scannerProfiles });

  const setDefault = useMutation({
    mutationFn: (profileId: string) => api.scannerProfileSetDefault(profileId),
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['scanner-profiles'] }),
  });

  const data = query.data;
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
            {setDefault.error && (
              <Alert severity="error" sx={{ mt: 1 }}>
                {(setDefault.error as Error).message}
              </Alert>
            )}
          </Box>
          {data.profiles.map((p) => (
            <ProfileDetails key={p.id} profile={p} isDefault={p.id === data.defaultProfileId} />
          ))}
        </Stack>
      )}
    </Paper>
  );
}

function ProfileDetails({ profile, isDefault }: { profile: ScannerProfileDto; isDefault: boolean }) {
  const { t } = useTranslation();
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
      </Stack>
      {profile.software && (
        <Typography variant="body2" color="text.secondary">
          {t('settings.scannerProfiles.software', { software: profile.software })}
        </Typography>
      )}
      <Typography variant="body2" sx={{ mt: 1 }}>
        {profile.isReference
          ? t('settings.scannerProfiles.referenceHelp')
          : t('settings.scannerProfiles.normalizedHelp')}
      </Typography>
      {profile.settings.length > 0 && (
        <Table size="small" sx={{ mt: 1, maxWidth: 560 }}>
          <TableBody>
            {profile.settings.map((s) => (
              <TableRow key={s.setting}>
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
