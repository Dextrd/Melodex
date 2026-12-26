// Slots for what a long grid or list hasn't drawn yet (see app.css): shapes where tiles or song rows will be, with a
// shine sweeping across them. The shapes are a mask on a layer that stays still; the shine is a layer of its own inside
// it, as tall as the screen and kept in view, moved rather than repainted, so a grid or list thousands of rows long
// stays smooth while it shimmers (#254). A grid's are the spacers of the rows it hasn't drawn; a list's are a layer
// behind its table. Their own elements, so .NET's rendering leaves what's inside them alone.
customElements.define('melodex-slots', class extends HTMLElement {
    constructor() {
        super();
        this.attachShadow({ mode: 'open' }).innerHTML = `
            <style>
                :host { display: block; }
                /* Nothing until the page gives it its shapes. */
                [part=shapes] { position: absolute; inset: 0; overflow: clip; display: none; }
                [part=shine] {
                    position: sticky; top: 0; height: 100vh; will-change: transform;
                    background: linear-gradient(100deg, transparent 30%, var(--border) 50%, transparent 70%);
                    transform: translateX(-100%); animation: sweep 1.4s linear infinite;
                }
                @keyframes sweep { to { transform: translateX(100%); } }
                @media (prefers-reduced-motion: reduce) { [part=shine] { animation: none; transform: none; background: none; } }
            </style>
            <div part="shapes"><div part="shine"></div></div>`;
    }
});

// Resolves once the browser has drawn the page as it is now: after the next frame, not before it (Browse, #405).
// A page whose frames are held back (a tab out of sight) doesn't wait on them for longer than a moment.
window.melodexPainted = () => new Promise(done => {
    let gone = false;
    const go = () => gone || (gone = true, setTimeout(done, 0));
    requestAnimationFrame(go);
    setTimeout(go, 50);
});
