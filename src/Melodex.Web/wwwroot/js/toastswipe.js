// A notification swiped sideways on a touch screen is dismissed (#271): it follows the finger, fading as it goes, and let
// go far enough out, or flicked, it slides away and its ✕ is pressed, which for the grouped line dismisses all of
// those. Otherwise it springs back. Swiping up or down still scrolls, and a swipe isn't also a tap on its link. While a
// finger is on the notifications they don't close by themselves (NoticeStack.razor holds them).
(() => {
    const still = () => matchMedia('(prefers-reduced-motion: reduce)').matches;
    let toast = null, startX = 0, startY = 0, startTime = 0, dx = 0, swiping = false, given = false;

    document.addEventListener('touchstart', e => {
        toast = e.touches.length === 1 ? e.target.closest('.toast') : null;
        if (!toast || e.target.closest('.toast-close'))
            return toast = null;
        ({ clientX: startX, clientY: startY } = e.touches[0]);
        startTime = Date.now();
        dx = 0;
        swiping = given = false;
        toast.style.transition = 'none';
    }, { passive: true });

    document.addEventListener('touchmove', e => {
        if (!toast || given)
            return;
        const x = e.touches[0].clientX - startX, y = e.touches[0].clientY - startY;
        if (!swiping) {
            // Up or down first: it's a scroll, and the notification is left alone.
            if (Math.abs(y) > 10 && Math.abs(y) > Math.abs(x))
                return given = true;
            if (Math.abs(x) < 10)
                return;
            swiping = true;
        }
        dx = x;
        toast.style.transform = `translateX(${dx}px)`;
        toast.style.opacity = String(Math.max(0.15, 1 - Math.abs(dx) / toast.offsetWidth));
    }, { passive: true });

    const end = e => {
        const swiped = toast;
        toast = null;
        if (!swiped)
            return;
        if (!swiping) {
            swiped.style.transition = swiped.style.transform = swiped.style.opacity = '';
            return;
        }
        // The swipe isn't a tap on the notification's link.
        if (e.cancelable)
            e.preventDefault();
        const quick = Math.abs(dx) / Math.max(Date.now() - startTime, 1) > 0.5 && Math.abs(dx) > 30;
        const away = e.type === 'touchend' && (Math.abs(dx) > swiped.offsetWidth * 0.4 || quick);
        const close = swiped.querySelector('.toast-close');
        if (away && close) {
            if (still()) {
                close.click();
                return;
            }
            swiped.style.transition = 'transform .18s ease-out, opacity .18s ease-out';
            swiped.style.transform = `translateX(${Math.sign(dx) * swiped.offsetWidth * 1.2}px)`;
            swiped.style.opacity = '0';
            setTimeout(() => close.click(), 180);
            return;
        }
        // Not far enough: back where it was.
        swiped.style.transition = still() ? 'none' : 'transform .2s ease-out, opacity .2s ease-out';
        swiped.style.transform = '';
        swiped.style.opacity = '';
    };
    document.addEventListener('touchend', end, { passive: false });
    document.addEventListener('touchcancel', end);
})();
