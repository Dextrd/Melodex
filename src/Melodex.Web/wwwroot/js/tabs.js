// Rows of tabs too wide for the screen scroll sideways (#80); this makes that plain (#337). Every .page-tabs row,
// whichever page it's on, fades at an edge with more beyond it, and the open tab is scrolled into view, centred where
// it can be, when the row first shows and whenever another tab opens. Blazor redraws them freely: the classes set here
// are only for the fades, and the row's open tab is remembered on the row itself.
(() => {
    let queued = false;

    function fade(row) {
        const back = row.scrollLeft > 1;
        const on = row.scrollLeft + row.clientWidth < row.scrollWidth - 1;
        row.classList.toggle('can-back', back);
        row.classList.toggle('can-on', on);
    }

    function centre(row, tab) {
        const left = tab.getBoundingClientRect().left - row.getBoundingClientRect().left + row.scrollLeft;
        row.scrollTo({ left: left - (row.clientWidth - tab.offsetWidth) / 2, behavior: 'instant' });
    }

    function refresh() {
        queued = false;
        for (const row of document.querySelectorAll('.page-tabs')) {
            const tab = row.querySelector('.active');
            const key = tab ? (tab.getAttribute('href') ?? tab.textContent) : '';
            if (tab && row.dataset.open !== key && row.clientWidth > 0) {
                row.dataset.open = key;
                if (row.scrollWidth > row.clientWidth)
                    centre(row, tab);
            }
            fade(row);
        }
    }

    function queue() {
        if (!queued) {
            queued = true;
            requestAnimationFrame(refresh);
        }
    }

    new MutationObserver(queue).observe(document.documentElement,
        { subtree: true, childList: true, attributes: true, attributeFilter: ['class'] });
    addEventListener('resize', queue);
    // Scrolling doesn't bubble, but it can be caught on its way down.
    document.addEventListener('scroll', e => {
        if (e.target instanceof Element && e.target.classList.contains('page-tabs'))
            fade(e.target);
    }, { capture: true, passive: true });
    document.fonts?.addEventListener?.('loadingdone', queue);
    queue();
})();
