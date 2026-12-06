import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import { ListSubheader, MenuItem, type SxProps, type Theme } from '@mui/material';
import { api } from '../api/client';
import type { ScannerProfileDto, ScannerProfilesResponse } from '../api/types';
import { SelectField } from './SelectField';

/** The scanner profiles, shared by every scanner picker. */
export function useScannerProfiles() {
  return useQuery({ queryKey: ['scanner-profiles'], queryFn: api.scannerProfiles, staleTime: 60_000 });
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
  /** A profile id; '' = automatic (the default). */
  value: string;
  onChange: (profileId: string) => void;
  label: string;
  /** What "automatic" stands for here, e.g. the site default's name. */
  automaticLabel: string;
  disabled?: boolean;
  sx?: SxProps<Theme>;
}

/** Picks a scanner profile, or "automatic" (''), built-in profiles first, then custom ones. */
export function ScannerSelect({ value, onChange, label, automaticLabel, disabled, sx }: Props) {
  const { t } = useTranslation();
  const profiles = useScannerProfiles().data?.profiles ?? [];
  const builtIn = profiles.filter((p) => p.builtIn);
  const custom = profiles.filter((p) => !p.builtIn);
  // A remembered profile that has since been deleted reads as automatic.
  const current = profiles.some((p) => p.id === value) ? value : '';
  return (
    <SelectField
      size="small"
      label={label}
      value={current}
      disabled={disabled}
      onChange={(e) => onChange(String(e.target.value))}
      sx={sx}
    >
      <MenuItem value="">{automaticLabel}</MenuItem>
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
