import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// Isolated playground. No proxy to application, authentication or database.
export default defineConfig({
  cacheDir: 'node_modules/.vite-lab',
  optimizeDeps:{ entries:['practice-lab.html'] },
  plugins: [react()],
  server: {
    host: '127.0.0.1', port: 52790, strictPort: true,
    proxy: { '^/mission(?:[?].*)?$': 'http://127.0.0.1:52791', '^/simulate$': 'http://127.0.0.1:52791' },
  },
})

