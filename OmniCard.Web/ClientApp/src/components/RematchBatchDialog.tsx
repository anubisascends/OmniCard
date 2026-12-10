import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  FormControlLabel,
} from '@mui/material';

/**
 * Confirms running a whole scan batch through matching again (after the matching has improved). By
 * default only the cards nobody has confirmed or corrected are matched again; the reviewer can widen it
 * to every card, which drops the confirmations and corrections too.
 */
export function RematchBatchDialog({
  batchName,
  open,
  busy,
  onClose,
  onConfirm,
}: {
  batchName: string;
  open: boolean;
  busy: boolean;
  onClose: () => void;
  /** `all`: every card, not only the unreviewed ones. */
  onConfirm: (all: boolean) => void;
}) {
  const { t } = useTranslation();
  const [all, setAll] = useState(false);
  useEffect(() => {
    if (open) setAll(false);
  }, [open]);

  return (
    <Dialog open={open} onClose={onClose}>
      <DialogTitle>{t('scan.batches.rematchTitle', { name: batchName })}</DialogTitle>
      <DialogContent>
        <DialogContentText>{t('scan.batches.rematchBody')}</DialogContentText>
        <FormControlLabel
          sx={{ mt: 1 }}
          control={<Checkbox checked={all} onChange={(e) => setAll(e.target.checked)} />}
          label={t('scan.batches.rematchAll')}
        />
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={busy} onClick={() => onConfirm(all)}>
          {t('scan.batches.rematch')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
