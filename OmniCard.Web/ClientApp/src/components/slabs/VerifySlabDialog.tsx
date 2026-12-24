import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link as RouterLink } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  FormControlLabel,
  IconButton,
  Link,
  List,
  ListItemButton,
  MenuItem,
  Stack,
  Switch,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import QrCodeScannerIcon from '@mui/icons-material/QrCodeScanner';
import { ApiError, api } from '../../api/client';
import type { AddSlabResultDto, BuyListCommitResultDto, ScanSearchResultDto, SlabDto, VerifySlabResultDto } from '../../api/types';
import { useGame } from '../../context/GameContext';
import { usePermissions } from '../../context/usePermissions';
import { ENGLISH, LanguageChip, LanguageSelect } from '../../lib/cardLanguages';
import { GRADING_COMPANIES, VERIFIABLE_COMPANY, isValidGrade } from '../../lib/slabs';
import { BarcodeScanner } from '../BarcodeScanner';
import { CardImage } from '../CardImage';
import { GameSelector } from '../GameSelector';
import { LocationPickerField } from '../LocationPickerField';
import { SelectField } from '../SelectField';
import { SlabCertDetails } from './SlabCertDetails';

/** A copy already in the collection whose grading details are being set. */
export type SlabTarget = { lotId: number; name: string; slab?: SlabDto | null };

const resultKey = (r: ScanSearchResultDto) => `${r.gameCardId}|${r.foilType ?? ''}|${r.foil ?? ''}`;

/**
 * Verify Slab: scan or type a certification number (a handheld scanner's Enter looks it up; the camera reads the label's
 * barcode or QR code), check it with PSA, then save it. Without `target` it adds a new slab — linked to a catalog card
 * when one is picked, else under the label's own name — and stays open for the next one. With `target` it fills in the
 * grading details of that copy. A grade can always be typed by hand: for other companies, without a token, or when PSA
 * can't answer.
 */
export function VerifySlabDialog({
  open,
  target,
  applyBuyList = false,
  onClose,
  onSaved,
}: {
  open: boolean;
  /** Adding: a slab the Buy List wants counts off it and goes to its set-aside location. */
  applyBuyList?: boolean;
  target?: SlabTarget | null;
  onClose: () => void;
  onSaved?: (lotId: number) => void;
}) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const { game: currentGame } = useGame();
  const { can } = usePermissions();
  const codeRef = useRef<HTMLInputElement>(null);
  const gradeRef = useRef<HTMLInputElement>(null);

  const [company, setCompany] = useState<string>(VERIFIABLE_COMPANY);
  const [code, setCode] = useState('');
  const [camera, setCamera] = useState(false);
  const [result, setResult] = useState<VerifySlabResultDto | null>(null);
  const [grade, setGrade] = useState('');
  const [game, setGame] = useState('');
  const [card, setCard] = useState<ScanSearchResultDto | null>(null);
  const [name, setName] = useState('');
  const [search, setSearch] = useState('');
  const [searched, setSearched] = useState('');
  const [language, setLanguage] = useState(ENGLISH);
  const [isFoil, setIsFoil] = useState(false);
  const [locationId, setLocationId] = useState<number | null>(null);
  const [price, setPrice] = useState('');
  const [note, setNote] = useState('');
  const [added, setAdded] = useState<{ lotId: number; label: string; buyList?: BuyListCommitResultDto | null } | null>(null);

  const settings = useQuery({ queryKey: ['slab-settings'], queryFn: api.slabSettings, enabled: open });
  const verifiable = company === VERIFIABLE_COMPANY;
  const defaultGame = currentGame ?? '';

  const verify = useMutation({
    mutationFn: (v: { company: string; code: string; refresh?: boolean }) => api.slabVerify(v),
    onSuccess: (r) => {
      setResult(r);
      setCode(r.certNumber);
      if (r.found && r.cert) {
        setGrade(r.cert.grade ?? '');
        if (r.game) setGame(r.game);
        setLanguage(r.language ?? ENGLISH);
        setName(r.cert.cardName ?? '');
        setSearch('');
        setSearched('');
        pickCard(r.confident ? r.candidates[0] : null);
      }
      // The next scan replaces this one.
      codeRef.current?.select();
    },
  });

  const pickCard = (c: ScanSearchResultDto | null) => {
    setCard(c);
    if (!c) return;
    setIsFoil(c.foil === true);
    if (c.language) setLanguage(c.language);
  };

  /** Everything about one slab; the company and the location stay for the next. */
  const clear = () => {
    setCode('');
    setResult(null);
    setGrade('');
    setGame(defaultGame);
    setCard(null);
    setName('');
    setSearch('');
    setSearched('');
    setLanguage(ENGLISH);
    setIsFoil(false);
    setPrice('');
    setNote('');
    verify.reset();
    save.reset();
  };

  const lotId = target?.lotId ?? null;
  const slab = target?.slab;
  useEffect(() => {
    if (!open) return;
    clear();
    setAdded(null);
    setCamera(false);
    if (slab) {
      setCompany(slab.company);
      setCode(slab.certNumber ?? '');
      setGrade(slab.grade ?? '');
    }
    // Starts over each time it opens, not when the page behind it reloads its card.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open, lotId]);

  const candidates = searched ? [] : (result?.candidates ?? []);
  const catalog = useQuery({
    queryKey: ['slab-card-search', game, searched],
    queryFn: () => api.scanSearch(game, searched, undefined, undefined, undefined, true),
    enabled: open && !target && !!game && searched.length > 0,
  });
  const choices = searched ? (catalog.data ?? []).slice(0, 50) : candidates;

  const verified = result?.found && result.cert?.grade ? result.cert : null;
  const otherLot = result?.existingLotId != null && result.existingLotId !== lotId ? result : null;
  const cardName = card?.name ?? name.trim();
  const priceValue = price.trim() === '' ? null : Number(price);
  const priceOk = priceValue == null || (Number.isFinite(priceValue) && priceValue >= 0);
  const ready =
    !verify.isPending &&
    !otherLot &&
    (verified != null || isValidGrade(grade)) &&
    (target != null || (game !== '' && cardName !== '' && locationId != null && priceOk));

  const save = useMutation({
    mutationFn: async () => {
      const details = { company, certNumber: code.trim() || null, grade: grade.trim() || null };
      if (target) {
        await api.slabSet(target.lotId, details);
        return { lotId: target.lotId };
      }
      const cert = result?.cert;
      return api.slabAdd({
        ...details,
        containerId: locationId!,
        game,
        gameCardId: card?.gameCardId ?? null,
        name: cardName,
        setCode: card?.setCode ?? null,
        setName: card?.setName ?? cert?.setName ?? null,
        collectorNumber: card?.collectorNumber ?? cert?.cardNumber ?? null,
        rarity: card?.rarity ?? null,
        imageUri: card?.imageUri ?? null,
        language,
        isFoil,
        foilType: isFoil ? (card?.foilType ?? null) : null,
        purchasePrice: priceValue,
        note: note.trim() || null,
        applyBuyList,
      });
    },
    onSuccess: (r: AddSlabResultDto) => {
      for (const key of ['collection', 'card', 'location', 'location-cards', 'locations', 'dashboard', 'buy-list']) qc.invalidateQueries({ queryKey: [key] });
      onSaved?.(r.lotId);
      if (target) {
        onClose();
        return;
      }
      setAdded({
        lotId: r.lotId,
        label: [t(`slabs.companies.${company}`), verified?.grade ?? grade.trim(), cardName].join(' '),
        buyList: r.buyList,
      });
      clear();
      codeRef.current?.focus();
    },
  });

  const changeCode = (value: string) => {
    setCode(value);
    // The details on screen are the old number's.
    if (result) {
      setResult(null);
      setGrade('');
      setCard(null);
      setName('');
    }
    verify.reset();
    save.reset();
  };
  const changeCompany = (value: string) => {
    setCompany(value);
    if (result) setGrade('');
    setResult(null);
    verify.reset();
    save.reset();
  };

  const lookUp = (value: string, refresh = false) => {
    if (!value.trim() || verify.isPending) return;
    setAdded(null);
    if (verifiable) verify.mutate({ company, code: value, refresh });
    else gradeRef.current?.focus();
  };

  const errorCode = verify.error instanceof ApiError ? (verify.error.body as { code?: string } | undefined)?.code : undefined;
  // A missing or refused token is fixed in Settings.
  const needsToken = errorCode === 'notConfigured' || errorCode === 'unauthorized';
  const settingsLink = can('settings.edit') && (
    <Link component={RouterLink} to="/settings/slabs" onClick={onClose}>
      {t('slabs.openSettings')}
    </Link>
  );

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{target ? t('slabs.dialog.titleFor', { name: target.name }) : t('slabs.dialog.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          {added && (
            <Alert severity="success" onClose={() => setAdded(null)}>
              {t('slabs.dialog.added', { card: added.label })}{' '}
              {added.buyList && added.buyList.matchedCopies > 0 && `${t('buyList.scan.committed', { count: added.buyList.matchedCopies })} `}
              {added.buyList &&
                added.buyList.setAsideCopies > 0 &&
                `${t('buyList.scan.setAsideDone', { count: added.buyList.setAsideCopies, locations: added.buyList.setAsideLocations.join(', ') })} `}
              <Link component={RouterLink} to={`/card/${added.lotId}`} onClick={onClose}>
                {t('slabs.dialog.view')}
              </Link>
            </Alert>
          )}
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={{ xs: 2, sm: 1 }} alignItems={{ sm: 'flex-start' }}>
            <SelectField
              size="small"
              label={t('slabs.fields.company')}
              value={company}
              onChange={(e) => changeCompany(e.target.value)}
              disabled={verify.isPending}
              sx={{ minWidth: 120 }}
            >
              {GRADING_COMPANIES.map((c) => (
                <MenuItem key={c} value={c}>
                  {t(`slabs.companies.${c}`)}
                </MenuItem>
              ))}
            </SelectField>
            <Stack direction="row" spacing={0.5} sx={{ flexGrow: 1 }}>
              <TextField
                autoFocus
                size="small"
                fullWidth
                label={t('slabs.fields.cert')}
                placeholder={verifiable ? t('slabs.dialog.certPlaceholder') : undefined}
                value={code}
                inputRef={codeRef}
                onChange={(e) => changeCode(e.target.value)}
                onKeyDown={(e) => {
                  if (e.key !== 'Enter') return;
                  e.preventDefault();
                  lookUp(code);
                }}
                slotProps={{ htmlInput: { readOnly: verify.isPending, autoComplete: 'off', spellCheck: false } }}
              />
              <Tooltip title={camera ? t('slabs.dialog.cameraOff') : t('slabs.dialog.cameraOn')}>
                <IconButton
                  color={camera ? 'primary' : 'default'}
                  aria-label={camera ? t('slabs.dialog.cameraOff') : t('slabs.dialog.cameraOn')}
                  onClick={() => setCamera((c) => !c)}
                >
                  <QrCodeScannerIcon />
                </IconButton>
              </Tooltip>
            </Stack>
            {verifiable && (
              <Button
                variant="outlined"
                onClick={() => lookUp(code, result != null)}
                disabled={!code.trim() || verify.isPending}
                startIcon={verify.isPending ? <CircularProgress size={16} color="inherit" /> : undefined}
                sx={{ whiteSpace: 'nowrap', height: 40 }}
              >
                {result ? t('slabs.dialog.reverify') : t('slabs.dialog.verify')}
              </Button>
            )}
          </Stack>

          {camera && (
            <BarcodeScanner
              height={240}
              paused={verify.isPending}
              onCode={(scanned) => {
                changeCode(scanned);
                setCamera(false);
                lookUp(scanned);
              }}
            />
          )}

          {!verifiable && (
            <Typography variant="body2" color="text.secondary">
              {t('slabs.dialog.manualOnly')}
            </Typography>
          )}
          {verifiable && settings.data?.configured === false && !verify.error && (
            <Alert severity="info">
              {t('slabs.dialog.noToken')} {settingsLink}
            </Alert>
          )}
          {verify.error && (
            <Alert severity={needsToken ? 'warning' : 'error'}>
              {(verify.error as Error).message} {needsToken && settingsLink}
            </Alert>
          )}
          {result && !result.found && <Alert severity="warning">{t('slabs.dialog.notFound', { cert: result.certNumber })}</Alert>}
          {otherLot && (
            <Alert severity="warning">
              {t('slabs.dialog.alreadyHere', { name: otherLot.existingName })}{' '}
              <Link component={RouterLink} to={`/card/${otherLot.existingLotId}`} onClick={onClose}>
                {t('slabs.dialog.view')}
              </Link>
            </Alert>
          )}
          {result?.cert && <SlabCertDetails key={`${result.certNumber}|${result.cert.verifiedAt}`} cert={result.cert} />}

          {!verified && (
            <TextField
              size="small"
              label={t('slabs.fields.grade')}
              value={grade}
              inputRef={gradeRef}
              onChange={(e) => setGrade(e.target.value)}
              error={grade.trim() !== '' && !isValidGrade(grade)}
              helperText={t('slabs.dialog.gradeHelp')}
              sx={{ maxWidth: { sm: 260 } }}
            />
          )}

          {!target && (
            <>
              <Divider />
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
                <GameSelector
                  size="small"
                  label={t('common.labels.game')}
                  value={game}
                  onChange={(g) => {
                    setGame(g);
                    setCard(null);
                    setSearched(search.trim());
                  }}
                  sx={{ minWidth: { sm: 180 } }}
                />
                <TextField
                  size="small"
                  fullWidth
                  label={t('slabs.dialog.findCard')}
                  value={search}
                  disabled={!game}
                  onChange={(e) => setSearch(e.target.value)}
                  onKeyDown={(e) => {
                    if (e.key !== 'Enter') return;
                    e.preventDefault();
                    setSearched(search.trim());
                  }}
                />
                <Button onClick={() => setSearched(search.trim())} disabled={!game || !search.trim()}>
                  {t('common.actions.search')}
                </Button>
              </Stack>

              {(catalog.isFetching || choices.length > 0 || searched) && (
                <Box>
                  <Typography variant="body2" color="text.secondary">
                    {catalog.isFetching
                      ? t('slabs.dialog.searching')
                      : choices.length === 0
                        ? t('slabs.dialog.noMatches')
                        : searched
                          ? t('slabs.dialog.pickCard')
                          : t('slabs.dialog.likelyCards')}
                  </Typography>
                  <List dense disablePadding aria-label={t('slabs.dialog.pickCard')} sx={{ maxHeight: 220, overflow: 'auto' }}>
                    {choices.map((c) => (
                      <ListItemButton
                        key={resultKey(c)}
                        selected={card != null && resultKey(card) === resultKey(c)}
                        aria-pressed={card != null && resultKey(card) === resultKey(c)}
                        // Clicking the picked card lets it go: the slab is then saved under the label's name.
                        onClick={() => pickCard(card != null && resultKey(card) === resultKey(c) ? null : c)}
                      >
                        <CardImage src={c.imageUri ?? undefined} alt="" sx={{ width: 32, mr: 1.5, borderRadius: 0.5 }} />
                        <Box sx={{ minWidth: 0 }}>
                          <Typography variant="body2" noWrap>
                            {c.name} <LanguageChip language={c.language ?? ENGLISH} />
                          </Typography>
                          <Typography variant="caption" color="text.secondary" noWrap component="div">
                            {[c.setName, c.collectorNumber && `#${c.collectorNumber}`, c.rarity, c.foilType].filter(Boolean).join(' · ')}
                          </Typography>
                        </Box>
                      </ListItemButton>
                    ))}
                  </List>
                </Box>
              )}

              {!card && (
                <TextField
                  size="small"
                  label={t('slabs.dialog.cardName')}
                  value={name}
                  onChange={(e) => setName(e.target.value)}
                  helperText={t('slabs.dialog.unlinkedHelp')}
                />
              )}
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} alignItems={{ sm: 'center' }}>
                {game && <LanguageSelect game={game} value={language} onChange={setLanguage} sx={{ minWidth: 160 }} />}
                <FormControlLabel
                  control={<Switch checked={isFoil} onChange={(e) => setIsFoil(e.target.checked)} disabled={card?.foil != null} />}
                  label={t('common.labels.foil')}
                />
              </Stack>
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
                <LocationPickerField
                  size="small"
                  required
                  allowCreate
                  label={t('common.labels.location')}
                  value={locationId}
                  onChange={setLocationId}
                  cardGames={game ? [game] : undefined}
                  sx={{ flex: 1 }}
                />
                <TextField
                  size="small"
                  type="number"
                  label={t('common.labels.purchasePrice')}
                  value={price}
                  onChange={(e) => setPrice(e.target.value)}
                  error={!priceOk}
                  slotProps={{ htmlInput: { step: '0.01', min: 0 } }}
                  sx={{ width: { sm: 150 } }}
                />
              </Stack>
              <TextField size="small" label={t('common.labels.note')} value={note} onChange={(e) => setNote(e.target.value)} />
            </>
          )}
          {save.error && <Alert severity="error">{(save.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{target ? t('common.actions.cancel') : t('common.actions.close')}</Button>
        <Button variant="contained" onClick={() => save.mutate()} disabled={!ready || save.isPending}>
          {save.isPending ? t('common.states.saving') : target ? t('common.actions.save') : t('slabs.dialog.add')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
