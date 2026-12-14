import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Typography,
} from '@mui/material';
import { api } from '../../api/client';
import { useFormatters } from '../../i18n/format';
import { SealedCatalogRow } from './SealedCatalogPicker';

/**
 * Links the store's existing sealed products to the catalog in one go: for each unlinked product the
 * catalog product it most likely is (same barcode, else the closest name). The user unticks wrong
 * guesses; linked products take TCGplayer's market price from then on.
 */
export function LinkToCatalogDialog({ open, game, onClose }: { open: boolean; game?: string; onClose: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const suggestions = useQuery({
    queryKey: ['inventory-link-suggestions', game ?? null],
    queryFn: () => api.inventoryLinkSuggestions(game),
    enabled: open,
  });
  // Unticked product ids (everything starts ticked, except weak name matches).
  const [unticked, setUnticked] = useState<Set<number> | null>(null);
  const rows = suggestions.data ?? [];
  const excluded = unticked ?? new Set(rows.filter((s) => !s.byUpc && s.score < 0.75).map((s) => s.productId));
  const chosen = rows.filter((s) => !excluded.has(s.productId));

  const link = useMutation({
    mutationFn: () =>
      api.inventoryLinkBulk(chosen.map((s) => ({ productId: s.productId, tcgplayerProductId: s.candidate.productId }))),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['inventory-products'] });
      qc.invalidateQueries({ queryKey: ['inventory-valuation'] });
      qc.invalidateQueries({ queryKey: ['inventory-link-suggestions'] });
    },
  });

  const close = () => {
    setUnticked(null);
    link.reset();
    onClose();
  };

  const toggle = (productId: number) => {
    const next = new Set(excluded);
    if (next.has(productId)) next.delete(productId);
    else next.add(productId);
    setUnticked(next);
  };

  return (
    <Dialog open={open} onClose={close} fullWidth maxWidth="md">
      <DialogTitle>{t('inventory.linkDialog.title')}</DialogTitle>
      <DialogContent>
        <Typography variant="body2" color="text.secondary" gutterBottom>
          {t('inventory.linkDialog.description')}
        </Typography>
        {suggestions.isLoading ? (
          <CircularProgress size={24} />
        ) : suggestions.error ? (
          <Alert severity="error">{(suggestions.error as Error).message}</Alert>
        ) : link.isSuccess ? (
          <Alert severity="success">{t('inventory.linkDialog.done', { count: link.data.linked })}</Alert>
        ) : rows.length === 0 ? (
          <Alert severity="info">{t('inventory.linkDialog.none')}</Alert>
        ) : (
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell padding="checkbox" />
                <TableCell>{t('inventory.linkDialog.yourProduct')}</TableCell>
                <TableCell>{t('inventory.linkDialog.catalogProduct')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {rows.map((s) => (
                <TableRow key={s.productId} hover onClick={() => toggle(s.productId)} sx={{ cursor: 'pointer' }}>
                  <TableCell padding="checkbox">
                    <Checkbox size="small" checked={!excluded.has(s.productId)} />
                  </TableCell>
                  <TableCell sx={{ maxWidth: 240 }}>
                    <Typography variant="body2">{s.productName}</Typography>
                    <Stack direction="row" spacing={0.5} sx={{ mt: 0.5 }}>
                      {s.productSetCode && <Chip size="small" variant="outlined" label={s.productSetCode} />}
                      <Chip
                        size="small"
                        color={s.byUpc ? 'success' : s.score >= 0.75 ? 'default' : 'warning'}
                        label={
                          s.byUpc
                            ? t('inventory.linkDialog.sameBarcode')
                            : t('inventory.linkDialog.nameMatch', { percent: fmt.percent(s.score, 0) })
                        }
                      />
                    </Stack>
                  </TableCell>
                  <TableCell>
                    <Box sx={{ minWidth: 0 }}>
                      <SealedCatalogRow product={s.candidate} />
                    </Box>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
        {link.error && (
          <Alert severity="error" sx={{ mt: 1 }}>
            {(link.error as Error).message}
          </Alert>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={close}>{link.isSuccess ? t('common.actions.close') : t('common.actions.cancel')}</Button>
        {!link.isSuccess && (
          <Button variant="contained" disabled={chosen.length === 0 || link.isPending} onClick={() => link.mutate()}>
            {t('inventory.linkDialog.link', { count: chosen.length })}
          </Button>
        )}
      </DialogActions>
    </Dialog>
  );
}
