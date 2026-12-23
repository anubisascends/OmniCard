import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Button,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  MenuItem,
  Stack,
  Switch,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import LinkIcon from '@mui/icons-material/Link';
import LinkOffIcon from '@mui/icons-material/LinkOff';
import TravelExploreIcon from '@mui/icons-material/TravelExplore';
import { api, ApiError, type ProductFields } from '../../api/client';
import type { ProductDto, SealedCatalogProductDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { GameSelector } from '../GameSelector';
import { SealedCatalogPicker, SealedCatalogRow } from './SealedCatalogPicker';
import { CATEGORIES, RETAIL_CATEGORIES, departmentKeyFor, enterSaves, isSealedTcg, parseBarcodeList } from '../../lib/inventoryModel';

/** The product that already is an item (same catalog product, barcode or SKU), from a 409 on save. */
interface DuplicateProduct {
  duplicateProductId: number;
  duplicateName: string;
  duplicateGame: string | null;
}

/** A saved product, as the page needs it to show it (even when a filter hides it). */
export interface SavedProduct {
  id: number;
  name: string;
  game: string | null;
}

function emptyFields(defaultGame: string | null, upc?: string | null, sku?: string | null): ProductFields {
  return {
    game: defaultGame,
    category: 'Box',
    retailCategory: 'SealedTcg',
    name: '',
    upc: upc ?? '',
    sku: sku ?? '',
    departmentId: null,
    isTaxable: true,
  };
}

/**
 * Inventory's product editor: a TCG sealed product (game, packaging type, set, linked to the sealed catalog) or a
 * general retail product (supplies, board games, snacks…: no game needed), with its barcodes, SKU, brand, prices,
 * department and taxability. Opened with `initialBarcode` (an unknown barcode scanned at Receive) it fills the barcode
 * in and looks it up in the sealed catalog and a barcode database, filling only what's still blank; `saveAndAddLot`
 * makes the main button "Save & add lot" (the page then opens Add lot for the new product).
 */
export function ProductDialog({
  open,
  initial,
  defaultGame,
  initialBarcode,
  initialSku,
  saveAndAddLot = false,
  onClose,
  onSaved,
  onOpenExisting,
}: {
  open: boolean;
  initial: ProductDto | null;
  /** A new product's game (null = none, e.g. the list shows general retail). */
  defaultGame: string | null;
  /** A new product's barcode (scanned at Receive): filled in and looked up. */
  initialBarcode?: string | null;
  /** A new product's SKU (a code that isn't a barcode, typed at Receive). */
  initialSku?: string | null;
  saveAndAddLot?: boolean;
  onClose: () => void;
  /** After a save: the product as saved (`created` = the new product, when one was made). */
  onSaved?: (product: SavedProduct, created?: ProductDto) => void;
  /** The user chose to open the product that already is this item. */
  onOpenExisting?: (product: SavedProduct) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const departments = useQuery({ queryKey: ['departments'], queryFn: () => api.departments(), enabled: open });
  const [fields, setFields] = useState<ProductFields>(emptyFields(defaultGame));
  const [alternatesText, setAlternatesText] = useState('');
  const [picking, setPicking] = useState(false);
  // The catalog product picked in this dialog (for its picture and price); an already linked product
  // shows its own stored picture and price until another is picked.
  const [picked, setPicked] = useState<SealedCatalogProductDto | null>(null);
  // The user picked a department themselves: changing the category no longer suggests one.
  const departmentTouched = useRef(false);

  // Start fresh each time the dialog opens (a new one starts empty, not with the last one's fields).
  const [wasOpen, setWasOpen] = useState(false);
  if (open !== wasOpen) setWasOpen(open);
  if (open && !wasOpen) {
    setFields(
      initial
        ? {
            game: initial.game,
            category: CATEGORIES.includes(initial.category as (typeof CATEGORIES)[number]) ? initial.category : 'Other',
            retailCategory: initial.retailCategory || 'SealedTcg',
            name: initial.name,
            setName: initial.setName ?? '',
            setCode: initial.setCode ?? '',
            upc: initial.upc ?? '',
            sku: initial.sku ?? '',
            brand: initial.brand ?? '',
            isTaxable: initial.isTaxable ?? true,
            lastMarketPrice: initial.lastMarketPrice ?? null,
            tcgplayerProductId: initial.tcgplayerProductId ?? null,
            sellPrice: initial.sellPrice ?? null,
            sellPriceLocked: initial.sellPriceLocked ?? false,
            departmentId: initial.departmentId ?? null,
          }
        : emptyFields(defaultGame, initialBarcode, initialSku),
    );
    setAlternatesText((initial?.alternateBarcodes ?? []).join(', '));
    setPicked(null);
    departmentTouched.current = initial != null;
  }

  const sealed = isSealedTcg(fields.retailCategory);

  // Picking a catalog product links it: a new product takes its name and type too; set details and
  // barcode fill only what's blank (the server does the same).
  // A scanned barcode is the one on the box in hand, so it beats the catalog's (TCGplayer may list another
  // printing's barcode, or none).
  const applyPick = (p: SealedCatalogProductDto, scannedUpc?: string) => {
    setPicked(p);
    setFields((f) => ({
      ...f,
      game: p.game,
      retailCategory: 'SealedTcg',
      tcgplayerProductId: p.productId,
      name: initial && f.name.trim() ? f.name : p.name,
      category: initial ? f.category : CATEGORIES.includes(p.category as (typeof CATEGORIES)[number]) ? p.category : 'Other',
      setName: f.setName?.trim() ? f.setName : p.setName,
      setCode: f.setCode?.trim() ? f.setCode : p.setCode,
      upc: scannedUpc ?? (f.upc?.trim() ? f.upc : (p.upc ?? '')),
      lastMarketPrice: p.marketPrice ?? f.lastMarketPrice,
    }));
  };

  // A barcode scanned at Receive: what the sealed catalog or a barcode database knows about it.
  const lookupCode = open && !initial && initialBarcode && /^\d{6,}$/.test(initialBarcode) ? initialBarcode : null;
  const enrich = useQuery({
    queryKey: ['inventory-upc-enrich', lookupCode],
    queryFn: () => api.inventoryUpcLookup(lookupCode!),
    enabled: lookupCode != null,
    staleTime: 5 * 60_000,
    retry: false,
  });
  const enrichedFor = useRef<string | null>(null);
  useEffect(() => {
    const data = enrich.data;
    if (!open || !data || !lookupCode || enrichedFor.current === lookupCode) return;
    enrichedFor.current = lookupCode;
    if (data.exact.length === 1) {
      applyPick(data.exact[0], lookupCode);
      return;
    }
    // Only blanks are filled: whatever the user typed meanwhile stays.
    setFields((f) => ({
      ...f,
      name: f.name.trim() ? f.name : (data.title ?? ''),
      brand: f.brand?.trim() ? f.brand : (data.brand ?? ''),
    }));
    // applyPick only reads stable setters.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [enrich.data, open, lookupCode]);
  if (!open && enrichedFor.current) enrichedFor.current = null;

  const linked = fields.tcgplayerProductId != null;
  // A product without a department sells under its category's (sealed product: TCG Sealed).
  const defaultDepartment = departments.data?.find((d) => d.systemKey === (fields.category === 'Single' ? 'tcg_singles' : 'tcg_sealed'));
  const linkedPrice = picked ? picked.marketPrice : initial?.lastMarketPrice;
  const linkedUpdated = picked ? picked.priceUpdatedAt : initial?.priceUpdatedAt;

  const setRetailCategory = (retailCategory: string) =>
    setFields((f) => {
      const next: ProductFields = { ...f, retailCategory };
      if (!isSealedTcg(retailCategory)) {
        // General retail has no packaging type, set or catalog link.
        next.category = 'Other';
        next.tcgplayerProductId = null;
      } else if (!f.game) {
        next.game = defaultGame;
      }
      // Suggest the department the category usually sells under, until the user picks one.
      if (!departmentTouched.current && departments.data) {
        const match = departments.data.find((d) => d.isActive && d.systemKey === departmentKeyFor(retailCategory));
        next.departmentId = match && match.systemKey !== 'tcg_sealed' ? match.id : null;
      }
      return next;
    });

  const save = useMutation({
    mutationFn: async (): Promise<{ saved: SavedProduct; created?: ProductDto }> => {
      const body: ProductFields = {
        ...fields,
        game: fields.game || null,
        alternateBarcodes: parseBarcodeList(alternatesText, fields.upc),
      };
      if (initial) {
        await api.inventoryProductUpdate(initial.id, body);
        return { saved: { id: initial.id, name: fields.name.trim(), game: body.game } };
      }
      const created = await api.inventoryProductCreate(body);
      return { saved: { id: created.id, name: created.name, game: created.game }, created };
    },
    onSuccess: ({ saved, created }) => {
      qc.invalidateQueries({ queryKey: ['inventory-products'] });
      qc.invalidateQueries({ queryKey: ['inventory-valuation'] });
      onClose();
      onSaved?.(saved, created);
    },
  });
  const duplicate =
    save.error instanceof ApiError && save.error.status === 409
      ? ((save.error.body as DuplicateProduct | undefined) ?? null)
      : null;
  const needsGame = sealed && !fields.game;

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{initial ? t('inventory.productDialog.editTitle') : t('inventory.productDialog.newTitle')}</DialogTitle>
      <DialogContent>
        <Stack
                    spacing={2}
          sx={{ mt: 1 }}
          onKeyDown={(e) => {
            if (enterSaves(e) && fields.name.trim() && !needsGame && !save.isPending) {
              e.preventDefault();
              save.mutate();
            }
          }}
        >
          {lookupCode && enrich.isFetching && (
            <Stack direction="row" spacing={1} alignItems="center">
              <CircularProgress size={16} />
              <Typography variant="body2" color="text.secondary">
                {t('inventory.productDialog.lookingUp', { code: lookupCode })}
              </Typography>
            </Stack>
          )}
          {lookupCode && enrich.data && !enrich.isFetching && enrich.data.exact.length !== 1 && (
            <Alert severity={enrich.data.title ? 'info' : 'warning'}>
              {enrich.data.title
                ? t('inventory.productDialog.barcodeKnownAs', { title: enrich.data.title })
                : t('inventory.productDialog.barcodeUnknown')}
            </Alert>
          )}
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
            <SelectField
              label={t('inventory.productDialog.retailCategory')}
              value={fields.retailCategory ?? 'SealedTcg'}
              onChange={(e) => setRetailCategory(String(e.target.value))}
              fullWidth
            >
              {RETAIL_CATEGORIES.map((c) => (
                <MenuItem key={c} value={c}>
                  {t(`inventory.retailCategories.${c}`)}
                </MenuItem>
              ))}
            </SelectField>
            <GameSelector
              label={t('common.labels.game')}
              value={fields.game ?? ''}
              onChange={(v) => setFields((f) => ({ ...f, game: v || null }))}
              options={sealed ? [] : [{ value: '', label: t('inventory.noGame'), italic: true }]}
              required={sealed}
              error={needsGame && save.isError}
              helperText={sealed ? undefined : t('inventory.productDialog.gameOptional')}
              fullWidth
            />
          </Stack>
          {sealed &&
            (linked ? (
              <Alert
                severity="success"
                icon={<LinkIcon />}
                action={
                  <Stack direction="row" spacing={0.5}>
                    <Button size="small" color="inherit" onClick={() => setPicking(true)}>
                      {t('inventory.productDialog.change')}
                    </Button>
                    <Button
                      size="small"
                      color="inherit"
                      startIcon={<LinkOffIcon />}
                      onClick={() => {
                        setPicked(null);
                        setFields((f) => ({ ...f, tcgplayerProductId: null }));
                      }}
                    >
                      {t('inventory.productDialog.unlink')}
                    </Button>
                  </Stack>
                }
              >
                {picked ? (
                  <SealedCatalogRow product={picked} />
                ) : (
                  <Typography variant="body2">{t('inventory.productDialog.linkedToCatalog')}</Typography>
                )}
              </Alert>
            ) : (
              <Button
                variant="outlined"
                startIcon={<TravelExploreIcon />}
                onClick={() => setPicking(true)}
                sx={{ alignSelf: 'flex-start' }}
              >
                {t('inventory.productDialog.findInCatalog')}
              </Button>
            ))}
          <TextField
            label={t('common.labels.name')}
            required
            value={fields.name}
            onChange={(e) => setFields((f) => ({ ...f, name: e.target.value }))}
            autoFocus
          />
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
            <TextField
              label={t('inventory.productDialog.brand')}
              value={fields.brand ?? ''}
              onChange={(e) => setFields((f) => ({ ...f, brand: e.target.value }))}
              fullWidth
            />
            {sealed && (
              <SelectField
                label={t('common.labels.type')}
                value={fields.category}
                onChange={(e) => setFields((f) => ({ ...f, category: String(e.target.value) }))}
                sx={{ minWidth: 140 }}
              >
                {CATEGORIES.map((c) => (
                  <MenuItem key={c} value={c}>
                    {t(`inventory.categories.${c}`)}
                  </MenuItem>
                ))}
              </SelectField>
            )}
          </Stack>
          {sealed && (
            <Stack direction="row" spacing={2}>
              <TextField
                label={t('inventory.productDialog.setName')}
                value={fields.setName ?? ''}
                onChange={(e) => setFields((f) => ({ ...f, setName: e.target.value }))}
                fullWidth
              />
              <TextField
                label={t('inventory.productDialog.setCode')}
                value={fields.setCode ?? ''}
                onChange={(e) => setFields((f) => ({ ...f, setCode: e.target.value }))}
                sx={{ width: 120 }}
              />
            </Stack>
          )}
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
            <TextField
              label={t('inventory.productDialog.upc')}
              value={fields.upc ?? ''}
              onChange={(e) => setFields((f) => ({ ...f, upc: e.target.value }))}
              helperText={t('inventory.productDialog.upcHelp')}
              fullWidth
            />
            <TextField
              label={t('inventory.productDialog.sku')}
              value={fields.sku ?? ''}
              onChange={(e) => setFields((f) => ({ ...f, sku: e.target.value }))}
              helperText={t('inventory.productDialog.skuHelp')}
              slotProps={{ htmlInput: { maxLength: 64 } }}
              fullWidth
            />
          </Stack>
          <TextField
            label={t('inventory.productDialog.alternateBarcodes')}
            value={alternatesText}
            onChange={(e) => setAlternatesText(e.target.value)}
            helperText={t('inventory.productDialog.alternateBarcodesHelp')}
          />
          <SelectField
            label={t('inventory.productDialog.department')}
            value={fields.departmentId ?? ''}
            onChange={(e) => {
              departmentTouched.current = true;
              setFields((f) => ({
                ...f,
                departmentId: e.target.value === '' || e.target.value == null ? null : Number(e.target.value),
              }));
            }}
            helperText={t('inventory.productDialog.departmentHelp')}
            fullWidth
          >
            <MenuItem value="">{t('inventory.productDialog.departmentDefault', { name: defaultDepartment?.name ?? '' })}</MenuItem>
            {(departments.data ?? [])
              .filter((d) => d.isActive || d.id === fields.departmentId)
              .map((d) => (
                <MenuItem key={d.id} value={d.id}>
                  {d.isActive ? d.name : t('inventory.productDialog.departmentArchived', { name: d.name })}
                </MenuItem>
              ))}
          </SelectField>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
            <TextField
              label={t('inventory.productDialog.shelfPrice')}
              type="number"
              value={fields.sellPrice ?? ''}
              onChange={(e) =>
                // A shelf price typed in is kept by reprices.
                setFields((f) => ({
                  ...f,
                  sellPrice: e.target.value === '' ? null : Number(e.target.value),
                  sellPriceLocked: e.target.value !== '',
                }))
              }
              helperText={t('inventory.productDialog.shelfPriceHelp')}
              slotProps={{ htmlInput: { min: 0, step: 0.01 } }}
              fullWidth
            />
            {linked ? (
              <TextField
                label={t('common.labels.marketPrice')}
                value={linkedPrice != null ? fmt.money(linkedPrice) : ''}
                helperText={
                  linkedUpdated
                    ? t('inventory.productDialog.fromCatalogOn', { date: fmt.date(linkedUpdated) })
                    : t('inventory.productDialog.fromCatalog')
                }
                slotProps={{ input: { readOnly: true } }}
                sx={{ minWidth: 160 }}
              />
            ) : (
              <TextField
                label={t('common.labels.marketPrice')}
                type="number"
                value={fields.lastMarketPrice ?? ''}
                onChange={(e) =>
                  setFields((f) => ({ ...f, lastMarketPrice: e.target.value === '' ? null : Number(e.target.value) }))
                }
                sx={{ minWidth: 160 }}
              />
            )}
          </Stack>
          <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap>
            {fields.sellPrice != null && (
              <Tooltip describeChild title={t('sales.pricing.lockHint')}>
                <FormControlLabel
                  control={
                    <Switch
                      checked={!!fields.sellPriceLocked}
                      onChange={(e) => setFields((f) => ({ ...f, sellPriceLocked: e.target.checked }))}
                    />
                  }
                  label={t('sales.pricing.lockShelfPrice')}
                />
              </Tooltip>
            )}
            <Tooltip describeChild title={t('inventory.productDialog.taxableHelp')}>
              <FormControlLabel
                control={
                  <Switch
                    checked={fields.isTaxable ?? true}
                    onChange={(e) => setFields((f) => ({ ...f, isTaxable: e.target.checked }))}
                  />
                }
                label={t('inventory.productDialog.taxable')}
              />
            </Tooltip>
          </Stack>
          {duplicate?.duplicateProductId ? (
            <Alert
              severity="warning"
              action={
                onOpenExisting && (
                  <Button
                    color="inherit"
                    size="small"
                    onClick={() => {
                      onClose();
                      onOpenExisting({
                        id: duplicate.duplicateProductId,
                        name: duplicate.duplicateName,
                        game: duplicate.duplicateGame,
                      });
                    }}
                  >
                    {t('inventory.productDialog.openExisting')}
                  </Button>
                )
              }
            >
              {(save.error as Error).message}
            </Alert>
          ) : (
            save.error && (
              <Typography color="error" variant="body2">
                {(save.error as Error).message}
              </Typography>
            )
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={!fields.name.trim() || needsGame || save.isPending} onClick={() => save.mutate()}>
          {save.isPending
            ? t('common.states.saving')
            : saveAndAddLot && !initial
              ? t('inventory.productDialog.saveAndAddLot')
              : t('common.actions.save')}
        </Button>
      </DialogActions>
      {sealed && (
        <SealedCatalogPicker
          open={picking}
          game={fields.game ?? ''}
          initialQuery={fields.upc?.trim() || (initial ? fields.name : '')}
          onClose={() => setPicking(false)}
          onPick={applyPick}
        />
      )}
    </Dialog>
  );
}
