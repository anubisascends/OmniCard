import { StrictMode, useMemo } from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { CssBaseline, ThemeProvider, useMediaQuery } from '@mui/material';
import { buildTheme } from '../theme';
import { BrowseApp } from './BrowseApp';
import '../i18n';

// The public browsing page (served at /browse): its own page with no staff shell, sign-in or router. It only
// reads from /api/public/browse, which anyone may do. The server sends it with a strict Content-Security-Policy.

const queryClient = new QueryClient({
  defaultOptions: { queries: { retry: false, refetchOnWindowFocus: false } },
});

function Root() {
  const prefersDark = useMediaQuery('(prefers-color-scheme: dark)');
  // The same size as the kiosk it mirrors.
  const theme = useMemo(() => buildTheme(prefersDark ? 'dark' : 'light', 16), [prefersDark]);

  return (
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <QueryClientProvider client={queryClient}>
        <BrowseApp />
      </QueryClientProvider>
    </ThemeProvider>
  );
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <Root />
  </StrictMode>,
);
