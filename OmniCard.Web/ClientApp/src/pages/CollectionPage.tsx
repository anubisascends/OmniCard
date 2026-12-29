import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Box, Button, Stack, Typography } from '@mui/material';
import FactCheckIcon from '@mui/icons-material/FactCheck';
import ShowChartIcon from '@mui/icons-material/ShowChart';
import { useGame } from '../context/GameContext';
import { useSite } from '../context/SiteContext';
import { InTransitIndicator } from '../components/inventory/transfers/transferParts';
import { CardTable } from '../components/CardTable';
import { SearchBox } from '../components/SearchBox';
import { DecklistCheckDialog } from '../components/dialogs/DecklistCheckDialog';
import { PriceMoversDialog } from '../components/prices/PriceMoversDialog';
import { AddSlabButton } from '../components/slabs/AddSlabButton';
import { SavedViewPicker } from '../components/views/SavedViewPicker';
import { useSavedViews } from '../components/views/useSavedViews';

export function CollectionPage() {
  const { t } = useTranslation();
  const { game } = useGame();
  const { siteId } = useSite();
  const sv = useSavedViews({ page: 'Collection' });
  const [search, setSearch] = useState(sv.state.q);
  // Switching views loads its search into the box.
  useEffect(() => setSearch(sv.state.q), [sv.state.q]);
  const [deckCheckOpen, setDeckCheckOpen] = useState(false);
  const [moversOpen, setMoversOpen] = useState(false);

  return (
    <Stack spacing={2} sx={{ height: { xs: 'auto', sm: 'calc(100vh - 120px)' } }}>
      <Stack
        direction={{ xs: 'column', sm: 'row' }}
        alignItems={{ sm: 'center' }}
        justifyContent="space-between"
        spacing={{ xs: 1, sm: 2 }}
      >
        <Typography variant="h4">{t('collection.title')}</Typography>
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap justifyContent={{ sm: 'flex-end' }}>
          <InTransitIndicator cards />
          <AddSlabButton />
          <Button variant="outlined" startIcon={<ShowChartIcon />} onClick={() => setMoversOpen(true)}>
            {t('collection.prices.movers')}
          </Button>
          <Button variant="outlined" startIcon={<FactCheckIcon />} onClick={() => setDeckCheckOpen(true)}>
            {t('collection.decklist.open')}
          </Button>
        </Stack>
      </Stack>
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
        <Box sx={{ flexGrow: 1, minWidth: { xs: '100%', sm: 0 } }}>
          <SearchBox value={search} onChange={setSearch} onSubmit={(q) => sv.setState({ q })} />
        </Box>
        <SavedViewPicker sv={sv} />
      </Stack>
      <CardTable game={game} siteId={siteId} showLocation view={sv.state} onViewChange={sv.setState} />
      {/* Stays mounted so closing it to look at the collection keeps the last check's results. */}
      <DecklistCheckDialog open={deckCheckOpen} onClose={() => setDeckCheckOpen(false)} />
      <PriceMoversDialog open={moversOpen} onClose={() => setMoversOpen(false)} game={game} siteId={siteId} />
    </Stack>
  );
}
