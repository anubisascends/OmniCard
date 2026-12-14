import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  CircularProgress,
  IconButton,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Tooltip,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import DeleteIcon from '@mui/icons-material/Delete';
import { api } from '../../api/client';
import type { SupplierDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useFormatters } from '../../i18n/format';
import { SupplierDialog } from './SupplierDialog';

/** Purchasing ▸ Suppliers: the distributors you order from (shared by every site). */
export function SuppliersTab() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const manage = can('purchasing.manage');
  const suppliers = useQuery({ queryKey: ['purchasing-suppliers'], queryFn: api.purchasingSuppliers });
  const [dialog, setDialog] = useState<{ open: boolean; supplier: SupplierDto | null }>({ open: false, supplier: null });
  const remove = useMutation({
    mutationFn: (id: number) => api.purchasingSupplierDelete(id),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['purchasing-suppliers'] }),
  });

  return (
    <Box>
      {manage && (
        <Stack direction="row" sx={{ mb: 2 }}>
          <Button variant="contained" startIcon={<AddIcon />} onClick={() => setDialog({ open: true, supplier: null })}>
            {t('purchasing.suppliers.add')}
          </Button>
        </Stack>
      )}
      {remove.error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => remove.reset()}>
          {(remove.error as Error).message}
        </Alert>
      )}
      {suppliers.isLoading ? (
        <CircularProgress size={24} />
      ) : !suppliers.data?.length ? (
        <Typography color="text.secondary">{t('purchasing.suppliers.empty')}</Typography>
      ) : (
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell>{t('purchasing.suppliers.columns.name')}</TableCell>
              <TableCell>{t('purchasing.suppliers.columns.contact')}</TableCell>
              <TableCell>{t('purchasing.suppliers.columns.account')}</TableCell>
              <TableCell align="right">{t('purchasing.suppliers.columns.openOrders')}</TableCell>
              {manage && <TableCell />}
            </TableRow>
          </TableHead>
          <TableBody>
            {suppliers.data.map((s) => (
              <TableRow
                key={s.id}
                hover
                sx={{ cursor: manage ? 'pointer' : undefined }}
                onClick={() => manage && setDialog({ open: true, supplier: s })}
              >
                <TableCell>
                  <Typography variant="body2" fontWeight={500}>
                    {s.name}
                  </Typography>
                  {s.notes && (
                    <Typography variant="caption" color="text.secondary">
                      {s.notes}
                    </Typography>
                  )}
                </TableCell>
                <TableCell>
                  {[s.contactName, s.email, s.phone].filter(Boolean).map((v) => (
                    <Typography key={v} variant="body2">
                      {v}
                    </Typography>
                  ))}
                </TableCell>
                <TableCell>{s.accountNumber}</TableCell>
                <TableCell align="right">{fmt.number(s.openOrders)}</TableCell>
                {manage && (
                  <TableCell align="right" onClick={(e) => e.stopPropagation()}>
                    <Tooltip title={t('purchasing.suppliers.delete')}>
                      <IconButton
                        size="small"
                        aria-label={t('purchasing.suppliers.delete')}
                        onClick={() => {
                          if (confirm(t('purchasing.suppliers.confirmDelete', { name: s.name }))) remove.mutate(s.id);
                        }}
                      >
                        <DeleteIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  </TableCell>
                )}
              </TableRow>
            ))}
          </TableBody>
        </Table>
      )}
      <SupplierDialog
        open={dialog.open}
        initial={dialog.supplier}
        onClose={() => setDialog({ open: false, supplier: null })}
      />
    </Box>
  );
}
