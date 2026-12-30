// Opened from a phone's home screen (#437), the page is let reach the screen's edges, so app.css can keep what's along
// them clear of its rounded corners and the home bar. In a browser tab the page is left as the browser lays it out.
(function () {
    const standalone = navigator.standalone === true || matchMedia('(display-mode: standalone)').matches
        || matchMedia('(display-mode: fullscreen)').matches;
    if (!standalone)
        return;
    const viewport = document.querySelector('meta[name=viewport]');
    if (viewport && !/viewport-fit/.test(viewport.content))
        viewport.content += ', viewport-fit=cover';
})();
