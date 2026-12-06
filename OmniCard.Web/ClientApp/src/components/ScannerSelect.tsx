import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import { Chip, ListSubheader, MenuItem, Tooltip, type SxProps, type Theme } from '@mui/material';
import WarningAmberIcon from '@mui/icons-material/WarningAmber';
import { api } from '../api/client';
import type { ScanScannerDto, ScannerProfileDto, ScannerProfilesResponse } from '../api/types';
import { SelectField } from './SelectField';

/** The scanner profiles, shared by every scanner picker. */
export function useScannerProfiles() {
  return useQuery({ queryKey: ['scanner-profiles'], queryFn: api.scannerProfiles, staleTime: 60_000 });
}

/** A profile's name for display: "detect from the image" is translated; scanners keep their own names. */
export function scannerName(t: TFunction, profile: Pick<ScannerProfileDto, 'name' | 'detect'> | undefined) {
  if (!profile) return '…';
  return profile.detect ? t('scan.controls.scannerDetect') : profile.name;
}

/** The profile scans are read with when none is chosen: the site's own default, else the overall one. */
export function defaultScannerFor(
  data: ScannerProfilesResponse | undefined,
  siteId: number | null | undefined,
): ScannerProfileDto | undefined {
  if (!data) return undefined;
  const siteProfile = siteId != null ? data.siteDefaults.find((s) => s.siteId === siteId)?.profileId : undefined;
  return (
    data.profiles.find((p) => p.id === siteProfile) ?? data.profiles.find((p) => p.id === data.defaultProfileId)
  );
}

interface Props {
  /** A profile id; '' = the default (when `defaultLabel` is given). */
  value: string;
  onChange: (profileId: string) => void;
  label: string;
  /** The "use the default" option's text (e.g. naming the site default); omit for no such option. */
  defaultLabel?: string;
  disabled?: boolean;
  sx?: SxProps<Theme>;
}

/** Picks a scanner profile: the default (''), "detect from the image", the built-in scanners, then custom. */
export function ScannerSelect({ value, onChange, label, defaultLabel, disabled, sx }: Props) {
  const { t } = useTranslation();
  const profiles = useScannerProfiles().data?.profiles ?? [];
  const detect = profiles.find((p) => p.detect);
  const builtIn = profiles.filter((p) => p.builtIn && !p.detect);
  const custom = profiles.filter((p) => !p.builtIn);
  // A remembered profile that has since been deleted reads as the default.
  const current = profiles.some((p) => p.id === value) ? value : defaultLabel != null ? '' : value;
  return (
    <SelectField
      size="small"
      label={label}
      value={current}
      disabled={disabled}
      onChange={(e) => onChange(String(e.target.value))}
      sx={sx}
    >
      {defaultLabel != null && <MenuItem value="">{defaultLabel}</MenuItem>}
      {detect && <MenuItem value={detect.id}>{scannerName(t, detect)}</MenuItem>}
      {builtIn.map((p) => (
        <MenuItem key={p.id} value={p.id}>
          {p.name}
        </MenuItem>
      ))}
      {custom.length > 0 && <ListSubheader>{t('settings.scannerProfiles.customGroup')}</ListSubheader>}
      {custom.map((p) => (
        <MenuItem key={p.id} value={p.id}>
          {p.name}
        </MenuItem>
      ))}
    </SelectField>
  );
}

/** On a scan: a warning when its framing says it came from another scanner than the one it was read as
 * (and may have matched badly), or, with `showDetected`, which scanner "detect from the image" chose. */
export function ScannerChip({ scanner, showDetected }: { scanner?: ScanScannerDto | null; showDetected?: boolean }) {
  const { t } = useTranslation();
  if (!scanner) return null;
  if (scanner.suggestedProfileId) {
    return (
      <Tooltip
        title={t('scan.scanner.mismatchTip', {
          used: scanner.profileName,
          suggested: scanner.suggestedProfileName,
        })}
      >
        <Chip
          size="small"
          color="warning"
          variant="outlined"
          icon={<WarningAmberIcon />}
          label={t('scan.scanner.mismatchChip', { name: scanner.suggestedProfileName })}
        />
      </Tooltip>
    );
  }
  if (showDetected && scanner.detected) {
    return (
      <Tooltip title={t('scan.scanner.detectedTip')}>
        <Chip size="small" variant="outlined" label={t('scan.scanner.detectedChip', { name: scanner.profileName })} />
      </Tooltip>
    );
  }
  return null;
}
