// Rows of tabs too wide for the screen scroll sideways (#80); this makes that plain (#337). Every .page-tabs row,
// whichever page it's on, fades at an edge with more beyond it, and the open tab glides into view, centred where it
// can be, whenever another tab opens. Each tab is often a page of its own, with a row of its own: a new row starts
// where the last of the same tabs was scrolled to, then glides on, so it never jumps. Blazor redraws them freely: the
// classes set here are only for the fades, and the row's open tab is remembered on the row itself.
(() => {
    let queued = false;
    // Where each row of tabs was last scrolled to, by the tabs it has.
    const left = new Map();
    const tabsOf = row => [...row.children].map(t => t.getAttribute('href') ?? t.textContent.trim()).join('|');

    function fade(row) {
        const back = row.scrollLeft > 1;
        const on = row.scrollLeft + row.clientWidth < row.scrollWidth - 1;
        row.classList.toggle('can-back', back);
        row.classList.toggle('can-on', on);
    }

    function centre(row, tab) {
        const at = tab.getBoundingClientRect().left - row.getBoundingClientRect().left + row.scrollLeft;
        const reduce = matchMedia('(prefers-reduced-motion: reduce)').matches;
        row.scrollTo({ left: at - (row.clientWidth - tab.offsetWidth) / 2, behavior: reduce ? 'instant' : 'smooth' });
    }

    function refresh() {
        queued = false;
        for (const row of document.querySelectorAll('.page-tabs')) {
            const tab = row.querySelector('.active');
            const key = tab ? (tab.getAttribute('href') ?? tab.textContent) : '';
            if (tab && row.dataset.open !== key && row.clientWidth > 0) {
                row.dataset.open = key;
                if (row.scrollWidth > row.clientWidth) {
                    centre(row, tab);
                }
            }
            fade(row);
        }
    }

    function queue() {
        // A new row picks up where the same tabs were left at once, before it's drawn even once at its start.
        for (const row of document.querySelectorAll('.page-tabs:not([data-restored])')) {
            row.dataset.restored = '';
            if (left.has(tabsOf(row)))
                row.scrollLeft = left.get(tabsOf(row));
        }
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
        if (e.target instanceof Element && e.target.classList.contains('page-tabs')) {
            fade(e.target);
            left.set(tabsOf(e.target), e.target.scrollLeft);
        }
    }, { capture: true, passive: true });
    document.fonts?.addEventListener?.('loadingdone', queue);
    queue();
})();
