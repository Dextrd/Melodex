// A row of tiles that scrolls sideways (Carousel.razor): the arrows move it a screenful at a time. It's marked with
// which ways there's more to see, for the arrows to show and the ends to fade; on a phone it's swiped. Given a .NET
// reference, it tells it whether there's more than fits, whenever that changes (for Search's Show all).
window.melodexCarousel = {
    update: (box, self) => {
        if (!box)
            return;
        const track = box.querySelector('.carousel-track');
        const back = box.querySelector('.carousel-back');
        const on = box.querySelector('.carousel-on');
        box.melodexSelf = self;
        const show = () => {
            box.classList.toggle('can-back', track.scrollLeft > 1);
            box.classList.toggle('can-on', track.scrollLeft + track.clientWidth < track.scrollWidth - 1);
            const more = track.scrollWidth > track.clientWidth + 1;
            if (box.melodexSelf && box.melodexMore !== more) {
                box.melodexMore = more;
                box.melodexSelf.invokeMethodAsync('Overflowed', more).catch(() => { });
            }
        };
        if (!box.dataset.ready) {
            box.dataset.ready = '1';
            const go = way => track.scrollBy({ left: way * Math.max(track.clientWidth * 0.8, 100), behavior: 'smooth' });
            back.addEventListener('click', () => go(-1));
            on.addEventListener('click', () => go(1));
            track.addEventListener('scroll', show, { passive: true });
            new ResizeObserver(show).observe(track);
        }
        show();
    },
};
