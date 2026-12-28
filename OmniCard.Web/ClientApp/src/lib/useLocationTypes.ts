import { useQuery } from '@tanstack/react-query';
import { api } from '../api/client';

/** The location types a new location can be given: the ones still offered, never Bulk. `kinds` narrows them to
 *  types that behave as those (enum names, e.g. `['DeckBox']`). */
export function useLocationTypes(kinds?: string[], enabled = true) {
  const query = useQuery({ queryKey: ['location-types'], queryFn: api.locationTypes, enabled });
  const all = query.data ?? [];
  const offered = all.filter((t) => t.isActive && t.kind !== 'Bulk' && (!kinds || kinds.includes(t.kind)));
  return { ...query, all, offered };
}
