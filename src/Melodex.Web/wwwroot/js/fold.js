// Rows of buttons that fold into their "more" menu as their space shrinks (#251): a page head's buttons, and those
// beside a section's title. Whatever's marked .fold-1 goes first, then .fold-2 and so on, as many steps as it takes for
// the row to fit; what's marked .unfold-1 (a menu item, a smaller stand-in) shows once step 1 is taken, and so on. The
// row says how far it's folded in data-folded, which the styles go by, so Blazor can redraw it freely. A row still too
// wide when everything's folded wraps.
(() => {
    const STEPS = /\b(?:un)?fold-(\d)\b/;
    let queued = false;

    function steps(bar) {
        let most = 0;
        for (const el of bar.querySelectorAll("[class*='fold-']")) {
            const m = STEPS.exec(el.className.baseVal ?? el.className);
            if (m) most = Math.max(most, +m[1]);
        }
        return most;
    }

    const over = bar => bar.scrollWidth > bar.clientWidth + 1;

    function fit(bar) {
        // Not laid out, or a menu of it open: left as it is, so the menu doesn't fold away under the pointer.
        if (bar.clientWidth === 0 || bar.querySelector(".menu"))
            return;
        const most = steps(bar);
        bar.removeAttribute("data-wrap");
        let folded = 0;
        bar.setAttribute("data-folded", "0");
        while (folded < most && over(bar))
            bar.setAttribute("data-folded", String(++folded));
        if (over(bar))
            bar.setAttribute("data-wrap", "");
    }

    function refresh() {
        queued = false;
        document.querySelectorAll(".fold-bar").forEach(fit);
    }

    function queue() {
        if (!queued) {
            queued = true;
            requestAnimationFrame(refresh);
        }
    }

    // Only Blazor's changes are watched, not the attributes set here.
    new MutationObserver(queue).observe(document.documentElement,
        { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ["class", "disabled"] });
    addEventListener("resize", queue);
    // Fonts arriving change how wide the labels are.
    document.fonts?.addEventListener?.("loadingdone", queue);
    queue();
})();
