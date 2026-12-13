import { defineConfig } from 'vitest/config'
import react from '@vitejs/plugin-react'
import { VitePWA } from 'vite-plugin-pwa'

// API_URL – inny adres API (domyślnie http://localhost:5000).
const api = process.env.API_URL ?? 'http://localhost:5000'

export default defineConfig({
  plugins: [
    react(),
    // Aplikacja instalowana na telefonie i otwierana bez internetu. Dane offline trzymamy sami w IndexedDB
    // (src/offline) – service worker zapisuje tylko pliki aplikacji, nigdy odpowiedzi /api.
    VitePWA({
      registerType: 'autoUpdate',
      includeAssets: ['icon.svg', 'apple-touch-icon.png'],
      manifest: {
        name: 'Wyjazdy',
        short_name: 'Wyjazdy',
        description: 'Koszty, uczestnicy i plan wyjazdów',
        lang: 'pl',
        start_url: '/',
        scope: '/',
        display: 'standalone',
        background_color: '#f5f6f8',
        theme_color: '#1f6feb',
        icons: [
          { src: 'icon-192.png', sizes: '192x192', type: 'image/png' },
          { src: 'icon-512.png', sizes: '512x512', type: 'image/png' },
          { src: 'icon-maskable-512.png', sizes: '512x512', type: 'image/png', purpose: 'maskable' },
        ],
      },
      workbox: {
        globPatterns: ['**/*.{js,css,html,svg,png,webmanifest}'],
        navigateFallback: '/index.html',
        navigateFallbackDenylist: [/^\/api\//],
        // Kafelki mapy (jedyne odpowiedzi /api w pamięci service workera): obejrzane okolice działają też offline.
        runtimeCaching: [{
          urlPattern: ({ url }) => url.pathname.startsWith('/api/tiles/'),
          handler: 'CacheFirst',
          options: { cacheName: 'map-tiles', expiration: { maxEntries: 3000, maxAgeSeconds: 30 * 24 * 3600 }, cacheableResponse: { statuses: [200] } },
        }],
      },
    }),
  ],
  // .ts.net – adres Tailscale (start.cmd -Tailscale); Vite domyślnie blokuje nieznane nazwy hostów.
  server: { proxy: { '/api': api }, allowedHosts: ['.ts.net'] },
  preview: { proxy: { '/api': api }, allowedHosts: ['.ts.net'] },
  test: { environment: 'node' },
})
