import { useQuery, type QueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import { useEdition } from '../../context/useEdition';
import { usePermissions } from '../../context/usePermissions';

/** Whether to offer CardNexus: OmniCard Server, an account that is set up and turned on, and a user who may see listings. */
export function useCardNexusConnected(siteId?: number): boolean {
  const { isPersonal } = useEdition();
  const { can } = usePermissions();
  const accounts = useQuery({
    queryKey: ['cardnexus-accounts', siteId ?? null],
    queryFn: () => api.cardNexusAccounts(siteId),
    enabled: !isPersonal && can('sales.listings.view'),
    staleTime: 60_000,
  });
  return !!accounts.data?.length;
}

/** After a listing changed: everything that shows how it is doing. */
export function refreshCardNexus(qc: QueryClient) {
  for (const key of ['cardnexus-listings', 'cardnexus-preview', 'collection', 'location', 'location-cards', 'inventory-lots'])
    qc.invalidateQueries({ queryKey: [key] });
}
