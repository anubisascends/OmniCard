import { createContext, useContext, useMemo, type ReactNode } from 'react';
import type { SiteDto } from '../api/types';
import { useUserPreference } from '../lib/userPreferences';
import { useSites } from './useSites';

/**
 * The app-wide site filter picked in the top bar (next to the game picker). `siteId` is undefined for
 * "All Sites". Remembered per user (preference `site`). A remembered site the user can no longer read —
 * or any site while only one exists — reads as All Sites. The server still limits every read to the sites
 * the user may see; this only narrows further.
 */
interface SiteContextValue {
  siteId: number | undefined;
  setSiteId: (siteId: number | undefined) => void;
  /** The sites the user can see, default first. */
  sites: SiteDto[];
  /** More than one site visible: the picker (and site columns) only show then. */
  multiSite: boolean;
}

const SiteContext = createContext<SiteContextValue | undefined>(undefined);

export function SiteProvider({ children }: { children: ReactNode }) {
  const [pref, setPref] = useUserPreference<{ siteId: number | null }>('site', { siteId: null });
  const { sites, multiSite, isLoading } = useSites();
  const stored = typeof pref.siteId === 'number' ? pref.siteId : undefined;
  // Until the site list arrives, trust the remembered site so pages don't load everything first.
  const siteId = stored === undefined ? undefined : isLoading ? stored : multiSite && sites.some((s) => s.id === stored) ? stored : undefined;

  const value = useMemo<SiteContextValue>(
    () => ({ siteId, setSiteId: (id) => setPref({ siteId: id ?? null }), sites, multiSite }),
    [siteId, setPref, sites, multiSite],
  );
  return <SiteContext.Provider value={value}>{children}</SiteContext.Provider>;
}

export function useSite() {
  const ctx = useContext(SiteContext);
  if (!ctx) throw new Error('useSite must be used within SiteProvider');
  return ctx;
}
