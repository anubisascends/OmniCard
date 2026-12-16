import type { ReactNode } from 'react';
import { Navigate, useLocation, useParams } from 'react-router-dom';
import { LinearProgress, Typography } from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import { usePermissions } from '../../context/usePermissions';
import { useEdition } from '../../context/useEdition';
import { isAllowed, sectionTarget, type NavGate, type NavSection } from './navModel';

/** The signed-in user's rights as the sidebar sees them; `isLoading` until they're known. */
export function useNavGate(): NavGate & { isLoading: boolean } {
  const { can, isAdmin, isLoading } = usePermissions();
  const { isPersonal } = useEdition();
  const auth = useQuery({ queryKey: ['auth-status'], queryFn: api.authStatus });
  const pinSession = !!auth.data?.pinSession;
  return { can, isAdmin, isPersonal, pinSession, isLoading };
}

/**
 * A page split into sidebar sections at `/<base>/<section>` (route `/<base>/:section?`). Returns the sections the
 * user sees and the one in the URL; `redirect` is set when the URL needs fixing: the bare `/<base>` (to the old
 * `?tab=` it carries, renamed through `legacyKeys`, else the first section) or a section that's unknown or hidden
 * from this user. Other query parameters (`?id=`, `?ebay=`) go along. Render `redirect` when it's set.
 */
export function useSectionRoute<S extends NavSection>(
  base: string,
  sections: S[],
  legacyKeys?: Record<string, string>,
): { visible: S[]; section: S | null; redirect: ReactNode | null } {
  const gate = useNavGate();
  const { section: segment } = useParams<{ section?: string }>();
  const location = useLocation();
  const visible = sections.filter((s) => isAllowed(s, gate));

  if (gate.isLoading) return { visible, section: null, redirect: <LinearProgress /> };

  const params = new URLSearchParams(location.search);
  const { section, redirect } = sectionTarget(visible, segment, params.get('tab'), legacyKeys);
  if (!redirect) return { visible, section: section as S | null, redirect: null };
  params.delete('tab');
  const query = params.toString();
  return {
    visible,
    section: null,
    redirect: <Navigate replace to={`${base}/${section!.key}${query ? `?${query}` : ''}${location.hash}`} />,
  };
}

/** A sectioned page's heading: the page's (or sidebar group's) name small above the section's sidebar label. */
export function SectionHeading({ pageKey, section }: { pageKey: string; section: { labelKey: string; navLabelKey?: string } }) {
  const { t } = useTranslation();
  return (
    <div>
      <Typography variant="overline" color="text.secondary" component="div" sx={{ lineHeight: 1.6 }}>
        {t(pageKey)}
      </Typography>
      <Typography variant="h4" component="h1">
        {t(section.navLabelKey ?? section.labelKey)}
      </Typography>
    </div>
  );
}
