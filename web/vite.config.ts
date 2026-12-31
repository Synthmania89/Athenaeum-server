import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import { readdirSync, readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { brotliCompressSync, constants } from 'node:zlib'

/** Scripts and styles are packed once, here, as tight as can be: a third less to send than what the server packs in a hurry, and nothing to pack for it. */
const packed = (dir: string) => ({
  name: 'packed', apply: 'build' as const,
  closeBundle() {
    for (const f of readdirSync(join(dir, 'assets'))) if (/\.(js|css)$/.test(f)) {
      const all = readFileSync(join(dir, 'assets', f)); if (all.length < 1500) continue
      writeFileSync(join(dir, 'assets', `${f}.br`), brotliCompressSync(all, { params: { [constants.BROTLI_PARAM_QUALITY]: 11, [constants.BROTLI_PARAM_SIZE_HINT]: all.length } }))
    }
  },
})

// Built straight into the server's wwwroot: the server hosts the interface.
// base './' keeps every asset URL relative, so the same build works at / and under /srv/.
export default defineConfig({
  base: './',
  plugins: [react(), tailwindcss(), packed('../src/AthenaeumServer/wwwroot')],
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
