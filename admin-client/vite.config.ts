import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import { fileURLToPath, URL } from 'node:url'
import { readFileSync } from 'node:fs'

const target = process.env.SENSEI_API_PROXY_TARGET ?? 'http://localhost:5062'
// The local ASP.NET certificate is trusted by Windows, not by Node's CA bundle.
const backend = { target, secure: !/^https:\/\/localhost(?::\d+)?$/.test(target) }
const proxy = { '/api': backend, '/health': backend }
const https = process.env.SENSEI_WEB_HTTPS_CERT && process.env.SENSEI_WEB_HTTPS_KEY ? {
  cert: readFileSync(process.env.SENSEI_WEB_HTTPS_CERT), key: readFileSync(process.env.SENSEI_WEB_HTTPS_KEY),
} : undefined
export default defineConfig({
  base: process.env.SENSEI_ADMIN_BASE_PATH ?? '/',
  plugins: [react(), tailwindcss()],
  resolve: {
    alias: { '@': fileURLToPath(new URL('../client/src', import.meta.url)) },
    dedupe: ['react', 'react-dom', 'react-router', 'react-router-dom'],
  },
  server: {
    port: 5175, strictPort: true, https,
    fs: { allow: [fileURLToPath(new URL('.', import.meta.url)), fileURLToPath(new URL('../client', import.meta.url))] },
    proxy,
  },
  preview: { port: 5175, https, proxy },
})
