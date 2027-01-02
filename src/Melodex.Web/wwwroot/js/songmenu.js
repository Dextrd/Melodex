// A song, album or artist's menu (ItemMenu.razor) opens from its row or tile too, where it was pointed at: by
// right-clicking it with a mouse, or pressing and holding it on a touch screen. Links and fields in a row keep their own,
// except a row's own name and cover, and in a row marked .menu-row, which is a link as a whole. Playlists' and folders'
// menus (PlaylistMenu.razor) too, and every other row's (RowMenu.razor, #336): a row is a tr, li or anything marked
// .menu-host. Right-clicking anything else opens Melodex's own menu too, never the browser's (#448): a link its own
// (LinkMenu.razor), a song's, album's or artist's what fits it, any other to open or copy; the player the song playing's
// (PlayerBar.razor);
// a field, or selected text, the text menu (TextMenu.razor), to cut, copy and paste; anywhere else the page's
// (PageMenu.razor). In a menu or a dialog, nothing opens. With Shift held, the browser's own opens anywhere.
// Every menu opens upward when there's no room below it. On a touch screen it grows open from where it was opened and
// shrinks away; with a mouse it fades (#446). A menu opened by pressing and holding chooses with a slide: whatever the
// finger lets go on, once it's moved; a finger that stays still chooses nothing, and leaves the menu open to tap.
(() => {
    // The link menu, told which link before it opens (LinkMenu.razor).
    let linkMenu = null;
    window.melodexLinkMenu = { register: ref => { linkMenu = ref; } };
    const linkButton = () => document.querySelector('.link-menu > .icon-button');

    // A tile is a link as a whole, so it opens from anywhere on it; in a row, links keep their own menu.
    // A row's own name, and its cover, are links to what the row is, so they open the row's menu, which has more.
    const menuOf = target => {
        if (field(target) || target.closest('.menu, .menu-backdrop'))
            return null;
        // A row that's a link as a whole, such as a playlist's, opens it from its link too.
        const tile = target.closest('.tile-wrap') ?? target.closest('.menu-row');
        const link = target.closest('a[href]');
        if (!tile && link) {
            const row = target.closest('tr, li, .menu-host');
            const own = row?.querySelector('a.plain[href]')?.getAttribute('href');
            const button = row?.querySelector('.song-menu > .icon-button');
            return own && own === link.getAttribute('href') && button ? button : null;
        }
        // The nearest row with a menu: a song's in an album's list inside a fetch's, rather than the fetch's.
        for (let row = tile ?? target.closest('tr, li, .menu-host'); row; row = row.parentElement?.closest('tr, li, .menu-host')) {
            const button = row.querySelector('.song-menu > .icon-button');
            if (button)
                return button;
        }
        // The player, the bar or full-screen, with its buttons and sliders: the song playing's (PlayerBar.razor).
        if (target.closest('.player-bar, .now-playing') && !target.closest('.player-queue'))
            return document.querySelector('.player-menu > .icon-button');
        // The queue's and lyrics' pop-ups: their header's menu, from anywhere on them.
        return target.closest('.player-queue')?.querySelector('.menu-host > .song-menu > .icon-button') ?? null;
    };

    // A field to type in, whose menu is the text menu: cut, copy, paste.
    const field = target => {
        const el = target.closest('input, textarea, [contenteditable=""], [contenteditable="true"]');
        if (el?.tagName === 'INPUT' && !/^(text|search|email|url|password|number|tel)$/.test(el.type || 'text'))
            return null;
        return el;
    };

    // Anywhere with no menu of its own, the page's, unless text is selected there to copy.
    // Whether it's on text that's selected, to copy: text selected somewhere else doesn't count.
    const selected = target => {
        const selection = getSelection();
        if (!selection || selection.isCollapsed || !String(selection).trim())
            return false;
        for (let i = 0; i < selection.rangeCount; i++)
            if (selection.getRangeAt(i).intersectsNode(target))
                return true;
        return false;
    };

    const pageMenu = target => {
        if (field(target) || target.closest('a, .menu, .menu-backdrop, dialog, .dialog'))
            return null;
        if (selected(target))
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

    // What a right-click on a link, or on the mini-player, opens from the link menu: the link's address, or "player";
    // null where it isn't for the link menu. A song's own name in its row opens the row's menu, which has more.
    const linkOf = target => {
        if (field(target) || target.closest('.menu, .menu-backdrop, dialog, .dialog'))
            return null;
        const link = target.closest('a[href]');
        return link && !target.closest('.tile-wrap, .menu-row') ? link.href : null;
    };

    // The text menu, told what it's for before it opens (TextMenu.razor): a field, or text selected on the page.
    let textMenu = null, text = null;
    const textButton = () => document.querySelector('.text-menu > .icon-button');
    window.melodexTextMenu = {
        register: ref => { textMenu = ref; },
        // Does what was chosen, to the field or selection it was opened for.
        act: async what => {
            if (!text)
                return;
            const { el, start, end, words } = text;
            const restore = () => {
                if (!el)
                    return;
                el.focus();
                try {
                    if (start != null)
                        el.setSelectionRange(start, end);
                } catch {
                    // A field that can't say where its selection is, such as an email address's.
                }
            };
            const put = value => {
                restore();
                // As if typed, so it can be undone and the page hears of it; by hand where the browser won't.
                if (!document.execCommand('insertText', false, value)) {
                    try {
                        el.setRangeText(value, start ?? 0, end ?? 0, 'end');
                    } catch {
                        el.value = value;
                    }
                    el.dispatchEvent(new Event('input', { bubbles: true }));
                }
            };
            const copy = async () => {
                try {
                    await navigator.clipboard.writeText(words);
                } catch {
                    restore();
                    document.execCommand('copy');
                }
            };
            if (what === 'copy')
                await copy();
            else if (what === 'cut') {
                await copy();
                put('');
            } else if (what === 'paste') {
                try {
                    put(await navigator.clipboard.readText());
                } catch {
                    restore();
                }
            } else if (what === 'all') {
                if (el) {
                    el.focus();
                    el.select?.();
                } else
                    getSelection()?.selectAllChildren(document.querySelector('main') ?? document.body);
            }
        }
    };
    // What the text menu is for, from where it was right-clicked: null when it's for neither.
    const textOf = target => {
        const el = field(target);
        if (el) {
            let start = null, end = null;
            try {
                ({ selectionStart: start, selectionEnd: end } = el);
            } catch {
                // As above.
            }
            const words = start != null && el.value != null ? el.value.slice(start, end) : String(getSelection() ?? '');
            return { el, start, end, words, editable: !el.readOnly && !el.disabled, secret: el.type === 'password' };
        }
        if (selected(target))
            return { el: null, start: null, end: null, words: String(getSelection()).trim(), editable: false, secret: false };
        return null;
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
        const { clientX: x, clientY: y } = e;
        // A field, or selected text: the text menu, to cut, copy or paste.
        const forText = textMenu && textButton() ? textOf(target) : null;
        if (forText) {
            e.preventDefault();
            text = forText;
            textMenu.invokeMethodAsync('Ready', forText.words, forText.editable, forText.secret, !!forText.el,
                !!navigator.clipboard?.readText).then(ready => ready && open(textButton(), x, y));
            return;
        }
        const link = !menuOf(target) && linkMenu && linkButton() ? linkOf(target) : null;
        if (link) {
            e.preventDefault();
            linkMenu.invokeMethodAsync('Ready', link).then(ready => {
                if (ready)
                    open(linkButton(), x, y);
                else if (pageMenu(target))
                    open(pageMenu(target), x, y);
            });
            return;
        }
        const button = menuOf(target) ?? pageMenu(target);
        // A right-click on the backdrop closes the open menu, and opens the one for what's under it, if anything has
        // one (the browser's own menu otherwise).
        if (!button) {
            if (e.target.closest('.menu-backdrop'))
                e.target.closest('.menu-backdrop').click();
            // In a menu, or a dialog, nothing: they're what's open already. Shift gives the browser's.
            if (target.closest('.menu, dialog, .dialog'))
                e.preventDefault();
            return;
        }
        e.preventDefault();
        open(button, e.clientX, e.clientY);
    });

    let timer = null, start = null, opened = false;
    // A menu opened by a press: whether the finger has moved since, to choose by sliding.
    let slide = null;
    const itemAt = (x, y) => document.elementFromPoint(x, y)?.closest('.menu button, .menu a') ?? null;
    const light = item => {
        document.querySelectorAll('.menu .slide-on').forEach(el => el !== item && el.classList.remove('slide-on'));
        item?.classList.add('slide-on');
    };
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
            slide = { x, y, moved: false };
            // Whatever the press had started to select, it opened a menu instead.
            getSelection()?.removeAllRanges();
            navigator.vibrate?.(10);
            open(button, x, y);
        }, 500);
    }, { passive: true });
    const cancel = () => { clearTimeout(timer); timer = null; };
    document.addEventListener('touchmove', e => {
        const { clientX: x, clientY: y } = e.touches[0];
        if (timer && Math.hypot(x - start.x, y - start.y) > 10)
            cancel();
        // The menu is open under the finger: sliding lights what it's on, and doesn't scroll the page.
        if (opened && slide) {
            e.preventDefault();
            getSelection()?.removeAllRanges();
            if (Math.hypot(x - slide.x, y - slide.y) > 10)
                slide.moved = true;
            if (slide.moved)
                light(itemAt(x, y));
        }
    }, { passive: false });
    // Nor does the finger, still down on the menu, start selecting its words.
    document.addEventListener('selectstart', e => { if (opened) e.preventDefault(); });
    document.addEventListener('touchend', e => {
        cancel();
        // The press opened the menu: the tap it ends with isn't also a click on the row. Once the finger has slid, it
        // chooses what it lets go on; if it stayed still, nothing, and the menu stays open to tap.
        if (opened) {
            opened = false;
            e.preventDefault();
            const touch = e.changedTouches[0];
            const item = slide?.moved && touch ? itemAt(touch.clientX, touch.clientY) : null;
            slide = null;
            light(null);
            if (item && !item.disabled)
                item.click();
        }
    });
    document.addEventListener('touchcancel', () => {
        cancel();
        opened = false;
        slide = null;
        light(null);
    });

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
            grow(menu, x, y);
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
        const opener = menu.parentElement?.querySelector(':scope > .icon-button, :scope > button')?.getBoundingClientRect() ?? menu.parentElement.getBoundingClientRect();
        grow(menu, opener.left + opener.width / 2, opener.top + opener.height / 2);
    };

    // It grows open from where it was opened (a touch screen) or fades in (a mouse), by the CSS; this says from where.
    const grow = (menu, x, y) => {
        const rect = menu.getBoundingClientRect();
        const ox = Math.max(0, Math.min(rect.width, x - rect.left)), oy = Math.max(0, Math.min(rect.height, y - rect.top));
        menu.style.transformOrigin = `${ox}px ${oy}px`;
        menu.classList.add('menu-in');
    };

    // A menu closing shrinks away or fades out: it's put back where it was, out of reach, for as long as that takes.
    const still = matchMedia('(prefers-reduced-motion: reduce)');
    const leave = menu => {
        if (still.matches || !menu.classList.contains('menu-in') || typeof menu.showPopover !== 'function')
            return;
        menu.classList.remove('menu-in');
        menu.dataset.leaving = '';
        menu.inert = true;
        document.body.append(menu);
        try {
            menu.popover = 'manual';
            menu.showPopover();
        } catch {
            menu.remove();
            return;
        }
        menu.classList.add('menu-out');
        const gone = () => menu.remove();
        menu.addEventListener('animationend', gone, { once: true });
        setTimeout(gone, 400);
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
        for (const change of changes) {
            for (const node of change.addedNodes)
                if (node.nodeType === 1 && !node.hasAttribute('data-leaving'))
                    (node.matches('.menu') ? [node] : node.querySelectorAll('.menu')).forEach(place);
            for (const node of change.removedNodes)
                if (node.nodeType === 1 && !node.hasAttribute('data-leaving') && !node.isConnected)
                    (node.matches('.menu') ? [node] : [...node.querySelectorAll('.menu')]).forEach(leave);
        }
    }).observe(document.body, { childList: true, subtree: true });
})();
