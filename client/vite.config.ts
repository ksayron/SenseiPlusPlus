import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import { fileURLToPath, URL } from 'node:url'
import { readFileSync } from 'node:fs'
import { createHash } from 'node:crypto'

const proxyTarget = process.env.SENSEI_API_PROXY_TARGET ?? 'http://localhost:5062'
const backendProxy = { target: proxyTarget, secure: !/^https:\/\/localhost(?::\d+)?$/.test(proxyTarget) }
const localHttps = process.env.SENSEI_WEB_HTTPS_CERT && process.env.SENSEI_WEB_HTTPS_KEY ? {
  cert: readFileSync(process.env.SENSEI_WEB_HTTPS_CERT), key: readFileSync(process.env.SENSEI_WEB_HTTPS_KEY),
} : undefined
const backendRoutes = { '/media': backendProxy, '/realtime': { ...backendProxy, ws: true }, '/api': backendProxy, '/signin-google': backendProxy, '/signin-github': backendProxy, '^/connect/': backendProxy, '/.well-known': backendProxy, '/health': backendProxy }

export default defineConfig({
  plugins: [react(), tailwindcss(), {
    name: 'sensei-offline-shell',
    configureServer(server) {
      server.middlewares.use('/sw.js', (_request, response) => {
        response.setHeader('Content-Type', 'application/javascript')
        response.setHeader('Cache-Control', 'no-store')
        response.end(readFileSync(fileURLToPath(new URL('./pwa/sw-development.js', import.meta.url))))
      })
    },
    generateBundle(_options, bundle) {
      const shell = ['/index.html', '/manifest.webmanifest', '/sensei-icon.svg', '/sensei-icon-192.png', '/sensei-icon-512.png', ...Object.keys(bundle).filter(name => name.startsWith('assets/')).map(name => '/' + name)]
      const template = readFileSync(fileURLToPath(new URL('./pwa/sw-template.js', import.meta.url)), 'utf8')
      const fingerprint = createHash('sha256').update(JSON.stringify(shell)).update(template).update(readFileSync(fileURLToPath(new URL('./index.html', import.meta.url))))
      for (const asset of ['manifest.webmanifest', 'sensei-icon.svg', 'sensei-icon-192.png', 'sensei-icon-512.png']) fingerprint.update(readFileSync(fileURLToPath(new URL('./public/' + asset, import.meta.url))))
      const hash = fingerprint.digest('hex').slice(0, 16)
      this.emitFile({ type: 'asset', fileName: 'sw.js', source: template.replace('__CACHE__', 'sensei-shell-' + hash).replace('__SHELL__', JSON.stringify(shell)) })
    },
  }],
  resolve: { alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) } },
  build: {
    rollupOptions: { input: {
      app: fileURLToPath(new URL('./index.html', import.meta.url)),
      demo: fileURLToPath(new URL('./ui-demo.html', import.meta.url)),
    } },
  },
  server: {
    https: localHttps,
    port: 5173,
    fs: { allow: [fileURLToPath(new URL('.', import.meta.url)), fileURLToPath(new URL('../docs', import.meta.url))] },
    proxy: backendRoutes,
  },
  preview: { https: localHttps, proxy: backendRoutes },
})
