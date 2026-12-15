import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  MenuItem,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import { api } from '../../api/client';
import type { ReorderPointDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useSite } from '../../context/SiteContext';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';

/** A sealed product's reorder levels, one row per site the user can see (Inventory ▸ product drawer). */
export function ReorderPointsSection({ productId }: { productId: number }) {
  const { t } = useTranslation();
  const { can } = usePermissions();
  const { sites, multiSite } = useSite();
  const manage = can('purchasing.manage');
  const points = useQuery({ queryKey: ['reorder-points', productId], queryFn: () => api.reorderPoints(productId) });
  const suppliers = useQuery({ queryKey: ['purchasing-suppliers'], queryFn: api.purchasingSuppliers, enabled: manage });
  const writable = (siteId: number) => manage && sites.some((s) => s.id === siteId && s.access === 'Write');

  return (
    <Box>
      <Typography variant="subtitle1">{t('purchasing.reorderPoints.title')}</Typography>
      <Typography variant="caption" color="text.secondary" component="p" sx={{ mb: 1 }}>
        {t('purchasing.reorderPoints.hint')}
      </Typography>
      {points.isLoading || !points.data ? (
        <CircularProgress size={20} />
      ) : (
        <Stack spacing={1.5}>
          {points.data.map((p) => (
            <ReorderPointRow
              key={p.siteId}
              productId={productId}
              point={p}
              showSite={multiSite}
              editable={writable(p.siteId)}
              suppliers={suppliers.data ?? []}
            />
          ))}
        </Stack>
      )}
    </Box>
  );
}

function ReorderPointRow({
  productId,
  point,
  showSite,
  editable,
  suppliers,
}: {
  productId: number;
  point: ReorderPointDto;
  showSite: boolean;
  editable: boolean;
  suppliers: { id: number; name: string }[];
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const [reorderAt, setReorderAt] = useState(point.reorderAt ?? 0);
  const [orderUpTo, setOrderUpTo] = useState(point.orderUpTo ?? Math.max(1, (point.reorderAt ?? 0) + 1));
  const [supplierId, setSupplierId] = useState<number | ''>(point.supplierId ?? '');
  const watched = point.reorderAt != null;
  const low = watched && point.onHand <= (point.reorderAt ?? 0);
  const dirty =
    !watched ||
    reorderAt !== point.reorderAt ||
    orderUpTo !== point.orderUpTo ||
    (supplierId || null) !== (point.supplierId ?? null);
  const invalid = orderUpTo <= reorderAt;

  const save = useMutation({
    mutationFn: (clear: boolean) =>
      api.reorderPointSet(
        productId,
        point.siteId,
        clear ? null : { reorderAt, orderUpTo, supplierId: supplierId === '' ? null : supplierId },
      ),
    onSuccess: (rows) => {
      qc.setQueryData(['reorder-points', productId], rows);
      qc.invalidateQueries({ queryKey: ['purchasing-low-stock'] });
      const fresh = rows.find((r) => r.siteId === point.siteId);
      if (fresh && fresh.reorderAt == null) {
        setReorderAt(0);
        setOrderUpTo(1);
        setSupplierId('');
      }
    },
  });

  return (
    <Box sx={{ border: 1, borderColor: 'divider', borderRadius: 1, p: 1.5 }}>
      <Stack direction="row" spacing={1} alignItems="center" sx={{ mb: 1 }}>
        <Typography variant="body2" fontWeight={500} sx={{ flex: 1 }}>
          {showSite ? point.siteName : null}
          <Typography component="span" variant="body2" color="text.secondary" sx={{ ml: showSite ? 1 : 0 }}>
            {t('purchasing.reorderPoints.onHand')}: {fmt.number(point.onHand)} · {t('purchasing.reorderPoints.onOrder')}:{' '}
            {fmt.number(point.onOrder)}
          </Typography>
        </Typography>
        {low ? (
          <Chip size="small" color="warning" label={t('purchasing.reorderPoints.low')} />
        ) : (
          !watched && <Chip size="small" variant="outlined" label={t('purchasing.reorderPoints.notSet')} />
        )}
      </Stack>
      {editable ? (
        <>
          <Stack direction="row" spacing={1}>
            <TextField
              size="small"
              type="number"
              label={t('purchasing.reorderPoints.reorderAt')}
              value={reorderAt}
              onChange={(e) => setReorderAt(Math.max(0, Math.floor(Number(e.target.value) || 0)))}
              slotProps={{ htmlInput: { min: 0 } }}
            />
            <TextField
              size="small"
              type="number"
              label={t('purchasing.reorderPoints.orderUpTo')}
              value={orderUpTo}
              onChange={(e) => setOrderUpTo(Math.max(1, Math.floor(Number(e.target.value) || 1)))}
              error={invalid}
              helperText={invalid ? t('purchasing.reorderPoints.orderUpToError') : undefined}
              slotProps={{ htmlInput: { min: 1 } }}
            />
          </Stack>
          <SelectField
            size="small"
            label={t('purchasing.reorderPoints.supplier')}
            value={supplierId}
            onChange={(e) => setSupplierId(e.target.value === '' ? '' : Number(e.target.value))}
            fullWidth
            sx={{ mt: 1 }}
            slotProps={{ inputLabel: { shrink: true }, select: { displayEmpty: true } }}
          >
            <MenuItem value="">{t('purchasing.reorderPoints.lastSupplier')}</MenuItem>
            {suppliers.map((s) => (
              <MenuItem key={s.id} value={s.id}>
                {s.name}
              </MenuItem>
            ))}
          </SelectField>
          <Stack direction="row" spacing={1} justifyContent="flex-end" sx={{ mt: 1 }}>
            {watched && (
              <Button size="small" color="inherit" disabled={save.isPending} onClick={() => save.mutate(true)}>
                {t('purchasing.reorderPoints.clear')}
              </Button>
            )}
            <Button size="small" variant="contained" disabled={!dirty || invalid || save.isPending} onClick={() => save.mutate(false)}>
              {t('purchasing.reorderPoints.set')}
            </Button>
          </Stack>
          {save.error && (
            <Alert severity="error" sx={{ mt: 1 }}>
              {(save.error as Error).message}
            </Alert>
          )}
        </>
      ) : (
        watched && (
          <Typography variant="body2">
            {t('purchasing.reorderPoints.reorderAt')}: {fmt.number(point.reorderAt)} · {t('purchasing.reorderPoints.orderUpTo')}:{' '}
            {fmt.number(point.orderUpTo)}
            {point.supplierName ? ` · ${point.supplierName}` : ''}
          </Typography>
        )
      )}
    </Box>
  );
}
