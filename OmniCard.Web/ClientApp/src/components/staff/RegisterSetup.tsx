import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  TextField,
} from '@mui/material';
import PointOfSaleIcon from '@mui/icons-material/PointOfSale';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import { usePermissions } from '../../context/usePermissions';

/**
 * On the Counter page: an admin makes this browser a register (it then shows the PIN pad, takes PIN sign-ins and
 * manager approvals, and locks when idle), or stops it being one. Everyone else sees the register's name.
 */
export function RegisterSetupButton({ siteId, atRegister }: { siteId: number; atRegister: boolean }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const { isAdmin } = usePermissions();
  const auth = useQuery({ queryKey: ['auth-status'], queryFn: api.authStatus });
  const register = auth.data?.register;
  const pinSession = !!auth.data?.pinSession;
  const [open, setOpen] = useState(false);
  const [name, setName] = useState('');

  const refresh = () => void qc.invalidateQueries({ queryKey: ['auth-status'] });
  const enroll = useMutation({
    mutationFn: () => api.registerEnroll(name.trim() || t('staff.register.defaultName'), siteId),
    onSuccess: () => {
      setOpen(false);
      refresh();
    },
  });
  const leave = useMutation({
    mutationFn: api.registerLeave,
    onSuccess: () => {
      setOpen(false);
      refresh();
    },
  });

  if (atRegister && register) {
    return (
      <>
        <Chip
          icon={<PointOfSaleIcon />}
          label={t('staff.register.chip', { name: register.name })}
          onClick={isAdmin && !pinSession ? () => setOpen(true) : undefined}
          variant="outlined"
        />
        <Dialog open={open} onClose={() => setOpen(false)} maxWidth="xs" fullWidth>
          <DialogTitle>{register.name}</DialogTitle>
          <DialogContent>
            <DialogContentText>{t('staff.register.leaveHint')}</DialogContentText>
            {leave.error && <Alert severity="error">{(leave.error as Error).message}</Alert>}
          </DialogContent>
          <DialogActions>
            <Button onClick={() => setOpen(false)}>{t('common.actions.close')}</Button>
            <Button color="error" disabled={leave.isPending} onClick={() => leave.mutate()}>
              {t('staff.register.leave')}
            </Button>
          </DialogActions>
        </Dialog>
      </>
    );
  }
  if (!isAdmin || pinSession) return null;

  return (
    <>
      <Button startIcon={<PointOfSaleIcon />} onClick={() => setOpen(true)}>
        {t('staff.register.setUp')}
      </Button>
      <Dialog open={open} onClose={() => setOpen(false)} maxWidth="xs" fullWidth>
        <DialogTitle>{t('staff.register.setUpTitle')}</DialogTitle>
        <DialogContent>
          <DialogContentText sx={{ mb: 2 }}>{t('staff.register.setUpHint')}</DialogContentText>
          <TextField
            autoFocus
            fullWidth
            size="small"
            label={t('staff.register.name')}
            placeholder={t('staff.register.defaultName')}
            value={name}
            onChange={(e) => setName(e.target.value)}
            slotProps={{ htmlInput: { maxLength: 60 } }}
          />
          {enroll.error && (
            <Alert severity="error" sx={{ mt: 2 }}>
              {(enroll.error as Error).message}
            </Alert>
          )}
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setOpen(false)}>{t('common.actions.cancel')}</Button>
          <Button variant="contained" disabled={enroll.isPending} onClick={() => enroll.mutate()}>
            {t('staff.register.setUpConfirm')}
          </Button>
        </DialogActions>
      </Dialog>
    </>
  );
}
