import { useEffect, useMemo, useState } from 'react';
import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import { Alert, AppBar, Box, Button, CircularProgress, Stack, Tab, Tabs, Toolbar, Typography } from '@mui/material';
import StorefrontIcon from '@mui/icons-material/Storefront';
import { useTranslation } from 'react-i18next';
import type { PublicBrowseInfoDto, PublicCardDto } from '../api/types';
import { Centered } from '../kiosk/Centered';
import {
  BrowseBar,
  CardDialog,
  CardGrid,
  CardTile,
  GameTabs,
  KindTabs,
  NO_FILTERS,
  PAGE_SIZE,
  SlabList,
  SlabRow,
  useAsked,
  type BrowseCard,
  type BrowseSort,
} from '../kiosk/browseParts';
import { EventList } from './EventList';
import { browseApi, BrowseApiError, MAX_SEARCH_LENGTH } from './browseApi';

/** The public browsing page: the kiosk's cards, look and filters, for anyone and read-only (no name, no list). */
export function BrowseApp() {
  const { t } = useTranslation();
  const info = useQuery({ queryKey: ['info'], queryFn: browseApi.info });
  const title = info.data?.title || t('kiosk.public.title');
  useEffect(() => {
    document.title = title;
  }, [title]);

  if (info.isLoading) return <Loading fullPage />;
  if (!info.data) {
    const off = info.error instanceof BrowseApiError && info.error.status === 404;
    return (
      <Centered>
        <Typography variant="h5" component="h1">
          {off ? t('kiosk.public.unavailable') : errorText(t, info.error)}
        </Typography>
        {!off && (
          <Button variant="contained" size="large" onClick={() => void info.refetch()}>
            {t('common.actions.retry')}
          </Button>
        )}
      </Centered>
    );
  }
  return <Catalog info={info.data} title={title} />;
}

function Catalog({ info, title }: { info: PublicBrowseInfoDto; title: string }) {
  const { t } = useTranslation();
  const [game, setGame] = useState<string | null>(null);
  const [wantGraded, setWantGraded] = useState(false);
  const graded = info.showSlabs && wantGraded;
  const [search, setSearch] = useState('');
  const [sort, setSort] = useState<BrowseSort>('name');
  const [filters, setFilters] = useState(NO_FILTERS);
  const [detail, setDetail] = useState<BrowseCard | null>(null);
  const asked = useAsked(search, filters);

  const games = useQuery({ queryKey: ['games'], queryFn: browseApi.games });
  const activeGame = game ?? games.data?.[0]?.id ?? null;
  const options = useQuery({ queryKey: ['filters', activeGame, graded], enabled: activeGame !== null, queryFn: () => browseApi.filters(activeGame!, graded) });
  const cards = useInfiniteQuery({
    queryKey: ['cards', activeGame, graded, asked, sort],
    enabled: activeGame !== null,
    initialPageParam: 1,
    queryFn: ({ pageParam }) =>
      browseApi.cards({
        game: activeGame!,
        graded: graded || undefined,
        ...asked,
        sortBy: sort === 'name' ? 'name' : 'price',
        sortDirection: sort === 'price-desc' ? 'desc' : 'asc',
        page: pageParam,
        pageSize: PAGE_SIZE,
      }),
    getNextPageParam: (last, pages) => (last.skip + last.items.length < last.total ? pages.length + 1 : undefined),
    // Raw cards never stand in for slabs while they load, or the other way round.
    placeholderData: (previous, query) => (query?.queryKey[2] === graded ? previous : undefined),
  });
  const rows = useMemo(() => cards.data?.pages.flatMap((p) => p.items.map(toCard)) ?? [], [cards.data]);
  const error = games.error ?? cards.error;
  // The page is about the cards: events that can't be read just aren't offered.
  const events = useQuery({ queryKey: ['events'], queryFn: browseApi.events, refetchInterval: 5 * 60_000 });
  const upcoming = events.data ?? [];
  const [wantEvents, setWantEvents] = useState(() => window.location.hash === '#events');
  const showEvents = wantEvents && upcoming.length > 0;

  return (
    <Box sx={{ minHeight: '100vh', display: 'flex', flexDirection: 'column' }}>
      <AppBar position="sticky" color="default" elevation={1}>
        <Toolbar sx={{ gap: 1 }}>
          <StorefrontIcon color="primary" />
          <Typography variant="h6" component="h1" noWrap>
            {title}
          </Typography>
        </Toolbar>
        {upcoming.length > 0 && (
          <Tabs value={showEvents} onChange={(_, v: boolean) => setWantEvents(v)}>
            <Tab value={false} label={t('events.public.cards')} />
            <Tab value label={t('events.public.tab')} />
          </Tabs>
        )}
      </AppBar>

      <Stack component="main" spacing={2} sx={{ p: 2, flexGrow: 1 }}>
        {info.message && <Typography sx={{ whiteSpace: 'pre-line' }}>{info.message}</Typography>}
        {showEvents ? (
          <EventList events={upcoming} />
        ) : (
          <>
            <GameTabs
              games={games.data ?? []}
              value={activeGame}
              onChange={(next) => {
                setGame(next);
                setFilters(NO_FILTERS); // another game has other sets and rarities
              }}
            />
            {info.showSlabs && (
              <KindTabs
                graded={graded}
                onChange={(next) => {
                  setWantGraded(next);
                  setFilters(NO_FILTERS); // a grade isn't a condition
                }}
              />
            )}
            <BrowseBar
              search={search}
              onSearch={setSearch}
              maxSearchLength={MAX_SEARCH_LENGTH}
              sort={sort}
              onSort={setSort}
              filters={filters}
              onFilters={setFilters}
              options={options.data}
              showPrices={info.showPrices}
              graded={graded}
            />

            {error && (
              <Alert
                severity="warning"
                action={
                  <Button color="inherit" onClick={() => void (games.error ? games.refetch() : cards.refetch())}>
                    {t('common.actions.retry')}
                  </Button>
                }
              >
                {errorText(t, error)}
              </Alert>
            )}
            {cards.isSuccess && (
              <Typography color="text.secondary" role="status">
                {t('kiosk.app.browse.results', { count: cards.data.pages[0]?.total ?? 0 })}
              </Typography>
            )}
            {(games.isLoading || cards.isLoading) && <Loading />}
            {((cards.isSuccess && rows.length === 0) || games.data?.length === 0) && (
              <Typography variant="h6" component="p" color="text.secondary" sx={{ textAlign: 'center', py: 6 }}>
                {games.data?.length === 0 ? t('kiosk.public.empty') : t('kiosk.app.browse.noResults')}
              </Typography>
            )}
            {graded ? (
              <SlabList>
                {rows.map((card) => (
                  <SlabRow key={card.key} card={card} showPrice={info.showPrices} onOpen={() => setDetail(card)} />
                ))}
              </SlabList>
            ) : (
              <CardGrid>
                {rows.map((card) => (
                  <CardTile key={card.key} card={card} showPrice={info.showPrices} onOpen={() => setDetail(card)} />
                ))}
              </CardGrid>
            )}
            {cards.hasNextPage && (
              <Box sx={{ textAlign: 'center' }}>
                <Button size="large" variant="outlined" onClick={() => void cards.fetchNextPage()} disabled={cards.isFetchingNextPage}>
                  {t('kiosk.app.browse.loadMore')}
                </Button>
              </Box>
            )}
          </>
        )}
        <Typography variant="caption" color="text.secondary" sx={{ textAlign: 'center', pt: 2 }}>
          {info.showPrices ? t('kiosk.public.footerPrices') : t('kiosk.public.footer')}
        </Typography>
      </Stack>

      <CardDialog card={detail} showPrice={info.showPrices} graded={graded} onClose={() => setDetail(null)} />
    </Box>
  );
}

function Loading({ fullPage = false }: { fullPage?: boolean }) {
  return (
    <Box sx={{ display: 'grid', placeItems: 'center', ...(fullPage ? { height: '100vh' } : { py: 6 }) }}>
      <CircularProgress />
    </Box>
  );
}

const errorText = (t: (key: string) => string, error: unknown) =>
  t(error instanceof BrowseApiError && error.status === 429 ? 'kiosk.public.tooMany' : 'kiosk.app.error');

const toCard = (c: PublicCardDto): BrowseCard => ({
  key: c.id,
  siteName: c.publicLocationName,
  name: c.name,
  setName: c.setName,
  setCode: c.setCode,
  number: c.collectorNumber,
  rarity: c.rarity,
  condition: c.condition,
  language: c.language,
  isFoil: c.isFoil,
  foilType: c.foilType,
  imageUri: c.imageUrl,
  price: c.displayPrice,
  available: c.availableQuantity,
});
