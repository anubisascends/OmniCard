import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  CircularProgress,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Tooltip,
  Typography,
} from '@mui/material';
import ShoppingCartIcon from '@mui/icons-material/ShoppingCart';
import { api } from '../../api/client';
import type { LowStockRowDto, ReorderResultDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useSite } from '../../context/SiteContext';
import { useGame } from '../../context/GameContext';
import { useFormatters } from '../../i18n/format';

const rowKey = (r: LowStockRowDto) => `${r.productId}:${r.siteId}`;

/** Purchasing ▸ Low stock: sealed products at or below their reorder level, and Reorder to draft orders. */
export function LowStockTab() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const navigate = useNavigate();
  const { can } = usePermissions();
  const manage = can('purchasing.manage');
  const { siteId, multiSite } = useSite();
  const { game } = useGame();
  const rows = useQuery({
    queryKey: ['purchasing-low-stock', siteId ?? null, game ?? null],
    queryFn: () => api.lowStock(siteId, game || undefined),
  });
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [result, setResult] = useState<ReorderResultDto | null>(null);

  const orderable = (rows.data ?? []).filter((r) => r.suggested > 0);
  const picked = orderable.filter((r) => selected.has(rowKey(r)));
  const reorder = useMutation({
    mutationFn: () =>
      // Nothing ticked = everything shown that needs ordering.
      api.reorder(siteId, (picked.length ? picked : orderable).map((r) => ({ productId: r.productId, siteId: r.siteId }))),
    onSuccess: (res) => {
      setResult(res);
      setSelected(new Set());
      qc.invalidateQueries({ queryKey: ['purchasing-low-stock'] });
      qc.invalidateQueries({ queryKey: ['purchase-orders'] });
    },
  });
  const toggle = (key: string) =>
    setSelected((s) => {
      const next = new Set(s);
      if (next.has(key)) next.delete(key);
      else next.add(key);
      return next;
    });

  return (
    <Box>
      <Stack direction="row" spacing={2} alignItems="center" sx={{ mb: 2 }} flexWrap="wrap" useFlexGap>
        <Typography variant="body2" color="text.secondary" sx={{ flex: 1, minWidth: 240 }}>
          {t('purchasing.lowStock.intro')}
        </Typography>
        {manage && (
          <Tooltip title={t('purchasing.lowStock.reorderHint')}>
            <span>
              <Button
                variant="contained"
                startIcon={<ShoppingCartIcon />}
                disabled={orderable.length === 0 || reorder.isPending}
                onClick={() => reorder.mutate()}
              >
                {picked.length
                  ? t('purchasing.lowStock.reorderSelected', { count: picked.length })
                  : t('purchasing.lowStock.reorder')}
              </Button>
            </span>
          </Tooltip>
        )}
      </Stack>

      {reorder.error && (
        <Alert severity="error" sx={{ mb: 2 }}>
          {(reorder.error as Error).message}
        </Alert>
      )}
      {result && (
        <Alert
          severity={result.lines ? 'success' : 'info'}
          sx={{ mb: 2 }}
          onClose={() => setResult(null)}
          action={
            result.orderIds.length > 0 && (
              <Button
                color="inherit"
                size="small"
                onClick={() =>
                  navigate(
                    result.orderIds.length === 1 ? `/purchasing/orders/${result.orderIds[0]}` : '/purchasing?tab=orders',
                  )
                }
              >
                {t('purchasing.lowStock.openDrafts')}
              </Button>
            )
          }
        >
          {result.lines
            ? t('purchasing.lowStock.result', {
                lines: fmt.number(result.lines),
                orders: fmt.number(result.orderIds.length),
              })
            : t('purchasing.lowStock.resultNone')}
          {result.noSupplier.length > 0 && (
            <Typography variant="body2" sx={{ mt: 0.5 }}>
              {t('purchasing.lowStock.resultNoSupplier', { names: result.noSupplier.join(', ') })}
            </Typography>
          )}
        </Alert>
      )}

      {rows.isLoading ? (
        <CircularProgress size={24} />
      ) : !rows.data?.length ? (
        <Typography color="text.secondary">{t('purchasing.lowStock.empty')}</Typography>
      ) : (
        <Box sx={{ overflowX: 'auto' }}>
          <Table size="small">
            <TableHead>
              <TableRow>
                {manage && <TableCell padding="checkbox" />}
                <TableCell>{t('purchasing.lowStock.columns.product')}</TableCell>
                {multiSite && <TableCell>{t('purchasing.lowStock.columns.site')}</TableCell>}
                <TableCell align="right">{t('purchasing.lowStock.columns.onHand')}</TableCell>
                <TableCell align="right">{t('purchasing.lowStock.columns.preOrdered')}</TableCell>
                <TableCell align="right">{t('purchasing.lowStock.columns.onOrder')}</TableCell>
                <TableCell align="right">{t('purchasing.lowStock.columns.reorderAt')}</TableCell>
                <TableCell align="right">{t('purchasing.lowStock.columns.orderUpTo')}</TableCell>
                <TableCell align="right">{t('purchasing.lowStock.columns.suggested')}</TableCell>
                <TableCell>{t('purchasing.lowStock.columns.supplier')}</TableCell>
                <TableCell align="right">{t('purchasing.lowStock.columns.lastCost')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {rows.data.map((r) => (
                <TableRow key={rowKey(r)} hover>
                  {manage && (
                    <TableCell padding="checkbox">
                      <Checkbox
                        size="small"
                        checked={selected.has(rowKey(r))}
                        disabled={r.suggested === 0}
                        onChange={() => toggle(rowKey(r))}
                      />
                    </TableCell>
                  )}
                  <TableCell>
                    <Typography variant="body2" fontWeight={500}>
                      {r.name}
                    </Typography>
                    <Typography variant="caption" color="text.secondary">
                      {[r.game, t(`inventory.categories.${r.category}`, { defaultValue: r.category }), r.setCode]
                        .filter(Boolean)
                        .join(' · ')}
                    </Typography>
                  </TableCell>
                  {multiSite && <TableCell>{r.siteName}</TableCell>}
                  <TableCell align="right">
                    <Typography variant="body2" color={r.onHand === 0 ? 'error' : undefined} fontWeight={500}>
                      {fmt.number(r.onHand)}
                    </Typography>
                  </TableCell>
                  <TableCell align="right">{r.preOrdered ? fmt.number(r.preOrdered) : ''}</TableCell>
                  <TableCell align="right">{fmt.number(r.onOrder)}</TableCell>
                  <TableCell align="right">{fmt.number(r.reorderAt)}</TableCell>
                  <TableCell align="right">{fmt.number(r.orderUpTo)}</TableCell>
                  <TableCell align="right">
                    <Typography variant="body2" fontWeight={600}>
                      {fmt.number(r.suggested)}
                    </Typography>
                  </TableCell>
                  <TableCell>
                    {r.supplierName ?? (
                      <Typography variant="body2" color="warning.main">
                        {t('purchasing.lowStock.noSupplier')}
                      </Typography>
                    )}
                  </TableCell>
                  <TableCell align="right">{r.lastUnitCost != null ? fmt.money(r.lastUnitCost) : ''}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </Box>
      )}
    </Box>
  );
}
