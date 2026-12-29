// Angular's service worker, which opens the portal from the disk only when a request fails. A server that answers with an
// error of the proxy, or not at all, is as good as none.
const PATIENCE = 6000;
const fetchNow = self.fetch.bind(self);

self.fetch = async (request, options) => {
    const isPage =
        request.mode === 'navigate' ||
        /\/assets\/appconfig[^/]*\.json$/.test(new URL(request.url ?? request, self.location).pathname);
    if (!isPage) {
        return fetchNow(request, options);
    }

    let timer;
    const tooLate = new Promise((_, reject) => {
        timer = setTimeout(() => reject(new TypeError('The server does not answer.')), PATIENCE);
    });
    try {
        const response = await Promise.race([fetchNow(request, options), tooLate]);
        if ([502, 503, 504].includes(response.status)) {
            throw new TypeError(`The server answered with ${response.status}.`);
        }
        return response;
    } finally {
        clearTimeout(timer);
    }
};

self.importScripts('./ngsw-worker.js');
