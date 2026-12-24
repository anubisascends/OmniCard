import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Button } from '@mui/material';
import WorkspacePremiumIcon from '@mui/icons-material/WorkspacePremium';
import { usePermissions } from '../../context/usePermissions';
import { VerifySlabDialog } from './VerifySlabDialog';

/** "Add slab" with its dialog, for the Collection and Scan pages; nothing for someone who can't add cards.
 *  `applyBuyList` (the Scan page): a slab the Buy List wants counts off it. */
export function AddSlabButton({ applyBuyList = false }: { applyBuyList?: boolean }) {
  const { t } = useTranslation();
  const { canAny } = usePermissions();
  const [open, setOpen] = useState(false);
  if (!canAny('collection.edit', 'scan.commit')) return null;
  return (
    <>
      <Button variant="outlined" startIcon={<WorkspacePremiumIcon />} onClick={() => setOpen(true)}>
        {t('slabs.addSlab')}
      </Button>
      <VerifySlabDialog open={open} applyBuyList={applyBuyList} onClose={() => setOpen(false)} />
    </>
  );
}
