// Covers load through one loader (#372), so what matters goes first on a slow connection:
// - a few at a time, the ones on screen before those just off it;
// - one that scrolls far out of view, or whose page is left, stops downloading, and starts again if it's seen again;
// - all wait while a song is starting or a page is loading its own data (melodexCovers.hold), for up to a few seconds.
// A cover is an <img data-cover="address" data-width="about how wide, in CSS pixels">, without a src: the loader fetches
// the picture at the size it's shown (#369), and gives it to the image once it's in.
const sizes = [160, 320, 640, 1024];
const most = 4;
// A hold longer than this is let go: covers shouldn't wait forever on a song that won't start.
const longestHold = 8000;

let holds = 0;
let heldSince = 0;
// In or near view and yet to load, in the order they came into view.
const near = new Set();
// Loading, and how to stop each.
const loading = new Map();
// Loaded, or given up on, or waiting for the server to find their picture.
const settled = new WeakSet();

window.melodexCovers = {
    hold(on) {
        if (on) {
            if (holds++ === 0) {
                heldSince = performance.now();
                setTimeout(next, longestHold + 50);
            }
        } else if (holds > 0 && --holds === 0) {
            next();
        }
    },
};

function held() {
    if (holds > 0 && performance.now() - heldSince > longestHold)
        holds = 0;
    return holds > 0;
}

// Melodex's own pictures take a size; others (an upload being previewed, say) come as they are.
function canSize(url) {
    return url.startsWith('api/v1/') && !url.includes('size=')
        && (url.includes('/artwork/') || url.split('?')[0].endsWith('/cover'));
}

function address(img) {
    const url = img.dataset.cover;
    if (!canSize(url))
        return url;
    const shown = (img.clientWidth || Number(img.dataset.width) || 48) * (window.devicePixelRatio || 1);
    const size = sizes.find(s => s >= shown);
    return size ? `${url}${url.includes('?') ? '&' : '?'}size=${size}` : url;
}

const view = new IntersectionObserver(entries => {
    for (const entry of entries) {
        const img = entry.target;
        if (entry.isIntersecting) {
            if (!settled.has(img) && !loading.has(img))
                near.add(img);
        } else {
            near.delete(img);
            stop(img);
        }
    }
    next();
}, { rootMargin: '300px' });

function watch(img) {
    view.observe(img);
}

function unwatch(img) {
    view.unobserve(img);
    near.delete(img);
    stop(img);
}

// Stopped part way, it's asked for again once it's in view again.
function stop(img) {
    const controller = loading.get(img);
    if (!controller)
        return;
    loading.delete(img);
    controller.abort();
}

function onScreen(img) {
    const box = img.getBoundingClientRect();
    return box.bottom > 0 && box.top < innerHeight && box.right > 0 && box.left < innerWidth;
}

function next() {
    while (loading.size < most && near.size > 0 && !held()) {
        let img = null;
        for (const candidate of near) {
            if (onScreen(candidate)) {
                img = candidate;
                break;
            }
            img ??= candidate;
        }
        near.delete(img);
        if (img.isConnected && img.dataset.cover)
            load(img);
    }
}

// Pictures from elsewhere can't be fetched (their sites don't allow it): the image is given them as they are.
const ours = url => new URL(url, document.baseURI).origin === location.origin;

async function load(img) {
    if (!ours(img.dataset.cover)) {
        settled.add(img);
        img.src = img.dataset.cover;
        return;
    }
    const controller = new AbortController();
    loading.set(img, controller);
    try {
        const response = await fetch(address(img), { signal: controller.signal });
        if (response.ok) {
            const picture = URL.createObjectURL(await response.blob());
            if (loading.get(img) !== controller) {
                URL.revokeObjectURL(picture);
                return;
            }
            settled.add(img);
            // Once shown, the picture's kept by the image itself.
            img.addEventListener('load', () => URL.revokeObjectURL(picture), { once: true });
            img.addEventListener('error', () => URL.revokeObjectURL(picture), { once: true });
            img.src = picture;
        } else {
            settled.add(img);
            // 503 while the server's still fetching it; 404 when there's none.
            failed(img, response.status === 503);
        }
    } catch {
        if (controller.signal.aborted)
            return;
        settled.add(img);
        failed(img, true);
    } finally {
        if (loading.get(img) === controller)
            loading.delete(img);
        next();
    }
}

// Images come and go as pages change: those new are watched, and those gone stop loading.
const each = (node, action) => {
    if (node.nodeType !== Node.ELEMENT_NODE)
        return;
    if (node.matches('img[data-cover]'))
        action(node);
    for (const img of node.querySelectorAll('img[data-cover]'))
        action(img);
};

new MutationObserver(changes => {
    for (const change of changes) {
        if (change.type === 'attributes') {
            // Another picture for the same image: started afresh.
            const img = change.target;
            unwatch(img);
            settled.delete(img);
            if (img.dataset.cover)
                watch(img);
            continue;
        }
        for (const node of change.removedNodes)
            each(node, unwatch);
        for (const node of change.addedNodes)
            each(node, watch);
    }
}).observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['data-cover'] });
document.querySelectorAll('img[data-cover]').forEach(watch);

// A picture that didn't load. While the server is still fetching one it's asked after, with the others waiting, in
// one request every couple of seconds, which leaves the browser's few connections to the server free for the page.
const waiting = new Set();
const every = 2000;
const maxChecks = 150;
let timer = null;

function failed(img, later) {
    // Not shown broken while it's asked after (a mosaic's parts show; a cover's picture waits hidden anyway).
    img.dataset.failed = '';
    if (img.closest('.playlist-mosaic'))
        window.melodexMosaicPart(img, true);
    if (!later) {
        blank(img);
        return;
    }
    waiting.add(img);
    timer ??= setTimeout(check, every);
}

// An image's picture that the browser couldn't show.
window.melodexCoverFailed = img => failed(img, false);

const path = img => new URL(img.dataset.cover, document.baseURI).pathname;

// A cover's own placeholder shows, or a mosaic part's.
function blank(img) {
    const holder = img.parentElement;
    if (holder && !holder.classList.replace('pending', 'blank'))
        holder.classList.add('blank');
}

async function check() {
    const covers = [...waiting].filter(img => img.isConnected && img.dataset.cover);
    waiting.clear();
    let states = {};
    if (covers.length > 0) {
        try {
            const response = await fetch('api/v1/artwork/status', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify([...new Set(covers.map(path))]),
            });
            if (response.ok)
                states = await response.json();
        } catch {
        }
    }
    for (const img of covers) {
        if (!img.isConnected)
            continue;
        const checks = Number(img.dataset.checks || 0) + 1;
        img.dataset.checks = checks;
        const state = states[path(img)];
        if (state === 'none' || (state !== 'ready' && checks >= maxChecks)) {
            blank(img);
        } else if (state === 'ready') {
            // Loaded again through the loader, once it's in view.
            settled.delete(img);
            view.unobserve(img);
            view.observe(img);
        } else {
            waiting.add(img);
        }
    }
    timer = waiting.size > 0 ? setTimeout(check, every) : null;
}

// A playlist's four covers show together once they're all in (or given up on), not one by one as each arrives.
window.melodexMosaicPart = function (img, gaveUp = false) {
    img.dataset.settled = '';
    if (!gaveUp && img.naturalWidth > 0)
        delete img.dataset.failed;
    const mosaic = img.closest('.playlist-mosaic');
    if (!mosaic || [...mosaic.querySelectorAll('img')].some(part => !('settled' in part.dataset)))
        return;
    mosaic.classList.replace('pending', 'loaded');
};
