// Wakes the server before the rest of the site loads: on the free host it sleeps when nobody asks.
// The failure is ignored on purpose: nothing depends on this answer, and the site's own requests
// meet the same server and are the ones that tell the person.
fetch('/api/warm-up', { credentials: 'omit', cache: 'no-store' }).catch(() => {});
