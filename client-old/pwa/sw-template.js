/* The build injects the complete versioned application shell; private APIs are never cached. */
const CACHE = '__CACHE__'
const SHELL = __SHELL__
self.addEventListener('install', event => {
  event.waitUntil(caches.open(CACHE).then(cache => cache.addAll(SHELL)))
})
self.addEventListener('activate', event => {
  event.waitUntil(caches.keys().then(keys => Promise.all(keys.filter(key => key.startsWith('sensei-shell-') && key !== CACHE).map(key => caches.delete(key)))).then(() => self.clients.claim()))
})
self.addEventListener('message', event => {
  if (event.data === 'activate') self.skipWaiting()
})
self.addEventListener('fetch', event => {
  const request = event.request
  const url = new URL(request.url)
  if (request.method !== 'GET' || url.origin !== self.location.origin || url.pathname.startsWith('/api/') || url.pathname.startsWith('/connect/') || url.pathname.startsWith('/auth/') || url.pathname.startsWith('/signin-') || url.pathname.startsWith('/.well-known/')) return
  if (request.mode === 'navigate') {
    event.respondWith(caches.open(CACHE).then(cache => cache.match('/index.html', { ignoreVary: true })).then(response => response || fetch(request)))
  } else if (SHELL.includes(url.pathname)) {
    event.respondWith(caches.open(CACHE).then(cache => cache.match(url.pathname, { ignoreVary: true })).then(response => response || fetch(request)))
  }
})
