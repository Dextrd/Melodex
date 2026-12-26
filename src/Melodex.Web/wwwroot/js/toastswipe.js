// A notification swiped sideways on a touch screen is dismissed (#271): it follows the finger, fading as it goes, and let
// go far enough out, or flicked, it slides away and its ✕ is pressed, which for the grouped line dismisses all of
// those. Otherwise it springs back. Swiping up or down still scrolls, and a swipe isn't also a tap on its link. While a
// finger is on the notifications they don't close by themselves (NoticeStack.razor holds them).
// Kept smooth: it's moved at most once a frame, on its own layer (app.css), with its width read once, and it picks up
// from where the finger is once it's clearly sideways rather than jumping there.
(() => {
    const still = () => matchMedia('(prefers-reduced-motion: reduce)').matches;
    const slop = 8;
    let toast = null, width = 0, startX = 0, startY = 0, from = 0, dx = 0, swiping = false, given = false, frame = 0;
    // The last few moves, for how fast it was going when let go.
    let track = [];

    const draw = () => {
        frame = 0;
        if (!toast)
            return;
        toast.style.transform = `translate3d(${dx}px, 0, 0)`;
        toast.style.opacity = String(Math.max(0.15, 1 - Math.abs(dx) / width));
    };

    document.addEventListener('touchstart', e => {
        toast = e.touches.length === 1 ? e.target.closest('.toast') : null;
        if (!toast || e.target.closest('.toast-close'))
            return toast = null;
        ({ clientX: startX, clientY: startY } = e.touches[0]);
        width = toast.offsetWidth || 1;
        dx = 0;
        track = [];
        swiping = given = false;
    }, { passive: true });

    document.addEventListener('touchmove', e => {
        if (!toast || given)
            return;
        const x = e.touches[0].clientX - startX, y = e.touches[0].clientY - startY;
        if (!swiping) {
            // Up or down first: it's a scroll, and the notification is left alone.
            if (Math.abs(y) > slop && Math.abs(y) > Math.abs(x))
                return given = true;
            if (Math.abs(x) < slop)
                return;
            swiping = true;
            from = Math.sign(x) * slop;
            toast.style.transition = 'none';
            toast.classList.add('swiping');
        }
        dx = x - from;
        const now = performance.now();
        track.push([now, dx]);
        while (track.length > 2 && now - track[0][0] > 100)
            track.shift();
        frame ||= requestAnimationFrame(draw);
    }, { passive: true });

    const end = e => {
        const swiped = toast;
        toast = null;
        if (frame)
            cancelAnimationFrame(frame), frame = 0;
        if (!swiped || !swiping)
            return;
        // The swipe isn't a tap on the notification's link.
        if (e.cancelable)
            e.preventDefault();
        const [t0, x0] = track[0] ?? [0, 0], [t1, x1] = track[track.length - 1] ?? [0, 0];
        const speed = t1 > t0 ? (x1 - x0) / (t1 - t0) : 0;
        const flicked = Math.abs(speed) > 0.4 && Math.sign(speed) === Math.sign(dx);
        const away = e.type === 'touchend' && (Math.abs(dx) > width * 0.4 || flicked);
        const close = swiped.querySelector('.toast-close');
        const done = () => swiped.classList.remove('swiping');
        if (away && close) {
            if (still())
                return close.click();
            // On at the speed it was let go, at least.
            const left = width * 1.2 - Math.abs(dx);
            const ms = Math.round(Math.min(220, Math.max(90, left / Math.max(Math.abs(speed), 1.2))));
            swiped.style.transition = `transform ${ms}ms ease-out, opacity ${ms}ms ease-out`;
            swiped.style.transform = `translate3d(${Math.sign(dx) * width * 1.2}px, 0, 0)`;
            swiped.style.opacity = '0';
            setTimeout(() => close.click(), ms);
            return;
        }
        // Not far enough: back where it was.
        swiped.style.transition = still() ? 'none' : 'transform .22s cubic-bezier(.2, .8, .3, 1), opacity .22s ease-out';
        swiped.style.transform = '';
        swiped.style.opacity = '';
        setTimeout(done, 240);
    };
    document.addEventListener('touchend', end, { passive: false });
    document.addEventListener('touchcancel', end);
})();
