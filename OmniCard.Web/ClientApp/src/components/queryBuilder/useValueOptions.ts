import { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import { api } from '../../api/client';
import type { SearchFieldDto } from '../../api/types';
import { languageName } from '../../lib/languageName';

/** One suggested value: what goes into the search, and how it reads in a list. */
export interface ValueOption {
  value: string;
  label: string;
}

const STALE = 5 * 60 * 1000;

/**
 * The values a field suggests — sets, tags, languages, location and site names, a game's catalog values or the
 * field's fixed choices. Shared by the builder's value box and the search box's own autocomplete, so both
 * offer the same list. Each source is only fetched for the kind that needs it (pass `enabled: false` to
 * fetch nothing).
 */
export function useValueOptions(
  field: SearchFieldDto | undefined,
  fieldName: string,
  game: string | undefined,
  enabled = true,
): ValueOption[] {
  const { t } = useTranslation();
  const kind = enabled ? (field?.valueKind ?? 'text') : undefined;

  const sets = useQuery({
    queryKey: ['sets', game],
    queryFn: () => api.sets(game!),
    enabled: kind === 'set' && !!game,
    staleTime: STALE,
  });
  const tags = useQuery({ queryKey: ['tags'], queryFn: api.tags, enabled: kind === 'tag', staleTime: STALE });
  const languages = useQuery({
    queryKey: ['cardLanguages'],
    queryFn: api.cardLanguages,
    enabled: kind === 'language',
    staleTime: STALE,
  });
  const locations = useQuery({
    queryKey: ['locations', game],
    queryFn: () => api.locations(game),
    enabled: kind === 'location',
    staleTime: STALE,
  });
  const sites = useQuery({ queryKey: ['sites'], queryFn: api.sites, enabled: kind === 'site', staleTime: STALE });
  const wantsSuggestions =
    !!kind &&
    !!field &&
    (kind === 'rarity' || fieldName === 'lane' || (field.kind === 'game' && (kind === 'text' || kind === 'choice')));
  const suggestions = useQuery({
    queryKey: ['searchValues', game ?? 'all', fieldName],
    queryFn: () => api.searchValues(game, fieldName),
    enabled: wantsSuggestions,
    staleTime: STALE,
  });

  return useMemo(() => {
    const plain = (vs: string[]) => vs.map((v) => ({ value: v, label: v }));
    switch (kind) {
      case undefined:
        return [];
      case 'set':
        return (sets.data ?? []).map((s) => ({ value: s.setCode, label: `${s.setName} (${s.setCode})` }));
      case 'tag':
        return (tags.data ?? []).map((tg) => ({ value: tg.name, label: tg.name }));
      case 'language': {
        const codes = game
          ? (languages.data?.[game] ?? [])
          : [...new Set(Object.values(languages.data ?? {}).flat())];
        return codes.map((c) => ({ value: c, label: `${languageName(t, c)} (${c})` }));
      }
      case 'location':
        return [...new Set((locations.data ?? []).map((l) => l.name))]
          .sort((a, b) => a.localeCompare(b))
          .map((n) => ({ value: n, label: n }));
      case 'site':
        return (sites.data ?? []).map((s) => ({ value: s.name, label: s.name }));
      default: {
        const fromServer = suggestions.data ?? [];
        const fixed = field?.choices ?? [];
        return plain([...new Set([...fixed, ...fromServer])]);
      }
    }
  }, [kind, sets.data, tags.data, languages.data, locations.data, sites.data, suggestions.data, field, game, t]);
}
