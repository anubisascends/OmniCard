import { Chip, useTheme, type ChipProps } from '@mui/material';
import WorkspacePremiumIcon from '@mui/icons-material/WorkspacePremium';
import type { RewardLevelRefDto } from '../../api/types';

/** A customer's reward level, in the level's own colour (text picks black or white to stay readable). */
export function RewardLevelBadge({ level, size = 'small', sx }: { level: RewardLevelRefDto; size?: ChipProps['size']; sx?: ChipProps['sx'] }) {
  const theme = useTheme();
  const bg = level.badgeColor || null;
  const fg = bg ? theme.palette.getContrastText(bg) : undefined;
  return (
    <Chip
      size={size}
      icon={<WorkspacePremiumIcon />}
      label={level.name}
      variant={bg ? 'filled' : 'outlined'}
      sx={[bg ? { bgcolor: bg, color: fg, '& .MuiChip-icon': { color: fg } } : {}, ...(Array.isArray(sx) ? sx : [sx])]}
    />
  );
}
