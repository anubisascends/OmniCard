import { useEffect, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Autocomplete, Box, Chip, TextField, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { PreOrderableProductDto, PreOrderAllocationDto, PreOrderStatus } from '../../api/types';
import { useFormatters } from '../../i18n/format';

const STATUS_COLORS: Record<PreOrderStatus, 'default' | 'info' | 'success' | 'warning'> = {
  Waiting: 'default',
  PartlyReady: 'warning',
  Ready: 'success',
  PickedUp: 'info',
  Cancelled: 'default',
};

export function PreOrderStatusChip({ status }: { status: PreOrderStatus }) {
  const { t } = useTranslation();
  return (
    <Chip
      size="small"
      color={STATUS_COLORS[status]}
      variant={status === 'Waiting' || status === 'Cancelled' ? 'outlined' : 'filled'}
      label={t(`preorders.status.${status}`)}
    />
  );
}

/** "Alice ×2 (#1012), Bob ×1 (#1013)". */
export function useAllocationText() {
  const { t } = useTranslation();
  return (list: PreOrderAllocationDto[]) =>
    list.length === 0
      ? t('preorders.allocatedNone')
      : t('preorders.allocated', {
          list: list
            .map((a) => t('preorders.allocatedEntry', { customer: a.customerName, count: a.quantity, id: a.orderId }))
            .join(', '),
        });
}

/** A game id ("Mtg") as its display name ("Magic: The Gathering"). */
export function useGameName() {
  const games = useQuery({ queryKey: ['games'], queryFn: api.games, staleTime: Infinity });
  return (id: string | null | undefined) => (id ? (games.data?.find((g) => g.id === id)?.displayName ?? id) : null);
}

/** Search for a sealed product to pre-order (name, set code or barcode). */
export function PreOrderProductPicker({
  value,
  onChange,
  disabled,
}: {
  value: PreOrderableProductDto | null;
  onChange: (product: PreOrderableProductDto | null) => void;
  disabled?: boolean;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const gameName = useGameName();
  const [text, setText] = useState('');
  const [debounced, setDebounced] = useState('');
  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(text), 250);
    return () => window.clearTimeout(timer);
  }, [text]);
  const options = useQuery({
    queryKey: ['preorder-products-search', debounced],
    queryFn: () => api.preOrderProductSearch(debounced),
  });

  return (
    <Autocomplete
      sx={{ flex: 1, minWidth: 240 }}
      size="small"
      disabled={disabled}
      options={options.data ?? []}
      value={value}
      onChange={(_, v) => onChange(v)}
      inputValue={text}
      onInputChange={(_, v) => setText(v)}
      filterOptions={(x) => x}
      getOptionLabel={(o) => o.name}
      isOptionEqualToValue={(a, b) => a.id === b.id}
      loading={options.isFetching}
      renderOption={(props, o) => (
        <li {...props} key={o.id}>
          <Box>
            <Typography variant="body2">{o.name}</Typography>
            <Typography variant="caption" color="text.secondary">
              {[
                gameName(o.game),
                t(`inventory.categories.${o.category}`, { defaultValue: o.category }),
                o.setCode,
                o.shelfPrice != null ? fmt.money(o.shelfPrice) : null,
              ]
                .filter(Boolean)
                .join(' · ')}
            </Typography>
          </Box>
        </li>
      )}
      renderInput={(params) => (
        <TextField {...params} label={t('preorders.bookDialog.product')} placeholder={t('preorders.bookDialog.productHint')} />
      )}
    />
  );
}
