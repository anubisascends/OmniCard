import { fileURLToPath } from 'node:url';
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// Dev server proxies API/SignalR/scan-image traffic to the ASP.NET Core backend running on :5000,
// so the SPA can be developed against the real API with no CORS setup. In production the built
// static files are served by ASP.NET Core itself (see Phase 7 deployment).
export default defineConfig({
  plugins: [react()],
  resolve: {
    alias: {
      // The label designer (pdfme) only uses its converter for uploaded background PDFs, which labels
      // never have; the stub keeps its ~20 MB PDF engine out of the build.
      '@pdfme/converter': fileURLToPath(new URL('./src/lib/labels/pdfmeConverterStub.ts', import.meta.url)),
    },
  },
  server: {
    port: 5173,
    proxy: {
      '/api': { target: 'http://localhost:5000', changeOrigin: true },
      '/hubs': { target: 'http://localhost:5000', changeOrigin: true, ws: true },
      '/scans': { target: 'http://localhost:5000', changeOrigin: true },
      '/openapi': { target: 'http://localhost:5000', changeOrigin: true },
    },
  },
  build: {
    // Emitted into the web project's wwwroot so ASP.NET Core can serve it.
    outDir: '../wwwroot/app',
    emptyOutDir: true,
    // Three pages: the staff app (index.html), the shell-less customer kiosk (kiosk.html, served at /kiosk
    // by the backend) and the public browsing page (browse.html, served at /browse).
    rollupOptions: {
      input: {
        main: fileURLToPath(new URL('./index.html', import.meta.url)),
        kiosk: fileURLToPath(new URL('./kiosk.html', import.meta.url)),
        browse: fileURLToPath(new URL('./browse.html', import.meta.url)),
      },
    },
  },
  base: '/app/',
});
