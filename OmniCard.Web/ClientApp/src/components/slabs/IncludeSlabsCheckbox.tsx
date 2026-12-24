import { useTranslation } from 'react-i18next';
import { Box, Checkbox, FormControlLabel, FormHelperText } from '@mui/material';

/** Whether a wanted card (the Buy List, a customer's buy list) also takes graded copies. */
export function IncludeSlabsCheckbox({
  checked,
  onChange,
  helperText,
}: {
  checked: boolean;
  onChange: (checked: boolean) => void;
  helperText?: string;
}) {
  const { t } = useTranslation();
  return (
    <Box>
      <FormControlLabel
        control={<Checkbox size="small" checked={checked} onChange={(e) => onChange(e.target.checked)} />}
        label={t('slabs.wanted.include')}
      />
      {helperText && checked && <FormHelperText sx={{ mt: 0 }}>{helperText}</FormHelperText>}
    </Box>
  );
}
