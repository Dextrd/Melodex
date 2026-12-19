// A song, album or artist's menu (ItemMenu.razor) opens from its row or tile too, where it was pointed at: by
// right-clicking it with a mouse, or pressing and holding it on a touch screen. Links and fields in a row keep their own,
// except in a row marked .menu-row, which is a link as a whole. Playlists' and folders' menus (PlaylistMenu.razor) too,
// and every other row's (RowMenu.razor, #336): a row is a tr, li or anything marked .menu-host. Anywhere else, the
// page's own menu opens (PageMenu.razor), except on links, fields and selected text, which keep the browser's; and
// with Shift held, the browser's opens anywhere.
// Every menu opens upward when there's no room below it.
(() => {
    // A tile is a link as a whole, so it opens from anywhere on it; in a row, links keep their own menu.
    const menuOf = target => {
        if (target.closest('input, textarea, select, [contenteditable], .menu, .menu-backdrop'))
            return null;
        // A row that's a link as a whole, such as a playlist's, opens it from its link too.
        const tile = target.closest('.tile-wrap') ?? target.closest('.menu-row');
        if (!tile && target.closest('a'))
            return null;
        // The nearest row with a menu: a song's in an album's list inside a fetch's, rather than the fetch's.
        for (let row = tile ?? target.closest('tr, li, .menu-host'); row; row = row.parentElement?.closest('tr, li, .menu-host')) {
            const button = row.querySelector('.song-menu > .icon-button');
            if (button)
                return button;
        }
        return null;
    };

    // Anywhere with no menu of its own, the page's, unless text is selected there to copy.
    const pageMenu = target => {
        if (target.closest('input, textarea, select, [contenteditable], a, .menu, .menu-backdrop, .player, dialog, .dialog'))
            return null;
        if (String(getSelection() ?? '').trim())
            return null;
        return document.querySelector('.page-menu > .icon-button');
    };

    // Where a right-click or a press was, for the menu it opens to appear there rather than by its button.
    let at = null;

    // With a menu open, its backdrop covers the page: what's under it, where it was pointed at, is what a right-click
    // or a press there is for.
    const under = (target, x, y) => target.closest('.menu-backdrop')
        ? document.elementsFromPoint(x, y).find(el => !el.closest('.menu-backdrop, .menu')) ?? target
        : target;

    // Closes the menu that's open, if any, and opens the button's afresh where it was pointed at.
    const open = (button, x, y) => {
        document.querySelector('.menu-backdrop')?.click();
        at = { x, y, time: Date.now() };
        // After the open menu has closed, so its button opens it again rather than closing it.
        setTimeout(() => button.click());
    };

    document.addEventListener('contextmenu', e => {
        // Shift and a right-click: the browser's own menu, wherever it is.
        if (e.shiftKey)
            return;
        const target = under(e.target, e.clientX, e.clientY);
        // A touch screen's press is handled below, so it doesn't open and close again; the page's menu is for a mouse.
        if (e.pointerType === 'touch') {
            if (menuOf(target))
                e.preventDefault();
            return;
        }
        const button = menuOf(target) ?? pageMenu(target);
        // A right-click on the backdrop closes the open menu, and opens the one for what's under it, if anything has
        // one (the browser's own menu otherwise).
        if (!button) {
            if (e.target.closest('.menu-backdrop'))
                e.target.closest('.menu-backdrop').click();
            return;
        }
        e.preventDefault();
        open(button, e.clientX, e.clientY);
    });

    let timer = null, start = null, opened = false;
    document.addEventListener('touchstart', e => {
        if (e.touches.length !== 1)
            return;
        const { clientX: x, clientY: y } = e.touches[0];
        // Pressing elsewhere with a menu open opens that one instead, as a right-click does.
        const button = menuOf(under(e.target, x, y));
        if (!button)
            return;
        start = { x, y };
        timer = setTimeout(() => {
            timer = null;
            opened = true;
            navigator.vibrate?.(10);
            open(button, x, y);
        }, 500);
    }, { passive: true });
    const cancel = () => { clearTimeout(timer); timer = null; };
    document.addEventListener('touchmove', e => {
        if (timer && Math.hypot(e.touches[0].clientX - start.x, e.touches[0].clientY - start.y) > 10)
            cancel();
    }, { passive: true });
    document.addEventListener('touchend', e => {
        cancel();
        // The press opened the menu: the tap it ends with isn't also a click on the row.
        if (opened) {
            opened = false;
            e.preventDefault();
        }
    });
    document.addEventListener('touchcancel', cancel);

    // Any menu that opens where there's no room for it below, above the player bar, opens upward instead, if there's
    // more room there; one that would run off the side is moved back on. One opened by a right-click or a press opens where
    // it was.
    const place = menu => {
        if (at && Date.now() - at.time < 1000) {
            const { x, y } = at;
            at = null;
            const player = document.querySelector('.player');
            const floor = player && player.offsetParent ? Math.min(innerHeight, player.getBoundingClientRect().top) : innerHeight;
            // Its button keeps its own look: it wasn't the button that was clicked.
            menu.classList.add('at-pointer');
            Object.assign(menu.style, { position: 'fixed', right: 'auto', bottom: 'auto', translate: 'none' });
            const { width, height } = menu.getBoundingClientRect();
            menu.style.left = `${Math.max(8, Math.min(x, innerWidth - 8 - width))}px`;
            // Below the pointer, or above it; failing both, as near it as the window has room for.
            menu.style.top = `${y + height <= floor - 8 ? y : y - height >= 8 ? y - height : Math.max(8, floor - 8 - height)}px`;
            lift(menu);
            return;
        }
        const rect = menu.getBoundingClientRect();
        // And sideways, back onto the screen if it would run off an edge.
        const over = Math.min(0, innerWidth - 8 - rect.right) || Math.max(0, 8 - rect.left);
        if (over)
            menu.style.translate = `${over}px 0`;
        const player = document.querySelector('.player');
        const floor = player && player.offsetParent ? Math.min(innerHeight, player.getBoundingClientRect().top) : innerHeight;
        if (rect.bottom > floor - 8) {
            const opener = menu.parentElement.getBoundingClientRect();
            if (opener.top - rect.height > 8 || opener.top > floor - opener.bottom)
                menu.classList.add('up');
        }
        lift(menu);
    };

    // Every menu is drawn on top of everything, whatever the page's layers (#336): it goes where it is into the
    // browser's top layer, as does its backdrop just below it, so nothing on the page shows above it or takes its
    // clicks, and no box that scrolls cuts it off. It stays put there, so it closes if the page scrolls under it.
    const lift = menu => {
        if (!menu.isConnected || typeof menu.showPopover !== 'function')
            return;
        const rect = menu.getBoundingClientRect();
        const backdrop = menu.previousElementSibling?.classList.contains('menu-backdrop') ? menu.previousElementSibling : null;
        try {
            if (backdrop) {
                backdrop.popover = 'manual';
                backdrop.showPopover();
            }
            Object.assign(menu.style, { position: 'fixed', left: `${rect.left}px`, top: `${rect.top}px`, right: 'auto', bottom: 'auto', translate: 'none' });
            menu.popover = 'manual';
            menu.showPopover();
        } catch {
            // Already shown, or gone meanwhile.
        }
    };
    document.addEventListener('scroll', e => {
        const open = document.querySelector('.menu:popover-open');
        // Only a scroll that moves what it was opened from: not one inside the menu, or of a row of tabs elsewhere.
        const box = e.target === document ? document.documentElement : e.target;
        if (open && box instanceof Node && !open.contains(box) && box.contains(open.parentElement))
            open.parentElement.querySelector(':scope > .menu-backdrop')?.click();
    }, { capture: true, passive: true });

    new MutationObserver(changes => {
        for (const change of changes)
            for (const node of change.addedNodes)
                if (node.nodeType === 1)
                    (node.matches('.menu') ? [node] : node.querySelectorAll('.menu')).forEach(place);
    }).observe(document.body, { childList: true, subtree: true });
})();
