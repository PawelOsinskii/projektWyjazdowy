import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// API_URL – inny adres API (domyślnie http://localhost:5000).
export default defineConfig({
  plugins: [react()],
  server: { proxy: { '/api': process.env.API_URL ?? 'http://localhost:5000' } },
})
