import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'

// Built straight into the server's wwwroot: the server hosts the interface.
// base './' keeps every asset URL relative, so the same build works at / and under /srv/.
export default defineConfig({
  base: './',
  plugins: [react(), tailwindcss()],
  build: {
    outDir: '../src/AthenaeumServer/wwwroot',
    emptyOutDir: true,
    chunkSizeWarningLimit: 900,
  },
  server: {
    proxy: {
      '/api': 'http://127.0.0.1:8100',
      '/img': 'http://127.0.0.1:8100',
    },
  },
})
