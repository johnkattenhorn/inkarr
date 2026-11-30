const CACHE_NAME = 'inkarr-shell-v3';
const PRESERVED_CACHES = new Set([CACHE_NAME, 'inkarr-offline-books-v1']);
const SHELL_ASSETS = [
  '/',
  '/index.html',
  '/manifest.webmanifest',
  '/logo.svg',
  '/cover-placeholder.svg',
];

self.addEventListener('install', (event) => {
  event.waitUntil(
    caches
      .open(CACHE_NAME)
      .then((cache) => cache.addAll(SHELL_ASSETS))
      .then(() => self.skipWaiting()),
  );
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    caches
      .keys()
      .then((keys) =>
        Promise.all(keys.filter((k) => !PRESERVED_CACHES.has(k)).map((k) => caches.delete(k))),
      )
      .then(() => self.clients.claim()),
  );
});

self.addEventListener('fetch', (event) => {
  const url = new URL(event.request.url);
  const lowerPath = url.pathname.toLowerCase();
  if (
    event.request.method !== 'GET' ||
    url.origin !== self.location.origin ||
    lowerPath === '/api' ||
    lowerPath.startsWith('/api/') ||
    lowerPath === '/opds' ||
    lowerPath.startsWith('/opds/')
  ) {
    return;
  }

  event.respondWith(
    fetch(event.request)
      .then((response) => {
        const cacheControl = (response.headers.get('cache-control') ?? '').toLowerCase();
        const isPrivateOrNoStore =
          cacheControl.includes('no-store') || cacheControl.includes('private');
        if (response.ok && url.origin === self.location.origin && !isPrivateOrNoStore) {
          const clone = response.clone();
          void caches.open(CACHE_NAME).then((cache) => cache.put(event.request, clone));
        }
        return response;
      })
      .catch(() => caches.open(CACHE_NAME).then((cache) => cache.match(event.request))),
  );
});
