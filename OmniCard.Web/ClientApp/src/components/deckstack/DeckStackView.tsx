import { useMemo, useState } from 'react';
import InfoOutlinedIcon from '@mui/icons-material/InfoOutlined';
import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import {
  Box,
  CircularProgress,
  MenuItem,
  Stack,
  Typography,
} from '@mui/material';
import { api } from '../../api/client';
import { groupDeckCards, totalDeckCards, type DeckGroupMode } from '../../lib/deckGrouping';
import { CardEditDrawer } from '../dialogs/CardEditDrawer';
import { CardContextMenu, useCardMenu } from '../TcgPlayerLink';
import type { CardDto } from '../../api/types';
import { DeckStack } from './DeckStack';

import { SelectField } from '../SelectField';
// One page big enough to hold any real deck, so the whole thing groups in a single fetch.
const DECK_PAGE_SIZE = 500;
const CARD_WIDTH = 170;

/**
 * Archidekt-style stacked deck view for a location: cards grouped into type columns (Commander first),
 * each an overlapping stack whose cards expand on hover/selection. Clicking a card selects it and
 * opens the detail drawer to read/edit it. Game-agnostic — grouping is derived from each card's type.
 */
export function DeckStackView({
  containerId,
  game,
  q,
  groupMode,
  onGroupModeChange,
}: {
  containerId: number;
  game?: string;
  q?: string;
  /** How cards are grouped into columns — part of the page's saved view. */
  groupMode: DeckGroupMode;
  onGroupModeChange: (mode: DeckGroupMode) => void;
}) {
  const { t } = useTranslation();
  // Selection is tied to the detail drawer: a card is "selected" (and stays expanded) exactly while
  // its drawer is open. Closing the drawer deselects it. Only ever one card at a time — no multi-select.
  const [detailId, setDetailId] = useState<number | null>(null);
  const cardMenu = useCardMenu<CardDto>();

  const query = useQuery({
    queryKey: ['deck-stack', containerId, game ?? null, q ?? ''],
    // stacked:true collapses identical copies into one row with a quantity, so counts are right.
    queryFn: () => api.collection({ containerId, game, q, stacked: true, skip: 0, take: DECK_PAGE_SIZE }),
  });

  const cards = query.data?.items ?? [];
  const groups = useMemo(() => groupDeckCards(cards, groupMode), [cards, groupMode]);
  const total = useMemo(() => totalDeckCards(cards), [cards]);

  const select = (id: number) => {
    setDetailId(id);
  };

  if (query.isLoading) {
    return (
      <Stack alignItems="center" sx={{ py: 4 }}>
        <CircularProgress />
      </Stack>
    );
  }

  if (cards.length === 0) {
    return (
      <Typography variant="body2" color="text.secondary" sx={{ py: 2 }}>
        {t('deckbox.stackView.noCards')}
      </Typography>
    );
  }

  return (
    <Stack spacing={1} sx={{ minHeight: 0, flex: 1 }}>
      <Stack direction="row" spacing={1.5} alignItems="center">
        <Typography variant="body2" color="text.secondary">
          {t('deckbox.stackView.summary', {
            count: total,
            groups: t('deckbox.stackView.groups', { count: groups.length }),
          })}
        </Typography>
        <Box sx={{ flexGrow: 1 }} />
        <SelectField
          size="small"
          label={t('deckbox.stackView.groupBy')}
          value={groupMode}
          onChange={(e) => onGroupModeChange(e.target.value as DeckGroupMode)}
          sx={{ minWidth: 130 }}
        >
          <MenuItem value="type">{t('deckbox.stackView.groupType')}</MenuItem>
          <MenuItem value="tag">{t('deckbox.stackView.groupTags')}</MenuItem>
        </SelectField>
      </Stack>
      <Box
        sx={{
          display: 'flex',
          gap: 2,
          alignItems: 'flex-start',
          overflowX: 'auto',
          overflowY: 'auto',
          flex: 1,
          pt: 1,
          px: 0.5,
        }}
      >
        {groups.map((g) => (
          <DeckStack
            key={g.key}
            group={g}
            width={CARD_WIDTH}
            selectedId={detailId}
            onSelect={select}
            onCardContextMenu={cardMenu.open}
          />
        ))}
      </Box>

      <CardEditDrawer cardId={detailId} onClose={() => setDetailId(null)} />
      <CardContextMenu menu={cardMenu}>
        {(card, close) => [
          <MenuItem
            key="details"
            onClick={() => {
              select(card.id);
              close();
            }}
          >
            <InfoOutlinedIcon fontSize="small" sx={{ mr: 1 }} />
            {t('common.actions.cardDetails')}
          </MenuItem>,
        ]}
      </CardContextMenu>
    </Stack>
  );
}
