import { Chip, Tooltip } from '@mui/material';
import WorkspacePremiumIcon from '@mui/icons-material/WorkspacePremium';
import { useTranslation } from 'react-i18next';
import type { SlabDto } from '../../api/types';

/** "PSA 10" on a graded copy; hovering gives the certificate number and the label's wording. */
export function SlabChip({ slab, small }: { slab?: SlabDto | null; small?: boolean }) {
  const { t } = useTranslation();
  if (!slab) return null;
  const details = [
    slab.gradeDescription,
    slab.certNumber && t('slabs.certShort', { cert: slab.certNumber }),
    slab.verifiedAt ? t('slabs.verified') : t('slabs.notVerified'),
  ].filter(Boolean);
  return (
    <Tooltip title={details.join(' · ')}>
      <Chip
        size="small"
        color="info"
        variant="outlined"
        icon={small ? undefined : <WorkspacePremiumIcon />}
        sx={small ? { height: 18, fontSize: 11 } : undefined}
        label={[t(`slabs.companies.${slab.company}`), slab.grade].filter(Boolean).join(' ')}
      />
    </Tooltip>
  );
}
