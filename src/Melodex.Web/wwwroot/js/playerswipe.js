// On a touch screen, the player opens and closes with a swipe (#439), as music apps' do. Swiping up on the mini-player
// opens the full-screen player at once and raises it with the finger from the bottom of the screen; swiping the
// full-screen player down lowers it with the finger. It fades with how far it is from open: half up, half there. Let go
// far enough, or flicked, it carries on open or shut at the speed it was going; otherwise it eases back. Tapping the
// mini-player still opens it, and a swipe isn't also a tap. Dragging the progress bar or volume, scrolling the queue or
// lyrics, and reordering the queue still do what they do, as swipes starting there are left alone. Moved at most once a
// frame, and it picks up from where the finger is once it's clearly up or down rather than jumping there. The page never
// scrolls under it: app.css gives both touch-action none, so the browser leaves every move to this.
(() => {
    const slop = 10;
    // Let go this far up or down (of the screen's height), or flicked this fast (pixels a millisecond), it carries on.
    const far = 0.25, flick = 0.5;
    // How long what's left of the way takes once let go: as fast as the finger was going, within these.
    const shortest = 280, longest = 540;
    const ease = 'cubic-bezier(.22, .61, .36, 1)';

    // What's being swiped: 'open' from the mini-player, 'close' on the full-screen player. It stays set until the player
    // has settled, for a swipe let go before the player was even drawn to settle once it is.
    let kind = null, touching = false, startX = 0, startY = 0, from = 0, dy = 0, swiping = false, frame = 0, height = 1;
    let track = [];
    let watching = null;
    // How it settles once let go, when it's let go before the player's there to settle: open or not, and how fast.
    let pending = null;

    const player = () => document.querySelector('.now-playing');

    // How far down it is, from 0 (open) to the screen's height (out of sight).
    const offset = () => kind === 'open' ? Math.min(height, Math.max(0, height + dy)) : Math.min(height, Math.max(0, dy));
    const fade = at => String(Math.max(0, Math.min(1, 1 - at / height)));

    // Its own look while it follows the finger: no animation of its own, where the finger has it, as faded as it is far.
    // (A class rather than its own style, so that once open it doesn't play its opening again, and closing still can.)
    const place = (el, at) => {
        el.classList.add('swiped', 'moving');
        el.style.transition = 'none';
        el.style.willChange = 'transform, opacity';
        el.style.transform = `translate3d(0, ${at}px, 0)`;
        el.style.opacity = fade(at);
    };

    const draw = () => {
        frame = 0;
        const el = player();
        if (el)
            place(el, offset());
    };
    const schedule = () => { frame ||= requestAnimationFrame(draw); };

    // Slides it the rest of the way at about the speed it was let go, then leaves it there: open, or shut and gone.
    const finish = (open, speed) => {
        const el = player();
        if (!el) {
            kind = null;
            return;
        }
        const at = offset(), to = open ? 0 : height;
        const ms = Math.round(Math.max(shortest, Math.min(longest, Math.abs(to - at) / Math.max(Math.abs(speed), 0.8))));
        place(el, at);
        // Once what's drawn now has been seen, so it eases from there rather than from wherever it last was.
        el.getBoundingClientRect();
        el.style.transition = `transform ${ms}ms ${ease}, opacity ${ms}ms ${ease}`;
        el.style.transform = `translate3d(0, ${to}px, 0)`;
        el.style.opacity = open ? '1' : '0';
        let ended = false;
        const slid = e => { if (e.target === el && e.propertyName === 'transform') done(); };
        const done = () => {
            if (ended)
                return;
            ended = true;
            kind = null;
            el.removeEventListener('transitionend', slid);
            if (open) {
                el.classList.remove('moving');
                el.style.transition = el.style.transform = el.style.opacity = el.style.willChange = '';
            } else if (el.isConnected) {
                // Shut: out of sight, it's closed as its ✕ closes it, without its own way out.
                el.style.visibility = 'hidden';
                el.querySelector('.np-head-start > button')?.click();
            }
        };
        el.addEventListener('transitionend', slid);
        setTimeout(done, ms + 80);
    };

    const stopWatching = () => { watching?.disconnect(); watching = null; };

    // Opens the full-screen player, held out of sight at the bottom as it's drawn, and settles it once let go if that
    // came first.
    const openHeld = () => {
        stopWatching();
        watching = new MutationObserver(() => {
            if (!player())
                return;
            stopWatching();
            draw();
            if (pending) {
                const { open, speed } = pending;
                pending = null;
                finish(open, speed);
            }
        });
        watching.observe(document.body, { childList: true, subtree: true });
        document.querySelector('.player-open')?.click();
    };
    // Whether it's being drawn already, from the finger landing on the mini-player.
    let early = false;

    document.addEventListener('touchstart', e => {
        touching = false;
        if (e.touches.length !== 1 || kind)
            return;
        const target = e.target;
        let what;
        if (target.closest('.now-playing')) {
            // Its sliders, lists, the queue's handles and its pop-up menus keep their own gestures.
            if (target.closest('input, textarea, select, .np-panel, .drag-handle, .menu, .menu-backdrop, dialog, .dialog'))
                return;
            what = 'close';
        } else if (target.closest('.player-bar') && !target.closest('input, .player-queue, .menu, .menu-backdrop')) {
            what = 'open';
        } else {
            return;
        }
        kind = what;
        touching = true;
        ({ clientX: startX, clientY: startY } = e.touches[0]);
        height = innerHeight || 1;
        dy = 0;
        track = [];
        swiping = false;
        pending = null;
        // On the mini-player itself rather than one of its buttons: it's drawn at once, out of sight, so it's ready to
        // follow the finger from its first move rather than catching up with it. A tap opens it anyway.
        early = what === 'open' && !target.closest('button:not(.player-open), a') && !player();
        if (early)
            openHeld();
    }, { passive: true });

    document.addEventListener('touchmove', e => {
        if (!touching)
            return;
        const { clientX: x, clientY: y } = e.touches[0];
        if (!swiping) {
            const ddx = x - startX, ddy = y - startY;
            if (Math.abs(ddx) < slop && Math.abs(ddy) < slop)
                return;
            // Sideways, or the wrong way: not this, and one drawn already goes again unseen.
            if (Math.abs(ddx) > Math.abs(ddy) || (kind === 'open' ? ddy > 0 : ddy < 0)) {
                touching = false;
                if (early)
                    settle(false, 0);
                else
                    kind = null;
                return;
            }
            swiping = true;
            from = y;
            // Open it now, if it isn't on its way already; if the finger's let go before it's drawn, it settles from there.
            if (kind === 'open' && !early)
                openHeld();
        }
        dy = y - from;
        track.push({ y, t: e.timeStamp });
        if (track.length > 5)
            track.shift();
        schedule();
    }, { passive: true });

    const end = e => {
        if (!touching)
            return;
        touching = false;
        if (!swiping) {
            // A tap on the mini-player, which had it drawn already: it rises into place rather than opening again.
            if (early && e) {
                e.preventDefault();
                settle(true, 0);
            } else if (early)
                settle(false, 0);
            else
                kind = null;
            return;
        }
        swiping = false;
        // A swipe isn't also a tap on what it started on.
        e?.preventDefault?.();
        const first = track[0], last = track[track.length - 1];
        const speed = first && last && last.t > first.t ? (last.y - first.y) / (last.t - first.t) : 0;
        cancelAnimationFrame(frame);
        frame = 0;
        settle(kind === 'open'
            ? -dy > height * far || speed < -flick
            : !(dy > height * far || speed > flick), speed);
    };
    // Settles it open or shut, now or once it's drawn.
    const settle = (open, speed) => {
        if (player()) {
            stopWatching();
            finish(open, speed);
        } else {
            // Flicked before the player's drawn: it settles once it is, or gives up if it never is.
            pending = { open, speed };
            setTimeout(() => {
                if (pending && !player()) {
                    pending = null;
                    kind = null;
                    stopWatching();
                }
            }, 2000);
        }
    };
    document.addEventListener('touchend', end);
    document.addEventListener('touchcancel', () => end(null));
})();
