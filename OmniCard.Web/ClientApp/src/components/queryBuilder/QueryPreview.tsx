import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import { Box, CircularProgress, List, ListItem, ListItemText, Stack, Typography } from '@mui/material';
import { api } from '../../api/client';
import type { SearchContext } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { useSite } from '../../context/SiteContext';

/** How many matches the preview lists. */
const SHOWN = 8;

/** Catalog search stops at this many printings (CardScanController.MaxSearchResults). */
const CATALOG_CAP = 500;

/** Where a preview looks: the whole readable collection, or one location. */
export interface PreviewScope {
  containerId?: number;
}

interface PreviewRow {
  key: string;
  name: string;
  detail: string;
  price?: number;
}

interface PreviewResult {
  total: number;
  capped: boolean;
  rows: PreviewRow[];
}

/**
 * What the search finds, as the user builds it: a count and the first few matches. Collection-like boxes
 * (and the rule boxes) look at the owned collection (site-scoped by the server, narrowed to the box's
 * location when it has one), Listings at the active listings, and the catalog box (binder foil rule) at
 * the game's card catalog.
 */
export function QueryPreview({
  query,
  game,
  context,
  scope,
  blocked,
}: {
  query: string;
  game: string | undefined;
  context: SearchContext;
  scope?: PreviewScope;
  /** The rows have errors: don't run a search that would mislead. */
  blocked: boolean;
}) {
  const { t } = useTranslation();
  // Without a location, a collection preview looks where the Collection page would: the top bar's site.
  const { siteId: topBarSite } = useSite();
  const siteId = scope?.containerId ? undefined : topBarSite;
  const fmt = useFormatters();
  // Wait for a pause in editing before searching.
  const [settled, setSettled] = useState(query.trim());
  useEffect(() => {
    const timer = window.setTimeout(() => setSettled(query.trim()), 600);
    return () => window.clearTimeout(timer);
  }, [query]);

  const catalog = context === 'catalog';
  const needsGame =
    catalog || context === 'tagRule' || context === 'laneRule' || context === 'scanValidation' || context === 'pricingRule';
  const enabled = !blocked && (!needsGame || !!game) && (!catalog || settled.length > 0);

  const preview = useQuery({
    queryKey: ['qbPreview', context, game ?? 'all', scope?.containerId ?? null, siteId ?? null, settled],
    enabled,
    staleTime: 30 * 1000,
    retry: false,
    queryFn: async (): Promise<PreviewResult> => {
      if (catalog) {
        const found = await api.scanSearch(game!, settled);
        return {
          total: found.length,
          capped: found.length >= CATALOG_CAP,
          rows: found.slice(0, SHOWN).map((c) => ({
            key: c.gameCardId,
            name: c.name,
            detail: `${c.setCode.toUpperCase()} #${c.collectorNumber}${c.rarity ? ` · ${c.rarity}` : ''}`,
          })),
        };
      }
      if (context === 'listings') {
        const page = await api.listingSearch({
          game,
          q: settled,
          skip: 0,
          take: SHOWN,
          groupBy: [],
          collapsedByDefault: false,
          toggled: [],
        });
        return {
          total: page.total,
          capped: false,
          rows: page.items
            .map((i) => i.listing)
            .filter((l): l is NonNullable<typeof l> => !!l)
            .map((l) => ({
              key: String(l.id),
              name: l.name,
              detail: `${l.setCode.toUpperCase()} #${l.number} · ${l.channel}`,
              price: l.listedPrice,
            })),
        };
      }
      const page = await api.collection({ game, q: settled, containerId: scope?.containerId, siteId, take: SHOWN });
      return {
        total: page.total,
        capped: false,
        rows: page.items.map((c) => ({
          key: String(c.id),
          name: c.name,
          detail: [`${c.setCode.toUpperCase()} #${c.number}`, c.isFoil ? t('search.builder.preview.foil') : null, c.containerName]
            .filter(Boolean)
            .join(' · '),
          price: c.marketPrice,
        })),
      };
    },
  });

  const where = catalog
    ? t('search.builder.preview.inCatalog')
    : context === 'listings'
      ? t('search.builder.preview.inListings')
      : scope?.containerId
        ? t('search.builder.preview.inLocation')
        : t('search.builder.preview.inCollection');

  return (
    <Box>
      <Stack direction="row" spacing={1} alignItems="baseline">
        <Typography variant="subtitle2">{t('search.builder.preview.title')}</Typography>
        <Typography variant="caption" color="text.secondary">
          {where}
        </Typography>
        {(preview.isFetching || settled !== query.trim()) && enabled && <CircularProgress size={12} />}
      </Stack>
      {blocked ? (
        <Typography variant="body2" color="text.secondary">
          {t('search.builder.preview.fixFirst')}
        </Typography>
      ) : needsGame && !game ? (
        <Typography variant="body2" color="text.secondary">
          {t('search.builder.preview.pickGame')}
        </Typography>
      ) : catalog && !settled ? (
        <Typography variant="body2" color="text.secondary">
          {t('search.builder.preview.catalogEmpty')}
        </Typography>
      ) : preview.isError ? (
        <Typography variant="body2" color="error.main">
          {(preview.error as Error).message}
        </Typography>
      ) : preview.data ? (
        <>
          <Typography variant="h6" component="p">
            {preview.data.capped
              ? t('search.builder.preview.countCapped', { count: preview.data.total, number: fmt.number(preview.data.total) })
              : t(catalog ? 'search.builder.preview.printings' : 'search.builder.preview.count', {
                  count: preview.data.total,
                  number: fmt.number(preview.data.total),
                })}
          </Typography>
          <List dense disablePadding>
            {preview.data.rows.map((r) => (
              <ListItem key={r.key} disableGutters secondaryAction={r.price ? <Typography variant="body2">{fmt.money(r.price)}</Typography> : null}>
                <ListItemText primary={r.name} secondary={r.detail} sx={{ my: 0, pr: 8 }} />
              </ListItem>
            ))}
          </List>
          {preview.data.total > preview.data.rows.length && (
            <Typography variant="caption" color="text.secondary">
              {t('search.builder.preview.andMore', {
                count: preview.data.total - preview.data.rows.length,
                number: fmt.number(preview.data.total - preview.data.rows.length),
              })}
            </Typography>
          )}
        </>
      ) : null}
    </Box>
  );
}
