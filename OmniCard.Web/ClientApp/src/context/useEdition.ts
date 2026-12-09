import { useQuery } from '@tanstack/react-query';
import { api } from '../api/client';

/**
 * Which OmniCard this is, from the shared `auth-status` query: `Server` (many users, SQL Server) or
 * `Personal` (one user on one PC, no sign-in). Personal hides what only makes sense with several people or
 * places: users, roles, sites, the kiosk, intake. Its server answers 404 for those anyway.
 */
export function useEdition() {
  const authQuery = useQuery({ queryKey: ['auth-status'], queryFn: api.authStatus });
  const edition = authQuery.data?.edition ?? 'Server';
  return { edition, isPersonal: edition === 'Personal' };
}
