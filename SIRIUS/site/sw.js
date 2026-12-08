/* SIRUS mobile — service worker minimal.
   Il ne garde que la coquille de l'application : le contenu (compte, jeux)
   vient toujours du réseau pour rester à jour. */
const CACHE = 'sirus-mobile-v1';
const SHELL = ['/mobile.html', '/mobile.webmanifest', '/icon-192.png', '/icon-512.png'];

self.addEventListener('install', evenement => {
  evenement.waitUntil(
    caches.open(CACHE).then(cache => cache.addAll(SHELL)).then(() => self.skipWaiting())
  );
});

self.addEventListener('activate', evenement => {
  evenement.waitUntil(
    caches.keys()
      .then(cles => Promise.all(cles.filter(c => c !== CACHE).map(c => caches.delete(c))))
      .then(() => self.clients.claim())
  );
});

self.addEventListener('fetch', evenement => {
  const requete = evenement.request;

  if (requete.method !== 'GET')
    return;

  // Jamais de cache pour les appels de données (Supabase).
  if (new URL(requete.url).origin !== self.location.origin) {
    return;
  }

  evenement.respondWith(
    fetch(requete)
      .then(reponse => {
        const copie = reponse.clone();
        caches.open(CACHE).then(cache => cache.put(requete, copie)).catch(() => {});
        return reponse;
      })
      .catch(() => caches.match(requete).then(trouve => trouve || caches.match('/mobile.html')))
  );
});
