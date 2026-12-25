// A box whose content has just changed size, such as a search section opened out with Show all (#302), grows or
// shrinks to its new height from the one it had rather than jumping. measure is asked before the change, from after.
window.melodexGrow = {
    measure: box => box?.getBoundingClientRect().height ?? 0,
    from(box, height) {
        if (!box || !height || matchMedia("(prefers-reduced-motion: reduce)").matches)
            return;
        const to = box.scrollHeight;
        if (Math.abs(to - height) < 2)
            return;
        box.style.overflow = "hidden";
        box.style.height = `${height}px`;
        box.getBoundingClientRect();
        box.style.transition = "height .35s ease";
        box.style.height = `${to}px`;
        const done = () => {
            box.style.height = box.style.overflow = box.style.transition = "";
            box.removeEventListener("transitionend", done);
        };
        box.addEventListener("transitionend", done);
        setTimeout(done, 600);
    },
};
